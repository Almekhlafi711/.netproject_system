using System.Net.Http.Json;

namespace SmartRep.IntegrationTests.Infrastructure;

/// <summary>
/// F2.2: أثر قرار الاعتماد يُنفَّذ بعد حفظ القرار، في الخلفية عبر الـ Outbox. فالاختبار الذي يفحص المستند بعد القرار
/// ينتظر أولاً أن يُبلَّغ المحرك بنتيجة التنفيذ (منفّذ أو تعذّر).
/// </summary>
public static class ApprovalExecution
{
    public sealed record Step(string Action, string ActorName, string? Note);

    public sealed record Request(
        Guid Id, string Type, Guid SourceId, string Status, string Execution, string? ExecutionError, DateTime? DecidedAtUtc, List<Step> Steps);

    public sealed record BoxPage<T>(List<T> Items, int Page, int PageSize, int TotalCount, int TotalPages);

    /// <summary>
    /// الصندوق كاملاً بصفحاته (F2.12: الصناديق مرقّمة). فلا يعتمد الاختبار على أن يقع طلبه في الصفحة الأولى، ومهلته عادة
    /// آخر ما في «المعلّق».
    /// </summary>
    public static async Task<List<T>> BoxAsync<T>(HttpClient client, string box, CancellationToken ct)
    {
        var all = new List<T>();
        for (var page = 1; ; page++)
        {
            var result = (await client.GetFromJsonAsync<BoxPage<T>>($"/api/v1/gov/approvals?box={box}&page={page}&pageSize=200", ct))!;
            all.AddRange(result.Items);
            if (page >= result.TotalPages)
            {
                return all;
            }
        }
    }

    /// <summary>آخر طلب حُسم على المستند بعد أن تُعرف نتيجة تنفيذه. <paramref name="client"/> صاحب الطلب أو معتمِد في نطاقه.</summary>
    public static async Task<Request> WaitAsync(HttpClient client, Guid sourceId, CancellationToken ct)
    {
        for (var i = 0; i < 120; i++)
        {
            var request = (await BoxAsync<Request>(client, "History", ct))
                .Where(r => r.SourceId == sourceId)
                .OrderByDescending(r => r.DecidedAtUtc)
                .FirstOrDefault();
            if (request is not null && request.Execution != "Pending")
            {
                return request;
            }

            await Task.Delay(250, ct);
        }

        throw new TimeoutException($"لم تُعرف نتيجة تنفيذ قرار المستند {sourceId} خلال 30 ثانية.");
    }

    /// <summary>
    /// F2.2b: طلب الاعتماد يُنشأ من حدث المستند بعد حفظه، في الخلفية. فينتظر الاختبار ظهور الطلب المفتوح على المستند
    /// قبل أن يقرر فيه. <paramref name="client"/> صاحب الطلب أو معتمِد في نطاقه.
    /// </summary>
    public static async Task<Request> OpenedAsync(HttpClient client, Guid sourceId, CancellationToken ct)
    {
        for (var i = 0; i < 120; i++)
        {
            var request = (await BoxAsync<Request>(client, "Pending", ct)).SingleOrDefault(r => r.SourceId == sourceId);
            if (request is not null)
            {
                return request;
            }

            await Task.Delay(250, ct);
        }

        throw new TimeoutException($"لم يُفتح طلب اعتماد للمستند {sourceId} خلال 30 ثانية.");
    }
}
