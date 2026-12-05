using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Identity.Application.Auth;
using SmartRep.Identity.Infrastructure;
using SmartRep.Integration.Application.Sync;
using SmartRep.IntegrationTests.Infrastructure;

namespace SmartRep.IntegrationTests;

/// <summary>
/// F3.12 (قرار بوابة سبرنت 3، القرار 1): المعترض لا يرى الكيانات التابعة، فتعديل الحد الأدنى للسعر لم يترك أثراً. صار سطر
/// التدقيق يحمل جذر ما تغيّر (نوعه ومعرّفه) فيُسأل السجل «ما الذي تغيّر في هذه القائمة أو هذا الدور»، وما تغيّره المزامنة
/// يُنسب إلى <c>system:erp-sync</c>، والحذف الجماعي يكتب تدقيقه في معاملته.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class AuditTrailTests(SmartRepApiFactory factory)
{
    private const string ErpSyncActor = "system:erp-sync";

    private sealed record Page<T>(List<T> Items, int TotalCount);

    private sealed record AuditRow(
        Guid Id, DateTime TimestampUtc, Guid? UserId, string? UserName, string Action, string Module, string EntityType, string EntityId,
        string? OldValues, string? NewValues, string? ChangedColumns, string? RootEntityType, string? RootEntityId);

    private sealed record PriceListItem(Guid Id, string Code);

    private sealed record PriceLine(Guid ProductId, string ProductCode, decimal Price, decimal MinPrice);

    private sealed record PriceListDetail(PriceListItem Header, List<PriceLine> Lines);

    private static readonly string[] DemoCodes =
    [
        "BEV-001", "BEV-002", "BEV-003", "BEV-004", "BEV-005", "BEV-006", "DRY-001", "DRY-002", "DRY-003", "DRY-004", "FOD-001",
        "FOD-002", "FOD-003", "FOD-004", "FOD-005", "SNK-001", "SNK-002", "SNK-003", "HOM-001", "HOM-002", "HOM-003",
    ];

    [Fact]
    public async Task SalesManagerChanging21MinimumPrices_Writes21AuditRowsUnderTheList_AndErpPricesAreSignedErpSync()
    {
        var ct = TestContext.Current.CancellationToken;
        var manager = factory.CreateClient();
        var login = await SmartRepApiFactory.LoginAsync(manager, "salesmgr", SmartRepApiFactory.Password, "web", "audit-min-prices");
        manager.DefaultRequestHeaders.Authorization = new("Bearer", login.AccessToken);
        var admin = await factory.CreateClientForAsync(SmartRepApiFactory.AdminUser);

        // قائمة من الـ ERP بأسعار للأصناف الـ 21، كما في التشغيل الحي
        await factory.ErpChangeAsync("sales/price-lists/TSTA", new { name = "قائمة تدقيق" }, ct);
        for (var i = 0; i < DemoCodes.Length; i++)
        {
            await factory.ErpChangeAsync($"sales/price-lists/TSTA/prices/{DemoCodes[i]}", new { price = 1000m + (10 * i) }, ct);
        }

        await factory.SyncAsync(SyncFeedCatalog.Names.PriceLists, ct);
        var list = (await manager.GetFromJsonAsync<List<PriceListItem>>("/api/v1/catalog/price-lists", ct))!.Single(l => l.Code == "TSTA");
        var lines = (await manager.GetFromJsonAsync<PriceListDetail>($"/api/v1/catalog/price-lists/{list.Id}", ct))!.Lines;
        lines.Count.ShouldBe(21);

        // مدير المبيعات يغيّر حدود الأصناف الـ 21 دفعة واحدة
        var prices = lines.Select(l => new { l.ProductId, minPrice = l.Price - 100m }).ToArray();
        (await manager.PutAsJsonAsync($"/api/v1/catalog/price-lists/{list.Id}/min-prices", new { prices }, ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var rows = await AuditUnderAsync(admin, "PriceList", list.Id, ct);
        rows.ShouldAllBe(r => r.RootEntityType == "PriceList" && r.RootEntityId == list.Id.ToString());

        // 21 سطراً باسمه: الحقل، والقيمة قبل وبعد، والوقت
        var edits = rows.Where(r => r.EntityType == "PriceListLine" && r.UserId == login.User.Id).ToList();
        edits.Count.ShouldBe(21);
        edits.ShouldAllBe(r => r.Action == "Update" && r.ChangedColumns == "MinPrice" && !string.IsNullOrEmpty(r.UserName) && r.Module == "catalog");
        edits.Select(r => (Value(r.OldValues, "MinPrice"), Value(r.NewValues, "MinPrice"))).Order()
            .ShouldBe(lines.Select(l => (l.Price, l.Price - 100m)).Order());

        // ما وصل من الـ ERP باسم المزامنة لا باسم مستخدم: القائمة وأسطرها الـ 21
        rows.Count(r => r.EntityType == "PriceListLine" && r.Action == "Insert" && r.UserName == ErpSyncActor && r.UserId == null).ShouldBe(21);
        rows.ShouldContain(r => r.EntityType == "PriceList" && r.Action == "Insert" && r.UserName == ErpSyncActor);

        // سعر جديد من الـ ERP تحت الحد: يتغير السعر والحد معاً، باسم المزامنة
        await factory.ErpChangeAsync($"sales/price-lists/TSTA/prices/{DemoCodes[0]}", new { price = 800m }, ct);
        await factory.SyncAsync(SyncFeedCatalog.Names.PriceLists, ct);
        var erpEdit = (await AuditUnderAsync(admin, "PriceList", list.Id, ct))
            .Single(r => r.EntityType == "PriceListLine" && r.Action == "Update" && r.UserName == ErpSyncActor);
        erpEdit.UserId.ShouldBeNull();
        (Value(erpEdit.OldValues, "Price"), Value(erpEdit.NewValues, "Price")).ShouldBe((1000m, 800m));
        (Value(erpEdit.OldValues, "MinPrice"), Value(erpEdit.NewValues, "MinPrice")).ShouldBe((900m, 800m));
    }

    [Fact]
    public async Task ChangingARolesPermissions_IsAuditedUnderTheRole_AndItsMembersSignInAgainAtOnce()
    {
        var ct = TestContext.Current.CancellationToken;
        var admin = await factory.CreateClientForAsync(SmartRepApiFactory.AdminUser);
        var member = await factory.CreateClientForAsync("itadmin");
        (await member.GetAsync("/api/v1/gov/policies", ct)).StatusCode.ShouldBe(HttpStatusCode.OK, "بصمة العضو في التخزين المؤقت قبل التغيير");
        var roleId = await ScalarAsync<Guid>("SELECT Id FROM [identity].Roles WHERE Name = @p", Roles.ItAdmin, ct);
        var granted = Permissions.DefaultRolePermissions[Roles.ItAdmin].Order(StringComparer.Ordinal).First();
        const string Stale = "test.stale.permission";

        // صلاحية ناقصة من الدور وأخرى زائدة عليه (تجاوزاً للتطبيق)، ثم يطابقه المُهيِّئ مع الكود كما عند الإقلاع
        await ExecuteAsync(
            $"""
            DELETE FROM [identity].RoleClaims WHERE RoleId = @p AND ClaimType = N'{SmartRepClaimTypes.Permission}' AND ClaimValue = N'{granted}';
            INSERT INTO [identity].RoleClaims (RoleId, ClaimType, ClaimValue, CreatedAtUtc) VALUES (@p, N'{SmartRepClaimTypes.Permission}', N'{Stale}', SYSUTCDATETIME());
            """, roleId, ct);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<IdentitySeeder>().SeedRolesAsync(ct);
        }

        var rows = await AuditUnderAsync(admin, "AppRole", roleId, ct);
        rows.ShouldAllBe(r => r.RootEntityType == "AppRole" && r.RootEntityId == roleId.ToString());
        rows.ShouldContain(r => r.EntityType == "AppRoleClaim" && r.Action == "Insert" && r.UserName == "system" && r.NewValues!.Contains(granted, StringComparison.Ordinal));
        rows.ShouldContain(r => r.EntityType == "AppRoleClaim" && r.Action == "Delete" && r.UserName == "system" && r.OldValues!.Contains(Stale, StringComparison.Ordinal));

        // تغيّر صلاحيات الوظيفة يُبطل توكن عضوها القائم في طلبه التالي، ويقبل دخوله الجديد فوراً لا بعد انتهاء التخزين المؤقت
        (await member.GetAsync("/api/v1/gov/policies", ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        var again = await factory.CreateClientForAsync("itadmin");
        (await again.GetAsync("/api/v1/gov/policies", ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task PurgingSignInEvents_WritesItsAuditInTheSameTransaction()
    {
        var ct = TestContext.Current.CancellationToken;
        var marker = $"audit-purge-{Guid.NewGuid():N}"[..24];
        var since = await ScalarAsync<DateTime>("SELECT SYSUTCDATETIME() WHERE @p IS NOT NULL", marker, ct);
        await ExecuteAsync(
            """
            INSERT INTO [identity].SignInEvents (Id, UserName, Outcome, DeviceId, Platform, CreatedAtUtc)
            VALUES (NEWID(), @p, N'UnknownUser', N'old-1', N'web', DATEADD(month, -14, SYSUTCDATETIME())),
                   (NEWID(), @p, N'UnknownUser', N'old-2', N'web', DATEADD(month, -14, SYSUTCDATETIME()));
            """, marker, ct);

        int deleted;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            deleted = (await scope.ServiceProvider.GetRequiredService<ICommandHandler<PurgeSignInEventsCommand, int>>()
                .Handle(new PurgeSignInEventsCommand(), ct)).Value;
        }

        deleted.ShouldBeGreaterThanOrEqualTo(2);

        // الحذف المباشر لا يمر بالمعترض: يكتب سطره صراحة بالعدد والحد
        var audit = await ScalarAsync<string>(
            """
            SELECT TOP 1 CONCAT(UserName, N'|', NewValues) FROM gov.AuditLogs
            WHERE EntityType = N'SignInEvent' AND Action = N'BulkDelete' AND TimestampUtc >= @p ORDER BY TimestampUtc DESC
            """, since, ct);
        audit.ShouldNotBeNull("الحذف الجماعي لأحداث الدخول بلا سطر تدقيق");
        var (actor, values) = (audit.Split('|')[0], audit[(audit.IndexOf('|', StringComparison.Ordinal) + 1)..]);
        actor.ShouldBe("system");
        Value(values, "Deleted").ShouldBe((decimal)deleted);
        JsonDocument.Parse(values).RootElement.TryGetProperty("OlderThanUtc", out _).ShouldBeTrue();
    }

    // ---------------------------------------------------------------------------

    private static async Task<List<AuditRow>> AuditUnderAsync(HttpClient admin, string rootType, Guid rootId, CancellationToken ct) =>
        (await admin.GetFromJsonAsync<Page<AuditRow>>($"/api/v1/gov/audit-logs?rootEntityType={rootType}&rootEntityId={rootId}&pageSize=200", ct))!.Items;

    private static decimal Value(string? json, string property) =>
        JsonDocument.Parse(json.ShouldNotBeNull()).RootElement.GetProperty(property).GetDecimal();

    private static async Task ExecuteAsync(string sql, object parameter, CancellationToken ct)
    {
        await using var connection = new SqlConnection(SmartRepApiFactory.DatabaseConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@p", parameter);
        await command.ExecuteNonQueryAsync(ct);
    }

    private static async Task<T?> ScalarAsync<T>(string sql, object parameter, CancellationToken ct)
    {
        await using var connection = new SqlConnection(SmartRepApiFactory.DatabaseConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@p", parameter);
        var value = await command.ExecuteScalarAsync(ct);
        return value is null or DBNull ? default : (T)value;
    }
}
