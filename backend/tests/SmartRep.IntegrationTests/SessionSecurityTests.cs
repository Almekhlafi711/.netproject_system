using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using SmartRep.Application.Abstractions.Security;
using SmartRep.IntegrationTests.Infrastructure;

namespace SmartRep.IntegrationTests;

/// <summary>
/// الجلسات وأمنها. F1.1: السلوك القائم مثبتاً قبل أي تعديل على الهوية: القفل بعد 5 محاولات، وانتهاء الخمول، وإيقاف حساب
/// أثناء جلسته، والجهاز المحظور. F1.3: كلمة المرور تُنهي الجلسات (إعادة التعيين كلها، وتغيير المستخدم لها ما عدا جلسته)،
/// وإعادة التفعيل تقبل الجلسة الجديدة فوراً، والجهاز المحظور يُرفض توكنه القائم.
/// كل اختبار ينشئ موظفه، فلا يمس المستخدمين التجريبيين الذين تعتمد عليهم بقية الاختبارات.
/// والوقت يُقدَّم بتعديل القاعدة (نهاية القفل، ووقت إصدار توكن التجديد) لا بالانتظار.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class SessionSecurityTests(SmartRepApiFactory factory)
{
    private const string NewPassword = "Reset-Passw0rd-2026";

    private sealed record Session(string AccessToken, string? RefreshToken, Profile User);

    private sealed record Profile(bool MustChangePassword);

    private sealed record Device(Guid Id, string DeviceId, bool IsApproved, bool IsBlocked);

    [Fact]
    public async Task Lockout_AfterFiveFailures_RejectsCorrectPasswordAndRefresh_UntilLockEnds()
    {
        var ct = TestContext.Current.CancellationToken;
        var admin = await factory.CreateClientForAsync(SmartRepApiFactory.AdminUser);
        var (_, userName) = await CreateEmployeeAsync(admin, ct);
        var client = factory.CreateClient();
        var session = await LoginAsync(client, userName, "phone-1", ct);

        // أربع محاولات فاشلة: الرد نفسه لكلمة المرور الخاطئة، والحساب غير مقفل بعد
        for (var attempt = 1; attempt <= 4; attempt++)
        {
            await ShouldFail(Login(client, userName, "wrong-password-1", "phone-1", ct), HttpStatusCode.Unauthorized, "Auth.InvalidCredentials", ct);
        }

        // الخامسة تقفل الحساب، فحتى كلمة المرور الصحيحة تُرفض بسبب القفل
        await ShouldFail(Login(client, userName, "wrong-password-1", "phone-1", ct), HttpStatusCode.Unauthorized, "Auth.LockedOut", ct);
        await ShouldFail(Login(client, userName, SmartRepApiFactory.Password, "phone-1", ct), HttpStatusCode.Unauthorized, "Auth.LockedOut", ct);

        // القفل 15 دقيقة، والجلسة القائمة لا تتجدد أثناءه
        var lockSeconds = await ScalarAsync<int>(
            "SELECT DATEDIFF(second, SYSDATETIMEOFFSET(), LockoutEnd) FROM [identity].Users WHERE UserName = @userName", userName, ct);
        lockSeconds.ShouldBeInRange(14 * 60, 15 * 60);
        await ShouldFail(Refresh(client, session.RefreshToken!, "phone-1", ct), HttpStatusCode.Unauthorized, "Auth.AccountDisabled", ct);

        // بعد انتهاء القفل يدخل بكلمة مروره، ويبدأ عدّ المحاولات من جديد
        await ExecuteAsync(
            "UPDATE [identity].Users SET LockoutEnd = DATEADD(minute, -1, SYSDATETIMEOFFSET()) WHERE UserName = @userName", userName, ct);
        await LoginAsync(client, userName, "phone-1", ct);
        await ShouldFail(Login(client, userName, "wrong-password-1", "phone-1", ct), HttpStatusCode.Unauthorized, "Auth.InvalidCredentials", ct);
    }

    [Fact]
    public async Task Lockout_IsLiftedByAdminPasswordReset()
    {
        var ct = TestContext.Current.CancellationToken;
        var admin = await factory.CreateClientForAsync(SmartRepApiFactory.AdminUser);
        var (userId, userName) = await CreateEmployeeAsync(admin, ct);
        var client = factory.CreateClient();

        for (var attempt = 1; attempt <= 5; attempt++)
        {
            await Login(client, userName, "wrong-password-1", "phone-1", ct);
        }

        await ShouldFail(Login(client, userName, SmartRepApiFactory.Password, "phone-1", ct), HttpStatusCode.Unauthorized, "Auth.LockedOut", ct);

        // من قُفل حسابه عمداً لا ينتظر 15 دقيقة: المسؤول يعيد تعيين كلمة مروره فيُفك القفل
        var reset = await admin.PostAsJsonAsync($"/api/v1/identity/users/{userId}/reset-password", new { temporaryPassword = NewPassword }, ct);
        reset.StatusCode.ShouldBe(HttpStatusCode.NoContent, await reset.Content.ReadAsStringAsync(ct));
        await LoginAsync(client, userName, "phone-1", ct, NewPassword);
    }

    [Fact]
    public async Task IdleTimeout_EndsSessionAfterIdlePlusAccessMinutes_ButNotBefore()
    {
        var ct = TestContext.Current.CancellationToken;
        var admin = await factory.CreateClientForAsync(SmartRepApiFactory.AdminUser);
        var (userId, userName) = await CreateEmployeeAsync(admin, ct);
        var client = factory.CreateClient();
        var session = await LoginAsync(client, userName, "phone-1", ct);

        // آخر نشاط = وقت إصدار توكن التجديد الحالي. المهلة: الخمول (30) + عمر توكن الوصول (15) بالقيم الافتراضية
        await BackdateActiveTokenAsync(userId, minutes: 44, ct);
        var refreshed = await Refresh(client, session.RefreshToken!, "phone-1", ct);
        refreshed.StatusCode.ShouldBe(HttpStatusCode.OK, await refreshed.Content.ReadAsStringAsync(ct));
        var rotated = (await refreshed.Content.ReadFromJsonAsync<Session>(ct))!;

        await BackdateActiveTokenAsync(userId, minutes: 46, ct);
        await ShouldFail(Refresh(client, rotated.RefreshToken!, "phone-1", ct), HttpStatusCode.Unauthorized, "Auth.IdleTimeout", ct);

        // التوكن أُبطل بسببه، فلا يُقبل مرة أخرى؛ والخمول ليس قفلاً: يدخل بكلمة مروره
        (await ScalarAsync<int>(
            "SELECT COUNT(*) FROM [identity].RefreshTokens WHERE UserId = @userId AND RevokedReason = 'idle-timeout'", userId, ct)).ShouldBe(1);
        await ShouldFail(Refresh(client, rotated.RefreshToken!, "phone-1", ct), HttpStatusCode.Unauthorized, "Auth.InvalidRefreshToken", ct);
        await LoginAsync(client, userName, "phone-1", ct);
    }

    [Fact]
    public async Task DeactivatedDuringSession_NextRequestAndRefreshAreRejected_AndReactivationNeedsNewLogin()
    {
        var ct = TestContext.Current.CancellationToken;
        var admin = await factory.CreateClientForAsync(SmartRepApiFactory.AdminUser);
        var (userId, userName) = await CreateEmployeeAsync(admin, ct);
        var client = factory.CreateClient();
        var session = await LoginAsync(client, userName, "phone-1", ct);
        (await client.GetAsync("/api/v1/auth/me", ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

        await SetActiveAsync(admin, userId, isActive: false, ct);

        // الطلب التالي مباشرة يُرفض بالتوكن نفسه، دون انتظار انتهائه ولا انتهاء التخزين المؤقت للبصمة
        (await client.GetAsync("/api/v1/auth/me", ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        await ShouldFail(Refresh(client, session.RefreshToken!, "phone-1", ct), HttpStatusCode.Unauthorized, "Auth.InvalidRefreshToken", ct);

        // الحالة تُكشف لمن يعرف كلمة المرور فقط
        await ShouldFail(Login(client, userName, SmartRepApiFactory.Password, "phone-1", ct), HttpStatusCode.Unauthorized, "Auth.AccountDisabled", ct);
        await ShouldFail(Login(client, userName, "wrong-password-1", "phone-1", ct), HttpStatusCode.Unauthorized, "Auth.InvalidCredentials", ct);

        // إعادة التفعيل لا تعيد الجلسة القديمة: بصمتها تغيّرت، فيدخل من جديد، وتُقبل جلسته الجديدة من أول طلب
        // (F1.3: كانت تُرفض حتى دقيقتين لأن الطلب المرفوض أثناء الإيقاف خزّن له بصمة فارغة)
        await SetActiveAsync(admin, userId, isActive: true, ct);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
        (await client.GetAsync("/api/v1/auth/me", ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        await LoginAsync(client, userName, "phone-1", ct);
        (await client.GetAsync("/api/v1/auth/me", ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task AdminPasswordReset_EndsEverySession()
    {
        var ct = TestContext.Current.CancellationToken;
        var admin = await factory.CreateClientForAsync(SmartRepApiFactory.AdminUser);
        var (userId, userName) = await CreateEmployeeAsync(admin, ct);
        var phone = factory.CreateClient();
        var tablet = factory.CreateClient();
        var phoneSession = await LoginAsync(phone, userName, "phone-1", ct);
        var tabletSession = await LoginAsync(tablet, userName, "tablet-1", ct);

        var reset = await admin.PostAsJsonAsync($"/api/v1/identity/users/{userId}/reset-password", new { temporaryPassword = NewPassword }, ct);
        reset.StatusCode.ShouldBe(HttpStatusCode.NoContent, await reset.Content.ReadAsStringAsync(ct));

        // من أخذ كلمة المرور القديمة لا يبقى داخلاً: توكن الوصول يُرفض من الطلب التالي، ولا يتجدد أي توكن صدر قبل إعادة التعيين
        (await phone.GetAsync("/api/v1/auth/me", ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await tablet.GetAsync("/api/v1/auth/me", ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        await ShouldFail(Refresh(phone, phoneSession.RefreshToken!, "phone-1", ct), HttpStatusCode.Unauthorized, "Auth.InvalidRefreshToken", ct);
        await ShouldFail(Refresh(tablet, tabletSession.RefreshToken!, "tablet-1", ct), HttpStatusCode.Unauthorized, "Auth.InvalidRefreshToken", ct);
        (await ScalarAsync<int>(
            "SELECT COUNT(*) FROM [identity].RefreshTokens WHERE UserId = @userId AND RevokedReason = 'password-reset'", userId, ct)).ShouldBe(2);

        // كلمة المرور القديمة لم تعد تُدخل، والمؤقتة تُدخل وتُلزم بالتغيير
        await ShouldFail(Login(phone, userName, SmartRepApiFactory.Password, "phone-1", ct), HttpStatusCode.Unauthorized, "Auth.InvalidCredentials", ct);
        (await LoginAsync(phone, userName, "phone-1", ct, NewPassword)).User.MustChangePassword.ShouldBeTrue();
        (await phone.GetAsync("/api/v1/auth/me", ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task OwnPasswordChange_EndsOtherDevices_AndKeepsTheCurrentSession()
    {
        var ct = TestContext.Current.CancellationToken;
        var admin = await factory.CreateClientForAsync(SmartRepApiFactory.AdminUser);
        var (userId, userName) = await CreateEmployeeAsync(admin, ct);
        var current = factory.CreateClient();
        var other = factory.CreateClient();
        var currentSession = await LoginAsync(current, userName, "phone-1", ct);
        var otherSession = await LoginAsync(other, userName, "phone-2", ct);

        var change = await current.PostAsJsonAsync(
            "/api/v1/auth/change-password", new { currentPassword = SmartRepApiFactory.Password, newPassword = NewPassword }, ct);
        change.StatusCode.ShouldBe(HttpStatusCode.NoContent, await change.Content.ReadAsStringAsync(ct));

        // جلسة الجهاز الآخر انتهت: لا تُقبل ولا تتجدد
        (await other.GetAsync("/api/v1/auth/me", ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        await ShouldFail(Refresh(other, otherSession.RefreshToken!, "phone-2", ct), HttpStatusCode.Unauthorized, "Auth.InvalidRefreshToken", ct);

        // الجلسة الحالية تستمر: توكن وصولها صدر بالبصمة القديمة فيُرفض، وتجديدها يصدر توكناً بالجديدة
        // (عميل الويب يجدد عند 401 ويعيد الطلب، فلا يلاحظ المستخدم شيئاً)
        (await current.GetAsync("/api/v1/auth/me", ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        var renewed = await Refresh(current, currentSession.RefreshToken!, "phone-1", ct);
        renewed.StatusCode.ShouldBe(HttpStatusCode.OK, await renewed.Content.ReadAsStringAsync(ct));
        var session = (await renewed.Content.ReadFromJsonAsync<Session>(ct))!;
        session.User.MustChangePassword.ShouldBeFalse();
        current.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
        (await current.GetAsync("/api/v1/auth/me", ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ScalarAsync<int>(
            "SELECT COUNT(*) FROM [identity].RefreshTokens WHERE UserId = @userId AND RevokedReason = 'password-changed'", userId, ct)).ShouldBe(1);

        // الجهاز الآخر يدخل بالجديدة فقط
        await ShouldFail(Login(other, userName, SmartRepApiFactory.Password, "phone-2", ct), HttpStatusCode.Unauthorized, "Auth.InvalidCredentials", ct);
        await LoginAsync(other, userName, "phone-2", ct, NewPassword);
    }

    [Fact]
    public async Task BlockedDevice_RejectsItsLoginAndRefresh_AndLeavesOtherDevices()
    {
        var ct = TestContext.Current.CancellationToken;
        var admin = await factory.CreateClientForAsync(SmartRepApiFactory.AdminUser);
        var (userId, userName) = await CreateEmployeeAsync(admin, ct);
        var lost = factory.CreateClient();
        var other = factory.CreateClient();
        var lostSession = await LoginAsync(lost, userName, "lost-phone", ct);
        var otherSession = await LoginAsync(other, userName, "other-phone", ct);

        // فقدان الهاتف: المسؤول يحظره
        var devices = (await admin.GetFromJsonAsync<List<Device>>($"/api/v1/identity/users/{userId}/devices", ct))!;
        var device = devices.Single(d => d.DeviceId == "lost-phone");
        var block = await admin.PutAsJsonAsync(
            $"/api/v1/identity/users/{userId}/devices/{device.Id}", new { isApproved = device.IsApproved, isBlocked = true }, ct);
        block.StatusCode.ShouldBe(HttpStatusCode.NoContent, await block.Content.ReadAsStringAsync(ct));

        // توكن الوصول القائم على الجهاز المحظور يُرفض من الطلب التالي، لا بعد انتهاء عمره (F1.3، الحد المعتمد 5 دقائق)،
        // وتوكن الجهاز الآخر يبقى مقبولاً دون تجديد
        (await lost.GetAsync("/api/v1/auth/me", ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await other.GetAsync("/api/v1/auth/me", ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

        // جلسة الجهاز المحظور لا تتجدد (توكناته أُبطلت مع الحظر)، ولا يدخل منه ولو بكلمة المرور الصحيحة
        await ShouldFail(Refresh(lost, lostSession.RefreshToken!, "lost-phone", ct), HttpStatusCode.Unauthorized, "Auth.InvalidRefreshToken", ct);
        await ShouldFail(Login(lost, userName, SmartRepApiFactory.Password, "lost-phone", ct), HttpStatusCode.Forbidden, "Auth.DeviceBlocked", ct);
        (await ScalarAsync<int>(
            "SELECT COUNT(*) FROM [identity].RefreshTokens WHERE UserId = @userId AND DeviceId = 'lost-phone' AND RevokedReason = 'device-blocked'",
            userId, ct)).ShouldBe(1);

        // الجهاز الآخر للمستخدم نفسه يعمل كما هو
        var otherRefresh = await Refresh(other, otherSession.RefreshToken!, "other-phone", ct);
        otherRefresh.StatusCode.ShouldBe(HttpStatusCode.OK, await otherRefresh.Content.ReadAsStringAsync(ct));
        await LoginAsync(other, userName, "other-phone", ct);

        // فك الحظر (وُجد الهاتف): يدخل منه وتُقبل جلسته من أول طلب
        var unblock = await admin.PutAsJsonAsync(
            $"/api/v1/identity/users/{userId}/devices/{device.Id}", new { isApproved = true, isBlocked = false }, ct);
        unblock.StatusCode.ShouldBe(HttpStatusCode.NoContent, await unblock.Content.ReadAsStringAsync(ct));
        await LoginAsync(lost, userName, "lost-phone", ct);
        (await lost.GetAsync("/api/v1/auth/me", ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    // ---------------------------------------------------------------------------

    private static async Task<(Guid Id, string UserName)> CreateEmployeeAsync(HttpClient admin, CancellationToken ct)
    {
        var userName = $"session-{Guid.NewGuid():N}"[..22];
        var response = await admin.PostAsJsonAsync("/api/v1/identity/users", new
        {
            userName,
            fullName = "موظف اختبار الجلسات",
            temporaryPassword = SmartRepApiFactory.Password,
            roles = new[] { Roles.FinanceManager },
            scopeLevel = "Company",
        }, ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(ct));
        return ((await response.Content.ReadFromJsonAsync<Guid>(ct))!, userName);
    }

    private static Task<HttpResponseMessage> Login(HttpClient client, string userName, string password, string deviceId, CancellationToken ct) =>
        client.PostAsJsonAsync("/api/v1/auth/login", new { userName, password, deviceId, deviceName = "Integration Test", platform = "android" }, ct);

    /// <summary>دخول ناجح من هاتف (توكن التجديد في الجسم)، ويضبط توكن الوصول على العميل.</summary>
    private static async Task<Session> LoginAsync(HttpClient client, string userName, string deviceId, CancellationToken ct, string password = SmartRepApiFactory.Password)
    {
        var response = await Login(client, userName, password, deviceId, ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(ct));
        var session = (await response.Content.ReadFromJsonAsync<Session>(ct))!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
        return session;
    }

    private static Task<HttpResponseMessage> Refresh(HttpClient client, string refreshToken, string deviceId, CancellationToken ct) =>
        client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken, deviceId }, ct);

    private static async Task SetActiveAsync(HttpClient admin, Guid userId, bool isActive, CancellationToken ct)
    {
        var response = await admin.PutAsJsonAsync($"/api/v1/identity/users/{userId}/active", new { isActive }, ct);
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent, await response.Content.ReadAsStringAsync(ct));
    }

    private static async Task ShouldFail(Task<HttpResponseMessage> request, HttpStatusCode status, string code, CancellationToken ct)
    {
        using var response = await request;
        var body = await response.Content.ReadAsStringAsync(ct);
        response.StatusCode.ShouldBe(status, body);
        JsonDocument.Parse(body).RootElement.GetProperty("code").GetString().ShouldBe(code, body);
    }

    /// <summary>يجعل توكن التجديد الساري للمستخدم صادراً قبل عدد من الدقائق، كأنه لم ينشط منذ ذلك الحين.</summary>
    private static async Task BackdateActiveTokenAsync(Guid userId, int minutes, CancellationToken ct)
    {
        var rows = await ExecuteAsync(
            $"UPDATE [identity].RefreshTokens SET CreatedAtUtc = DATEADD(minute, -{minutes}, SYSUTCDATETIME()) WHERE UserId = @userId AND RevokedAtUtc IS NULL",
            userId, ct);
        rows.ShouldBe(1);
    }

    private static async Task<int> ExecuteAsync(string sql, object parameter, CancellationToken ct)
    {
        await using var connection = new SqlConnection(SmartRepApiFactory.DatabaseConnectionString);
        await connection.OpenAsync(ct);
        await using var command = Command(sql, parameter, connection);
        return await command.ExecuteNonQueryAsync(ct);
    }

    private static async Task<T> ScalarAsync<T>(string sql, object parameter, CancellationToken ct)
    {
        await using var connection = new SqlConnection(SmartRepApiFactory.DatabaseConnectionString);
        await connection.OpenAsync(ct);
        await using var command = Command(sql, parameter, connection);
        return (T)(await command.ExecuteScalarAsync(ct))!;
    }

    /// <summary>المعامل الوحيد: اسم المستخدم (نص) أو معرّفه.</summary>
    private static SqlCommand Command(string sql, object parameter, SqlConnection connection)
    {
        var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue(parameter is Guid ? "@userId" : "@userName", parameter);
        return command;
    }
}
