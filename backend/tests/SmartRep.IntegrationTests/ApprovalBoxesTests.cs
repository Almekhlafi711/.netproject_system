using System.Net;
using System.Net.Http.Json;
using Microsoft.Data.SqlClient;
using SmartRep.IntegrationTests.Infrastructure;

namespace SmartRep.IntegrationTests;

/// <summary>
/// صناديق مركز الاعتمادات وعداداته (قرار بوابة سبرنت 2، البند 1): المعتمِد خارج نطاق الطلب لا يراه ولا يقرر فيه (404)؛
/// والعدادات تُعدّ من القاعدة لا من صفحة، و«بانتظار قراري» يُصفّى بمن يستطيع القرار قبل أن يُقص. الطلبات تُكتب في القاعدة
/// مباشرة (أسرع من مئات المستندات، ولا أثر لها في وحدة أخرى) بوسم يخصها، وتُحذف في نهاية كل اختبار.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class ApprovalBoxesTests(SmartRepApiFactory factory)
{
    private const string Marker = "BOXES-";

    private sealed record Card(Guid Id, string Type, Guid SourceId, string Status, bool CanDecide, bool IsMine, DateTime DueAtUtc, DateTime? DecidedAtUtc);

    private sealed record TypeCount(string Type, int Count);

    private sealed record BoxPage(List<Card> Items, int Page, int PageSize, int TotalCount, int TotalPages, List<TypeCount> ByType);

    private sealed record Stats(int AwaitingMe, int PendingInScope, int Overdue, int EscalatedOpen, int DecidedToday, double AverageDecisionHours, List<TypeCount> ByType);

    private sealed record Person(Guid Id, Guid CompanyId, Guid BranchId, Guid? TeamId);

    [Fact]
    public async Task ApproverOutsideTheRequestScope_NeitherSeesItNorDecidesIt()
    {
        var ct = TestContext.Current.CancellationToken;
        var rep1 = await PersonAsync("rep1", ct);
        var otherBranch = Guid.NewGuid();
        try
        {
            // طلب في فريق المندوب الأول (الشمال) بمستوى المشرف، وطلب في فرع آخر بمستوى مدير المبيعات
            var teamRequest = await InsertAsync("team", 1, rep1, rep1.BranchId, rep1.TeamId, ct);
            var branchRequest = await InsertAsync("branch", 2, rep1, otherBranch, null, ct);

            // مشرف الفريق الآخر (الجنوب): لا يراه في أي صندوق، وقراره 404 كأن الطلب غير موجود
            var sup2 = await factory.CreateClientForAsync("sup2");
            (await CardsAsync(sup2, "Pending", ct)).ShouldNotContain(c => c.Id == teamRequest);
            (await CardsAsync(sup2, "Mine", ct)).ShouldNotContain(c => c.Id == teamRequest);
            (await DecideAsync(sup2, teamRequest, ct)).ShouldBe(HttpStatusCode.NotFound);

            // مشرف فريقه يراه ويستطيع القرار (الضابط: الطلب نفسه مرئي لصاحب النطاق)
            var sup1 = await factory.CreateClientForAsync("sup1");
            (await CardsAsync(sup1, "Mine", ct)).ShouldContain(c => c.Id == teamRequest && c.CanDecide);

            // مدير المبيعات لا يرى طلب فرع آخر ولا يقرر فيه، ويرى طلب فرعه
            var manager = await factory.CreateClientForAsync("salesmgr");
            (await CardsAsync(manager, "Pending", ct)).ShouldNotContain(c => c.Id == branchRequest);
            (await CardsAsync(manager, "Pending", ct)).ShouldContain(c => c.Id == teamRequest);
            (await DecideAsync(manager, branchRequest, ct)).ShouldBe(HttpStatusCode.NotFound);

            // والإدارة العليا ترى الشركة كلها
            var gm = await factory.CreateClientForAsync("gm");
            (await CardsAsync(gm, "Pending", ct)).ShouldContain(c => c.Id == branchRequest);

            // لم يتغير شيء بالمحاولتين المرفوضتين
            (await ScalarAsync<int>($"SELECT COUNT(*) FROM gov.ApprovalRequests WHERE Reference LIKE N'{Marker}%' AND Status = N'Pending'", ct)).ShouldBe(2);
        }
        finally
        {
            await CleanUpAsync(ct);
        }
    }

    [Fact]
    public async Task CountsAndTheDecisionBox_CoverEveryRequestInScope_NotTheFirstPage()
    {
        var ct = TestContext.Current.CancellationToken;
        var gm = await PersonAsync("gm", ct);
        var rep1 = await PersonAsync("rep1", ct);
        var now = DateTime.UtcNow;
        try
        {
            // 160 طلباً للمدير العام نفسه أقرب مهلة (لا يقرر فيها: BR-02)، ثم طلب واحد يستطيع القرار فيه بعدها؛
            // و160 قراراً اليوم. كلها فوق صفحة الـ 150 القديمة
            await ExecuteAsync(BulkSql(160, gm, "Pending", dueFrom: now.AddHours(1)), ct);
            var decidable = await InsertAsync("decidable", 3, rep1, rep1.BranchId, rep1.TeamId, ct, due: now.AddDays(2));
            await ExecuteAsync(BulkSql(160, rep1, "Approved", dueFrom: now), ct);

            var client = await factory.CreateClientForAsync("gm");
            var stats = (await client.GetFromJsonAsync<Stats>("/api/v1/gov/approvals/stats", ct))!;
            var company = $"CompanyId = '{gm.CompanyId}' AND IsDeleted = 0";

            // «بانتظار قراري» يحوي الطلب الذي يستطيع القرار فيه مهما سبقه من طلبات لا يقرر فيها، ويطابق عدّه
            var mine = await PageAsync(client, "box=Mine", ct);
            mine.Items.ShouldContain(c => c.Id == decidable);
            mine.Items.ShouldAllBe(c => c.CanDecide && !c.IsMine);
            stats.AwaitingMe.ShouldBe(mine.TotalCount);

            // المعلّق في النطاق (الشركة كلها للإدارة العليا) كما في القاعدة، والعدّ بالنوع يجمعه
            var pending = await ScalarAsync<int>($"SELECT COUNT(*) FROM gov.ApprovalRequests WHERE {company} AND Status = N'Pending'", ct);
            pending.ShouldBeGreaterThan(150);
            stats.PendingInScope.ShouldBe(pending);
            stats.ByType.Sum(t => t.Count).ShouldBe(pending);

            // الصندوق نفسه مرقّم: العدد الكلي كما في القاعدة، والصفحات (50) تمر على كل طلب مرة واحدة بترتيب المهلة
            var first = await PageAsync(client, "box=Pending&pageSize=50", ct);
            first.TotalCount.ShouldBe(pending);
            first.Items.Count.ShouldBe(50);
            first.TotalPages.ShouldBe((pending + 49) / 50);
            first.ByType.Sum(t => t.Count).ShouldBe(pending);
            var walked = new List<Card>(first.Items);
            for (var page = 2; page <= first.TotalPages; page++)
            {
                walked.AddRange((await PageAsync(client, $"box=Pending&pageSize=50&page={page}", ct)).Items);
            }

            walked.Select(c => c.Id).Distinct().Count().ShouldBe(pending);
            walked.Select(c => c.DueAtUtc).ShouldBeInOrder(SortDirection.Ascending);

            // مرشح النوع في الخادم: العدد الكلي هو عدد النوع في الصندوق
            var expenses = await PageAsync(client, "box=Pending&type=Expense&pageSize=50", ct);
            expenses.TotalCount.ShouldBe(first.ByType.Single(t => t.Type == "Expense").Count);
            expenses.Items.ShouldAllBe(c => c.Type == "Expense");

            // «المحسوم» كله لا آخر 150، الأحدث أولاً
            var history = await PageAsync(client, "box=History&pageSize=200", ct);
            history.TotalCount.ShouldBe(await ScalarAsync<int>($"SELECT COUNT(*) FROM gov.ApprovalRequests WHERE {company} AND Status <> N'Pending'", ct));
            history.TotalCount.ShouldBeGreaterThan(150);
            history.Items.Select(c => c.DecidedAtUtc).ShouldBeInOrder(SortDirection.Descending);

            // المحسوم اليوم كما في القاعدة (بتوقيت الشركة، والملغى ليس قراراً)، ومتوسط زمن القرار على آخر 30 يوماً كلها
            var todayStart = now.AddHours(3).Date.AddHours(-3);
            var decided = $"{company} AND Status NOT IN (N'Pending', N'Cancelled') AND DecidedAtUtc IS NOT NULL";
            stats.DecidedToday.ShouldBe(await ScalarAsync<int>($"SELECT COUNT(*) FROM gov.ApprovalRequests WHERE {decided} AND DecidedAtUtc >= {Iso(todayStart)}", ct));
            var hours = await DecisionHoursAsync($"SELECT RequestedAtUtc, DecidedAtUtc FROM gov.ApprovalRequests WHERE {decided} AND DecidedAtUtc >= {Iso(now.AddDays(-30))}", ct);
            stats.AverageDecisionHours.ShouldBe(Math.Round(hours.Average(), 1));
        }
        finally
        {
            await CleanUpAsync(ct);
        }
    }

    private static Task<List<Card>> CardsAsync(HttpClient client, string box, CancellationToken ct) => ApprovalExecution.BoxAsync<Card>(client, box, ct);

    private static async Task<BoxPage> PageAsync(HttpClient client, string query, CancellationToken ct) =>
        (await client.GetFromJsonAsync<BoxPage>($"/api/v1/gov/approvals?{query}", ct))!;

    private static async Task<List<double>> DecisionHoursAsync(string sql, CancellationToken ct)
    {
        await using var connection = new SqlConnection(SmartRepApiFactory.DatabaseConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var hours = new List<double>();
        while (await reader.ReadAsync(ct))
        {
            hours.Add((reader.GetDateTime(1) - reader.GetDateTime(0)).TotalHours);
        }

        return hours;
    }

    private static async Task<HttpStatusCode> DecideAsync(HttpClient client, Guid id, CancellationToken ct) =>
        (await client.PostAsJsonAsync($"/api/v1/gov/approvals/{id}/decide", new { decision = "Approve" }, ct)).StatusCode;

    private static async Task<Person> PersonAsync(string userName, CancellationToken ct)
    {
        await using var connection = new SqlConnection(SmartRepApiFactory.DatabaseConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand($"SELECT Id, CompanyId, BranchId, TeamId FROM [identity].Users WHERE UserName = N'{userName}'", connection);
        await using var reader = await command.ExecuteReaderAsync(ct);
        (await reader.ReadAsync(ct)).ShouldBeTrue($"لا مستخدم {userName}");
        return new Person(reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2), reader.IsDBNull(3) ? null : reader.GetGuid(3));
    }

    /// <summary>طلب معلّق واحد بمستواه الحالي والمطلوب، في الفرع والفريق المحددين.</summary>
    private static async Task<Guid> InsertAsync(string tag, int level, Person requester, Guid branchId, Guid? teamId, CancellationToken ct, DateTime? due = null)
    {
        var id = Guid.NewGuid();
        var now = DateTime.UtcNow;
        var team = teamId is { } t ? $"'{t}'" : "NULL";
        await ExecuteAsync(
            $"""
            INSERT gov.ApprovalRequests (Id, Type, SourceId, Title, Reference, Reason, Amount, DocumentValue, CompanyId, BranchId, TeamId,
              RequestedById, RequestedByName, RequestedAtUtc, RequiredLevel, CurrentLevel, Status, DueAtUtc, EscalationCount, CreatedAtUtc, IsDeleted, Execution)
            VALUES ('{id}', N'Expense', NEWID(), N'طلب صناديق {tag}', N'{Marker}{tag}', N'اختبار الصناديق', 1000, 1000, '{requester.CompanyId}', '{branchId}', {team},
              '{requester.Id}', N'اختبار', {Iso(now)}, {level}, {level}, N'Pending', {Iso(due ?? now.AddDays(1))}, 0, {Iso(now)}, 0, N'None')
            """, ct);
        return id;
    }

    /// <summary><paramref name="count"/> طلباً من صاحبها: معلّقة بمستوى الإدارة العليا ومهلة متدرجة، أو معتمدة ومنفّذة قبل ثوانٍ.</summary>
    private static string BulkSql(int count, Person requester, string status, DateTime dueFrom)
    {
        var decided = status != "Pending";
        var team = requester.TeamId is { } t ? $"'{t}'" : "NULL";
        return $"""
            ;WITH n AS (SELECT TOP ({count}) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS i FROM sys.all_objects)
            INSERT gov.ApprovalRequests (Id, Type, SourceId, Title, Reference, Reason, Amount, DocumentValue, CompanyId, BranchId, TeamId,
              RequestedById, RequestedByName, RequestedAtUtc, RequiredLevel, CurrentLevel, Status, DueAtUtc, EscalationCount, DecidedAtUtc, DecidedByName,
              CreatedAtUtc, IsDeleted, ExecutedAtUtc, Execution)
            SELECT NEWID(), CHOOSE(1 + i % 3, N'Expense', N'SalesInvoice', N'Custody'), NEWID(), CONCAT(N'طلب صناديق ', i), CONCAT(N'{Marker}', i),
              N'اختبار الصناديق', 1000, 1000, '{requester.CompanyId}', '{requester.BranchId}', {team}, '{requester.Id}', N'اختبار',
              {(decided ? $"DATEADD(HOUR, -2, DATEADD(SECOND, -i, {Iso(dueFrom)}))" : Iso(DateTime.UtcNow))}, 3, 3, N'{status}',
              DATEADD(SECOND, i, {Iso(dueFrom)}), 0,
              {(decided ? $"DATEADD(SECOND, -i, {Iso(dueFrom)})" : "NULL")}, {(decided ? "N'اختبار'" : "NULL")},
              SYSUTCDATETIME(), 0, {(decided ? $"DATEADD(SECOND, -i, {Iso(dueFrom)})" : "NULL")}, {(decided ? "N'Executed'" : "N'None'")}
            FROM n
            """;
    }

    private static string Iso(DateTime utc) => $"CAST('{utc:yyyy-MM-ddTHH:mm:ss.fffffff}' AS datetime2)";

    private static Task CleanUpAsync(CancellationToken ct) =>
        ExecuteAsync($"DELETE FROM gov.ApprovalRequests WHERE Reference LIKE N'{Marker}%'", ct);

    private static async Task ExecuteAsync(string sql, CancellationToken ct)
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
}
