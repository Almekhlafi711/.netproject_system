namespace SmartRep.Application.Abstractions.Integration.Contracts;

/// <summary>
/// رصيد ذمة عميل كما يقدّمه مجال المحاسبة في الـ ERP (<c>GET /accounting/v1/receivables</c>، D7.3): سجل لكل عميل،
/// <see cref="ExternalRecord.ExternalId"/> فيه معرّف العميل نفسه في مجال العملاء. يُسحب تزايدياً كبقية المسارات، ويحفظ
/// المنصة آخر قيمة وصلت فتستعملها إن تعذّر الاستعلام اللحظي.
/// </summary>
public sealed record ReceivableRecord : ExternalRecord
{
    /// <summary>الرصيد المدين المفتوح على العميل في الـ ERP.</summary>
    public decimal Balance { get; init; }

    /// <summary>
    /// الرصيد يشمل كل مستند رحّله الـ ERP في هذا الوقت أو قبله (بساعة الـ ERP). به يُعرف أي مستندات المنصة المرحّلة هناك
    /// داخلة فيه (وقت ترحيلها هناك ≤ هذا الوقت) فلا تُضاف مرة ثانية.
    /// </summary>
    public DateTime AsOfUtc { get; init; }
}
