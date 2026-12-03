using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using SmartRep.Application.Abstractions.Security;
using SmartRep.IntegrationTests.Infrastructure;

namespace SmartRep.IntegrationTests;

/// <summary>
/// F1.4: صحة وحدة النطاق عند إسناد مستخدم (الفرع/الفريق/المستودع موجودة ونشطة وفي شركة المسؤول ومتوافقة) بـ 422 وسبب
/// عربي، والإنشاء والتعديل ذريان (الأدوار مع المستخدم أو لا شيء)، والفريق الأول في سجل التنقلات.
/// الإيقاف المؤقت لفرع أو فريق، وتعطيل دور لإفشال حفظ الأدوار، يُجريان بتعديل القاعدة ويُعادان في نهاية الاختبار.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class UserAssignmentTests(SmartRepApiFactory factory)
{
    [Fact]
    public async Task Create_RejectsUnitsThatAreMissingInactiveOrFromAnotherBranch_With422AndArabicReason()
    {
        var ct = TestContext.Current.CancellationToken;
        var admin = await factory.CreateClientForAsync(SmartRepApiFactory.AdminUser);
        var (hq, aden, taiz) = (await BranchAsync("HQ", ct), await BranchAsync("ADN", ct), await BranchAsync("TAZ", ct));
        var (north, adenTeam) = (await TeamAsync("TM-A", ct), await TeamAsync("TM-ADN", ct));
        var (warehouse, van) = (await LocationAsync("WH-MAIN", ct), await LocationAsync("VAN-01", ct));

        async Task Rejected(string role, string level, Guid? branchId, Guid? teamId, Guid? warehouseId, string code, string? reason = null)
        {
            var userName = NewUserName();
            var message = await ShouldFail(CreateAsync(admin, userName, role, level, branchId, teamId, warehouseId, ct), HttpStatusCode.UnprocessableEntity, code, ct);
            if (reason is not null)
            {
                message.ShouldContain(reason);
            }

            (await CountAsync("SELECT COUNT(*) FROM [identity].Users WHERE UserName = @p", userName, ct)).ShouldBe(0);
        }

        await Rejected(Roles.SalesManager, "Branch", Guid.NewGuid(), null, null, "Identity.ScopeBranchNotFound", "غير موجود");
        await Rejected(Roles.SalesRep, "Own", hq, adenTeam, null, "Identity.ScopeTeamInOtherBranch", "فريق عدن");
        await Rejected(Roles.SalesRep, "Own", hq, Guid.NewGuid(), null, "Identity.ScopeTeamNotFound");
        await Rejected(Roles.WarehouseKeeper, "Warehouse", aden, null, warehouse, "Identity.ScopeWarehouseInOtherBranch", "المستودع الرئيسي");
        await Rejected(Roles.WarehouseKeeper, "Warehouse", hq, null, van, "Identity.ScopeWarehouseNotFound");
        await Rejected(Roles.FinanceManager, "Company", null, north, null, "Identity.ScopeUnitWithoutBranch");

        // الفرع الموقوف والفريق الموقوف (يُعادان نشطين بعد الاختبار)
        try
        {
            await ExecuteAsync("UPDATE org.Branches SET IsActive = 0 WHERE Id = @p", taiz, ct);
            await ExecuteAsync("UPDATE org.Teams SET IsActive = 0 WHERE Id = @p", adenTeam, ct);

            await Rejected(Roles.SalesManager, "Branch", taiz, null, null, "Identity.ScopeBranchInactive", "«فرع تعز» موقوف");
            await Rejected(Roles.SalesRep, "Own", aden, adenTeam, null, "Identity.ScopeTeamInactive", "«فريق عدن» موقوف");
        }
        finally
        {
            await ExecuteAsync("UPDATE org.Branches SET IsActive = 1 WHERE Id = @p", taiz, ct);
            await ExecuteAsync("UPDATE org.Teams SET IsActive = 1 WHERE Id = @p", adenTeam, ct);
        }
    }

    [Fact]
    public async Task UpdateAccess_RejectsInvalidUnits_AndKeepsTheUsersAccess()
    {
        var ct = TestContext.Current.CancellationToken;
        var admin = await factory.CreateClientForAsync(SmartRepApiFactory.AdminUser);
        var userId = await CreateFinanceManagerAsync(admin, ct);
        var (hq, taiz) = (await BranchAsync("HQ", ct), await BranchAsync("TAZ", ct));
        var adenTeam = await TeamAsync("TM-ADN", ct);

        await ShouldFail(
            UpdateAsync(admin, userId, Roles.SalesRep, "Own", hq, adenTeam, null, ct), HttpStatusCode.UnprocessableEntity, "Identity.ScopeTeamInOtherBranch", ct);
        try
        {
            await ExecuteAsync("UPDATE org.Branches SET IsActive = 0 WHERE Id = @p", taiz, ct);
            await ShouldFail(
                UpdateAsync(admin, userId, Roles.SalesManager, "Branch", taiz, null, null, ct), HttpStatusCode.UnprocessableEntity, "Identity.ScopeBranchInactive", ct);
        }
        finally
        {
            await ExecuteAsync("UPDATE org.Branches SET IsActive = 1 WHERE Id = @p", taiz, ct);
        }

        (await RolesOfAsync(userId, ct)).ShouldBe([Roles.FinanceManager]);
        (await CountAsync($"SELECT COUNT(*) FROM [identity].Users WHERE Id = @p AND ScopeLevel = {(int)ScopeLevel.Company} AND BranchId IS NULL", userId, ct))
            .ShouldBe(1);
    }

    [Fact]
    public async Task Create_RecordsTheFirstTeamInStaffingHistory_LikeAnyLaterMove()
    {
        var ct = TestContext.Current.CancellationToken;
        var admin = await factory.CreateClientForAsync(SmartRepApiFactory.AdminUser);
        var (aden, adenTeam) = (await BranchAsync("ADN", ct), await TeamAsync("TM-ADN", ct));

        var response = await CreateAsync(admin, NewUserName(), Roles.SalesRep, "Own", aden, adenTeam, null, ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(ct));
        var userId = await response.Content.ReadFromJsonAsync<Guid>(ct);

        (await CountAsync($"SELECT COUNT(*) FROM [identity].Users WHERE Id = @p AND TeamId = '{adenTeam}'", userId, ct)).ShouldBe(1);
        (await CountAsync(
            $"""
            SELECT COUNT(*) FROM [identity].TeamChanges
            WHERE UserId = @p AND FromTeamId IS NULL AND ToTeamId = '{adenTeam}' AND BranchId = '{aden}' AND Kind = 'Rep' AND ChangedByName <> N''
            """, userId, ct)).ShouldBe(1);

        // لا يبقى مندوب تجريبي نشطاً في فريق عدن لبقية الاختبارات
        (await admin.PutAsJsonAsync($"/api/v1/identity/users/{userId}/active", new { isActive = false }, ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Create_IsAtomic_NoUserIsLeftWithoutRoles_WhenRolesCannotBeSaved()
    {
        var ct = TestContext.Current.CancellationToken;
        var admin = await factory.CreateClientForAsync(SmartRepApiFactory.AdminUser);
        var userName = NewUserName();

        // الدور معروف في الكود، ولا يجده متجر الهوية في القاعدة، فتفشل إضافته بعد إنشاء المستخدم
        await using (await DisableRoleAsync(Roles.FinanceManager, ct))
        {
            (await CreateAsync(admin, userName, Roles.FinanceManager, "Company", null, null, null, ct)).StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        }

        (await CountAsync("SELECT COUNT(*) FROM [identity].Users WHERE UserName = @p", userName, ct)).ShouldBe(0);
    }

    [Fact]
    public async Task UpdateAccess_IsAtomic_TheUserKeepsTheOldRoles_WhenNewRolesCannotBeSaved()
    {
        var ct = TestContext.Current.CancellationToken;
        var admin = await factory.CreateClientForAsync(SmartRepApiFactory.AdminUser);
        var userId = await CreateFinanceManagerAsync(admin, ct);
        var (hq, warehouse) = (await BranchAsync("HQ", ct), await LocationAsync("WH-MAIN", ct));

        // إزالة الدور القديم تنجح، ثم تفشل إضافة الجديد: يجب ألا يبقى المستخدم بلا دور
        await using (await DisableRoleAsync(Roles.WarehouseKeeper, ct))
        {
            (await UpdateAsync(admin, userId, Roles.WarehouseKeeper, "Warehouse", hq, null, warehouse, ct)).StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        }

        (await RolesOfAsync(userId, ct)).ShouldBe([Roles.FinanceManager]);
    }

    // ---------------------------------------------------------------------------

    private static string NewUserName() => $"assign-{Guid.NewGuid():N}"[..21];

    private static Task<HttpResponseMessage> CreateAsync(
        HttpClient admin, string userName, string role, string level, Guid? branchId, Guid? teamId, Guid? warehouseId, CancellationToken ct) =>
        admin.PostAsJsonAsync("/api/v1/identity/users", new
        {
            userName,
            fullName = "موظف اختبار الإسناد",
            temporaryPassword = SmartRepApiFactory.Password,
            roles = new[] { role },
            scopeLevel = level,
            branchId,
            teamId,
            warehouseId,
        }, ct);

    private static Task<HttpResponseMessage> UpdateAsync(
        HttpClient admin, Guid userId, string role, string level, Guid? branchId, Guid? teamId, Guid? warehouseId, CancellationToken ct) =>
        admin.PutAsJsonAsync($"/api/v1/identity/users/{userId}/access", new { roles = new[] { role }, scopeLevel = level, branchId, teamId, warehouseId }, ct);

    private static async Task<Guid> CreateFinanceManagerAsync(HttpClient admin, CancellationToken ct)
    {
        var response = await CreateAsync(admin, NewUserName(), Roles.FinanceManager, "Company", null, null, null, ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(ct));
        return await response.Content.ReadFromJsonAsync<Guid>(ct);
    }

    /// <summary>يرجع رسالة الرفض العربية بعد التحقق من الحالة والرمز.</summary>
    private static async Task<string> ShouldFail(Task<HttpResponseMessage> request, HttpStatusCode status, string code, CancellationToken ct)
    {
        using var response = await request;
        var body = await response.Content.ReadAsStringAsync(ct);
        response.StatusCode.ShouldBe(status, body);
        var root = JsonDocument.Parse(body).RootElement;
        root.GetProperty("code").GetString().ShouldBe(code, body);
        return root.GetProperty("detail").GetString()!;
    }

    /// <summary>
    /// يغيّر الاسم المعياري للدور في القاعدة فلا يجده متجر الهوية، كأن جدول الأدوار تلف، ويعيده عند التخلص من الناتج.
    /// الاختبارات في مجموعة واحدة متتابعة، فلا يدخل غيرها بهذا الدور أثناء ذلك.
    /// </summary>
    private static async Task<IAsyncDisposable> DisableRoleAsync(string role, CancellationToken ct)
    {
        var normalized = role.ToUpperInvariant();
        (await ExecuteAsync("UPDATE [identity].Roles SET NormalizedName = NormalizedName + N'-OFF' WHERE NormalizedName = @p", normalized, ct)).ShouldBe(1);
        return new Restore(() => ExecuteAsync("UPDATE [identity].Roles SET NormalizedName = @p WHERE NormalizedName = @p + N'-OFF'", normalized, CancellationToken.None));
    }

    private sealed class Restore(Func<Task<int>> action) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync() => (await action()).ShouldBe(1);
    }

    private static async Task<string[]> RolesOfAsync(Guid userId, CancellationToken ct)
    {
        await using var connection = await OpenAsync(ct);
        await using var command = Command(
            "SELECT r.Name FROM [identity].UserRoles ur JOIN [identity].Roles r ON r.Id = ur.RoleId WHERE ur.UserId = @p ORDER BY r.Name", userId, connection);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var roles = new List<string>();
        while (await reader.ReadAsync(ct))
        {
            roles.Add(reader.GetString(0));
        }

        return [.. roles];
    }

    private static Task<Guid> BranchAsync(string code, CancellationToken ct) => IdAsync("SELECT Id FROM org.Branches WHERE Code = @p", code, ct);

    private static Task<Guid> TeamAsync(string code, CancellationToken ct) => IdAsync("SELECT Id FROM org.Teams WHERE Code = @p", code, ct);

    private static Task<Guid> LocationAsync(string code, CancellationToken ct) => IdAsync("SELECT Id FROM inv.Locations WHERE Code = @p", code, ct);

    private static async Task<Guid> IdAsync(string sql, string code, CancellationToken ct)
    {
        await using var connection = await OpenAsync(ct);
        await using var command = Command(sql, code, connection);
        return (Guid)(await command.ExecuteScalarAsync(ct))!;
    }

    private static async Task<int> CountAsync(string sql, object parameter, CancellationToken ct)
    {
        await using var connection = await OpenAsync(ct);
        await using var command = Command(sql, parameter, connection);
        return (int)(await command.ExecuteScalarAsync(ct))!;
    }

    private static async Task<int> ExecuteAsync(string sql, object parameter, CancellationToken ct)
    {
        await using var connection = await OpenAsync(ct);
        await using var command = Command(sql, parameter, connection);
        return await command.ExecuteNonQueryAsync(ct);
    }

    private static async Task<SqlConnection> OpenAsync(CancellationToken ct)
    {
        var connection = new SqlConnection(SmartRepApiFactory.DatabaseConnectionString);
        await connection.OpenAsync(ct);
        return connection;
    }

    /// <summary>المعامل الوحيد @p: رمز أو اسم أو معرّف.</summary>
    private static SqlCommand Command(string sql, object parameter, SqlConnection connection)
    {
        var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@p", parameter);
        return command;
    }
}
