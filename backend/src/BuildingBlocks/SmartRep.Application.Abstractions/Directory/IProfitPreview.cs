using SmartRep.SharedKernel.Contracts;

namespace SmartRep.Application.Abstractions.Directory;

/// <summary>سطر طلبية مسعّر قبل ترحيله: القيم كما ستُرحَّل تماماً (الإجمالي والخصم التجاري والصافي والتكلفة المثبّتة).</summary>
public sealed record PreviewLine(Guid ProductId, string Name, string Category, decimal Quantity, decimal Gross, decimal TradeDiscount, decimal Net, decimal Cost);

public sealed record PartnerOrderPreviewRequest(
    Guid CompanyId, Guid PartnerId, DateOnly Date, int TermDays, decimal Total, IReadOnlyList<PreviewLine> Lines, IReadOnlyList<IncentiveTierFact> Tiers);

/// <summary>بند في سلسلة ربح الطلبية المتوقعة. Estimated: مقدَّر من تاريخ الشريك (النقل والترويج) لا محسوب من الطلبية نفسها.</summary>
public sealed record PreviewItem(string Key, string Name, decimal Amount, string Basis, bool Estimated = false);

/// <summary>صافي ربح الطلبية المتوقع قبل التوريد، بالمحرك نفسه الذي سيحمّلها بعد الترحيل.</summary>
public sealed record OrderProfitPreview(
    decimal GrossSales, decimal TradeDiscount, decimal NetSales, decimal Cogs, decimal GrossProfit, decimal NetProfit, decimal NetMargin,
    IReadOnlyList<PreviewItem> Costs, bool Loss, string Summary);

/// <summary>
/// معاينة ربحية عملية قبل حدوثها (FR-30: الوقف اللحظي لنزيف الأرباح). تنفّذها وحدة الربحية، وتستدعيها وحدة التوزيع
/// عند إدخال طلبية الشريك: الطلبية الخاسرة تُوقف بلا توريد وتُرفع لقرار الإدارة مع أرقامها.
/// </summary>
public interface IProfitPreview
{
    Task<OrderProfitPreview> PreviewPartnerOrderAsync(PartnerOrderPreviewRequest request, CancellationToken cancellationToken);
}
