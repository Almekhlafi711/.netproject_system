extern alias simulator;

using System.Net;
using System.Net.Http.Json;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using simulator::SmartRep.CompanySimulator.Systems.Accounting;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Integration.Application.Sync;
using SmartRep.IntegrationTests.Infrastructure;

namespace SmartRep.IntegrationTests;

/// <summary>
/// الوحدة 1 (الهيكل التنظيمي) بعد قراراتها: الشركة والفروع نسخة قراءة من مجال المحاسبة في الـ ERP تصل بالمزامنة من
/// المحاكي الحقيقي عبر محوّل HTTP (ADR-0007، D1–D4)، والمناطق والفرق لمدير المبيعات في فرعه (D5)، والنطاق بين الفروع.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class OrganizationTests(SmartRepApiFactory factory)
{
    private sealed record Page<T>(IReadOnlyList<T> Items, int TotalCount);

    private sealed record BranchItem(Guid Id, string Code, string Name, string? CostCenterCode, bool IsActive, string? SourceSystem, DateTime? SyncedAtUtc);

    private sealed record CompanyItem(Guid Id, string Code, string Name, string? TaxNumber, string? SourceSystem, DateTime? SyncedAtUtc);

    private sealed record TeamItem(Guid Id, Guid BranchId, string Code);

    private sealed record AuditItem(string Action, string EntityType, string EntityId, string? NewValues);

    private sealed record Alert(string Kind, string Title);

    private sealed record Feed(int Unread, List<Alert> Items);

    private sealed record SyncErrorItem(string Feed, string ExternalId, string Reason);

    [Fact]
    public async Task UserWithoutPermission_Gets403()
    {
        // مسؤول التقنية لا يملك صلاحية عرض الهيكل التنظيمي
        var client = await factory.CreateClientForAsync("itadmin");

        var response = await client.GetAsync("/api/v1/org/branches", TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task CompanyAndBranches_ComeFromTheErp_WithCostCenters_AndAreReadOnly()
    {
        var ct = TestContext.Current.CancellationToken;
        var gm = await factory.CreateClientForAsync("gm");

        // D1: الفروع الثلاثة من مجال المحاسبة برموز مراكز تكلفتها، مربوطة بالـ ERP
        var branches = (await gm.GetFromJsonAsync<Page<BranchItem>>("/api/v1/org/branches?pageSize=50", ct))!.Items;
        foreach (var (code, costCenter) in new[] { ("HQ", "CC-100"), ("ADN", "CC-200"), ("TAZ", "CC-300") })
        {
            branches.ShouldContain(b => b.Code == code && b.CostCenterCode == costCenter);
        }
        branches.ShouldAllBe(b => b.SourceSystem == "accounting" && b.SyncedAtUtc != null);

        // D2: ملف الشركة من الـ ERP (الرقم الضريبي المطبوع على الفواتير)
        var company = (await gm.GetFromJsonAsync<CompanyItem>("/api/v1/org/company", ct))!;
        (company.Code, company.TaxNumber, company.SourceSystem).ShouldBe(("DEMO", "300-555-0001", "accounting"));

        // D3: لا إنشاء ولا تعديل ولا إيقاف للفروع، ولا تعديل للشركة، من المنصة (كانت مفتوحة لمدير مبيعات فرع)
        var manager = await factory.CreateClientForAsync("salesmgr");
        var hq = branches.Single(b => b.Code == "HQ");
        ((int)(await manager.PostAsJsonAsync("/api/v1/org/branches", new { code = "NEW", name = "فرع" }, ct)).StatusCode).ShouldBeOneOf(404, 405);
        ((int)(await manager.PutAsJsonAsync($"/api/v1/org/branches/{hq.Id}", new { name = "تعديل" }, ct)).StatusCode).ShouldBeOneOf(404, 405);
        ((int)(await manager.PostAsync($"/api/v1/org/branches/{hq.Id}/deactivate", null, ct)).StatusCode).ShouldBeOneOf(404, 405);
        ((int)(await manager.PutAsJsonAsync($"/api/v1/org/company/{company.Id}", new { name = "اسم", taxNumber = "1" }, ct)).StatusCode).ShouldBeOneOf(404, 405);

        // كل تطبيق من المزامنة مسجل في التدقيق كأي تغيير
        var admin = await factory.CreateClientForAsync(SmartRepApiFactory.AdminUser);
        var audit = await admin.GetFromJsonAsync<Page<AuditItem>>($"/api/v1/gov/audit-logs?entityType=Branch&entityId={hq.Id}", ct);
        audit!.Items.ShouldNotBeEmpty();
    }

    [Fact]
    public async Task Sync_LinksALocalBranchByCode_KeepsItsIdentity_AndIsIdempotent_D3()
    {
        var ct = TestContext.Current.CancellationToken;
        var companyId = await CompanyIdAsync(ct);

        // فرع محلي قديم (قبل الربط بالـ ERP) بالرمز نفسه لفرع سيظهر في الـ ERP
        var localId = Guid.NewGuid();
        await ExecuteSqlAsync(
            $"""
            INSERT INTO org.Branches (Id, CompanyId, Code, Name, IsActive, IsDeleted, CreatedAtUtc)
            VALUES ('{localId}', '{companyId}', N'SEY', N'سيئون (محلي)', 1, 0, SYSUTCDATETIME())
            """, ct);

        factory.Simulator.Accounting.Change("SEY", new BranchChange("فرع سيئون", "CC-400", true)).ShouldNotBeNull();
        await SyncBranchesAsync(companyId, ct);

        var gm = await factory.CreateClientForAsync("gm");
        var sey = (await gm.GetFromJsonAsync<Page<BranchItem>>("/api/v1/org/branches?pageSize=50&search=SEY", ct))!.Items.ShouldHaveSingleItem();
        (sey.Id, sey.Name, sey.CostCenterCode, sey.SourceSystem).ShouldBe((localId, "فرع سيئون", "CC-400", "accounting"));

        // إعادة المزامنة نفسها لا تغيّر شيئاً
        var before = (await gm.GetFromJsonAsync<Page<BranchItem>>("/api/v1/org/branches?pageSize=50", ct))!.TotalCount;
        var run = await SyncBranchesAsync(companyId, ct);
        (run!.Created, run.Updated, run.Deactivated).ShouldBe((0, 0, 0));
        (await gm.GetFromJsonAsync<Page<BranchItem>>("/api/v1/org/branches?pageSize=50", ct))!.TotalCount.ShouldBe(before);

        // التنظيف: الفرع يُوقف في الـ ERP كما يحدث فعلاً (لا حذف)
        factory.Simulator.Accounting.Change("SEY", new BranchChange(null, null, false));
        await SyncBranchesAsync(companyId, ct);
    }

    [Fact]
    public async Task ErpDeactivatesABranch_ItIsAccepted_AdminIsAlerted_AndDocumentNumberingStillWorks_D4()
    {
        var ct = TestContext.Current.CancellationToken;
        var companyId = await CompanyIdAsync(ct);
        var admin = await factory.CreateClientForAsync(SmartRepApiFactory.AdminUser);

        factory.Simulator.Accounting.Change("TAZ", new BranchChange(null, null, false)).ShouldNotBeNull();
        try
        {
            var run = await SyncBranchesAsync(companyId, ct);
            run!.Deactivated.ShouldBe(1);

            var gm = await factory.CreateClientForAsync("gm");
            var taz = (await gm.GetFromJsonAsync<Page<BranchItem>>("/api/v1/org/branches?pageSize=50", ct))!.Items.Single(b => b.Code == "TAZ");
            taz.IsActive.ShouldBeFalse();

            // مسؤول النظام يُنبَّه (من الـ Outbox في الخلفية)
            await Eventually(async () => (await admin.GetFromJsonAsync<Feed>("/api/v1/notify/alerts", ct))!
                .Items.Any(a => a.Kind == "org.branch-deactivated" && a.Title.Contains("TAZ", StringComparison.Ordinal)), ct);

            // مستندات ما قبل الإيقاف والرحلة المفتوحة تُرقَّم برمز الفرع الحقيقي (كان يُستبدل بـ BR بصمت)
            await using var scope = factory.Services.CreateAsyncScope();
            var directory = scope.ServiceProvider.GetRequiredService<IOrganizationDirectory>();
            (await directory.GetBranchCodeAsync(taz.Id, ct)).ShouldBe("TAZ");
        }
        finally
        {
            factory.Simulator.Accounting.Change("TAZ", new BranchChange(null, null, true));
            await SyncBranchesAsync(companyId, ct);
        }
    }

    [Fact]
    public async Task CompanyProfile_FollowsTheErp_ButTheInstallationCodeNeverChanges()
    {
        var ct = TestContext.Current.CancellationToken;
        var companyId = await CompanyIdAsync(ct);
        var original = factory.Simulator.Accounting.Company;

        // محاسب الشركة يعدّل ملفها في الـ ERP، ومعه رمزها
        factory.Simulator.Accounting.ChangeCompany("OTHER", "شركة التوزيع المعدّلة", "999");
        try
        {
            await SyncAsync(companyId, SyncFeedCatalog.Names.Company, ct);
            var gm = await factory.CreateClientForAsync("gm");
            var company = (await gm.GetFromJsonAsync<CompanyItem>("/api/v1/org/company", ct))!;

            // الاسم والرقم الضريبي يتبعان الـ ERP (المالك)، ورمز التثبيت ثابت فلا ينشئ التشغيل التالي شركة مكررة
            (company.Code, company.Name, company.TaxNumber).ShouldBe(("DEMO", "شركة التوزيع المعدّلة", "999"));
        }
        finally
        {
            factory.Simulator.Accounting.ChangeCompany(original.Code, original.Name, original.TaxNumber);
            await SyncAsync(companyId, SyncFeedCatalog.Names.Company, ct);
        }
    }

    [Fact]
    public async Task TerritoriesAndTeams_AreManagedBySalesManagerOnly_WithinOwnBranch_D5()
    {
        var ct = TestContext.Current.CancellationToken;
        var gm = await factory.CreateClientForAsync("gm");
        var branches = (await gm.GetFromJsonAsync<Page<BranchItem>>("/api/v1/org/branches?pageSize=50", ct))!.Items;
        var hq = branches.Single(b => b.Code == "HQ").Id;
        var aden = branches.Single(b => b.Code == "ADN").Id;

        // مسؤول النظام لم يعد يدير المناطق والفرق (يعرضها فقط)
        var admin = await factory.CreateClientForAsync(SmartRepApiFactory.AdminUser);
        (await admin.PostAsJsonAsync("/api/v1/org/territories", new { branchId = hq, code = "T-X", name = "منطقة" }, ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await admin.GetAsync("/api/v1/org/teams", ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

        // مدير المبيعات في فرعه فقط: فرع آخر لا يراه أصلاً
        var manager = await factory.CreateClientForAsync("salesmgr");
        (await manager.PostAsJsonAsync("/api/v1/org/territories", new { branchId = aden, code = "T-X", name = "منطقة" }, ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        var code = $"T-ZZ{Random.Shared.Next(100, 999)}";
        var created = await manager.PostAsJsonAsync("/api/v1/org/territories", new { branchId = hq, code, name = "منطقة اختبار" }, ct);
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var territoryId = await created.Content.ReadFromJsonAsync<Guid>(ct);
        (await manager.PostAsync($"/api/v1/org/territories/{territoryId}/deactivate", null, ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // G5: النطاق بين الفروع صار يُثبت شيئاً: فريق عدن موجود ولا يراه مدير مبيعات صنعاء
        var allTeams = (await gm.GetFromJsonAsync<Page<TeamItem>>("/api/v1/org/teams?pageSize=50", ct))!.Items;
        allTeams.ShouldContain(t => t.BranchId == aden);
        var managerTeams = (await manager.GetFromJsonAsync<Page<TeamItem>>("/api/v1/org/teams?pageSize=50", ct))!.Items;
        managerTeams.ShouldNotBeEmpty();
        managerTeams.ShouldAllBe(t => t.BranchId == hq);

        // G6: أمن الصفوف في القاعدة يمنع الكتابة خارج النطاق أيضاً (قيود BLOCK على الجداول الثلاثة، إدراجاً وتعديلاً)
        (await ScalarAsync<int>(
            """
            SELECT COUNT(*) FROM sys.security_predicates p JOIN sys.security_policies s ON s.object_id = p.object_id
            WHERE s.name = 'BranchScopePolicy' AND p.predicate_type_desc = 'BLOCK'
            """, ct)).ShouldBe(6);
    }

    // ---------------------------------------------------------------------------

    private async Task<Guid> CompanyIdAsync(CancellationToken ct)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return (await scope.ServiceProvider.GetRequiredService<IOrganizationDirectory>().GetCompanyIdsAsync(ct))[0];
    }

    private Task<SmartRep.Integration.Domain.Sync.SyncRun?> SyncBranchesAsync(Guid companyId, CancellationToken ct) =>
        SyncAsync(companyId, SyncFeedCatalog.Names.Branches, ct);

    private async Task<SmartRep.Integration.Domain.Sync.SyncRun?> SyncAsync(Guid companyId, string feedName, CancellationToken ct)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var orchestrator = scope.ServiceProvider.GetRequiredService<SyncOrchestrator>();
        return await orchestrator.RunAsync(companyId, orchestrator.Find(feedName)!, "اختبار", ct);
    }

    private static async Task ExecuteSqlAsync(string sql, CancellationToken ct)
    {
        await using var connection = new SqlConnection(SmartRepApiFactory.DatabaseConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(ct);
    }

    private static async Task<T> ScalarAsync<T>(string sql, CancellationToken ct)
    {
        await using var connection = new SqlConnection(SmartRepApiFactory.DatabaseConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        return (T)(await command.ExecuteScalarAsync(ct))!;
    }

    private static async Task Eventually(Func<Task<bool>> condition, CancellationToken ct)
    {
        for (var i = 0; i < 60; i++)
        {
            if (await condition())
            {
                return;
            }

            await Task.Delay(500, ct);
        }

        throw new TimeoutException("لم يتحقق الشرط خلال 30 ثانية.");
    }
}
