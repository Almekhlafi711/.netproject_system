using SmartRep.SharedKernel.Domain;

namespace SmartRep.Governance.Domain.Records;

/// <summary>
/// نتيجة طلب سابق محفوظة بمفتاح عدم التكرار (NFR-12). تُحذف تلقائياً بعد انتهاء صلاحيتها.
/// </summary>
[NotAudited("ذاكرة تقنية لردود الطلبات المكررة، تُحذف بعد انتهائها")]
public sealed class IdempotentRequest
{
    public Guid Id { get; init; }

    public Guid UserId { get; init; }

    public required string Key { get; init; }

    /// <summary>مسار الطلب الأصلي.</summary>
    public required string RequestPath { get; init; }

    /// <summary>رمز حالة HTTP للرد الأصلي.</summary>
    public int StatusCode { get; init; }

    /// <summary>جسم الرد الأصلي، يُعاد كما هو إن تكرر الطلب بالمفتاح نفسه (منع الازدواج عند ضعف الشبكة).</summary>
    public string? ResponseBody { get; init; }

    public DateTime CreatedAtUtc { get; init; }

    public DateTime ExpiresAtUtc { get; init; }
}
