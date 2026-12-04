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

    /// <summary>آخر طلب حُسم على المستند بعد أن تُعرف نتيجة تنفيذه. <paramref name="client"/> صاحب الطلب أو معتمِد في نطاقه.</summary>
    public static async Task<Request> WaitAsync(HttpClient client, Guid sourceId, CancellationToken ct)
    {
        for (var i = 0; i < 120; i++)
        {
            var request = (await client.GetFromJsonAsync<List<Request>>("/api/v1/gov/approvals?box=History", ct))!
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
            var request = (await client.GetFromJsonAsync<List<Request>>("/api/v1/gov/approvals?box=Pending", ct))!.SingleOrDefault(r => r.SourceId == sourceId);
            if (request is not null)
            {
                return request;
            }

            await Task.Delay(250, ct);
        }

        throw new TimeoutException($"لم يُفتح طلب اعتماد للمستند {sourceId} خلال 30 ثانية.");
    }
}
