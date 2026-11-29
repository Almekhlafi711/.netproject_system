using SmartRep.SharedKernel.Domain;

namespace SmartRep.SharedKernel.Contracts;

// ============================================================================
// أحداث قناة الموزعين والوكلاء (FR-15) والتحصيل (FR-24): يلتقطها محرك الربحية فيحمّل كل عملية بتكاليفها
// لحظة ترحيلها، ويُعامَل كل موزع ووكيل مركزَ ربحية مستقلاً (FR-26) بسلسلة الجدول 3-5.
// ============================================================================

/// <summary>سطر طلبية شريك: الإجمالي بسعر القائمة، والخصم التجاري المتفق عليه، والصافي بلا ضريبة، والتكلفة المثبّتة.</summary>
public sealed record ChannelLineFact(Guid ProductId, string ProductName, string Category, decimal Quantity, decimal Gross, decimal TradeDiscount, decimal Net, decimal Cost);

/// <summary>شريحة حافز كمي كما كانت لحظة العملية (لقطة من شروط الشريك).</summary>
public sealed record IncentiveTierFact(decimal MinQuantity, decimal BonusPercent);

/// <summary>هوية الشريك في الحدث: الموزع أو الوكيل ومنطقته (أبعاد التجميع).</summary>
public sealed record PartnerFact(Guid PartnerId, string PartnerName, string Kind, Guid? TerritoryId);

/// <summary>رُحّلت طلبية موزع/وكيل وصُرفت من المستودع.</summary>
public sealed record PartnerOrderPostedEvent(
    Guid OrderId,
    string Number,
    Guid CompanyId,
    Guid BranchId,
    PartnerFact Partner,
    DateOnly Date,
    int TermDays,
    decimal Total,
    IReadOnlyList<ChannelLineFact> Lines,
    IReadOnlyList<IncentiveTierFact> Tiers) : DomainEvent;

/// <summary>رُحّل مرتجع شريك: يُعكس بقيم الطلبية الأصلية (BR-15) ويُعاد حساب حافز الشهر.</summary>
public sealed record PartnerReturnPostedEvent(
    Guid ReturnId,
    string Number,
    Guid OrderId,
    string OrderNumber,
    Guid CompanyId,
    Guid BranchId,
    PartnerFact Partner,
    DateOnly Date,
    IReadOnlyList<ChannelLineFact> Lines,
    IReadOnlyList<IncentiveTierFact> Tiers) : DomainEvent;

/// <summary>جزء من سند قبض موزّع على مستند (فاتورة أو طلبية): مبلغه، وتاريخ المستند وأجله، وهل هو آجل.</summary>
public sealed record CollectionAllocationFact(Guid DocumentId, string DocumentNumber, DateOnly DocumentDate, int TermDays, decimal DocumentTotal, decimal Amount, bool IsCredit);

/// <summary>
/// رُحّل سند قبض (لفواتير المناديب أو لطلبيات الشركاء): تكلفة الائتمان الفعلية تُحتسب بمدة الدين الحقيقية
/// (من تاريخ المستند إلى تاريخ التحصيل) بدل الأجل المتفق عليه، فيظهر أثر العميل المتأخر على الربحية (FR-24).
/// </summary>
public sealed record CollectionPostedEvent(
    Guid ReceiptId,
    string Number,
    string Channel,
    Guid CompanyId,
    DateOnly Date,
    IReadOnlyList<CollectionAllocationFact> Allocations) : DomainEvent;

/// <summary>سُجّلت شحنة نقل لطلبية أو أكثر: تكلفتها تُحمَّل على الطلبيات التي نقلتها (الجدول 3-5).</summary>
public sealed record ShipmentRecordedEvent(
    Guid ShipmentId,
    string Number,
    Guid CompanyId,
    Guid BranchId,
    PartnerFact Partner,
    DateOnly Date,
    decimal Cost,
    string Carrier,
    IReadOnlyList<Guid> OrderIds) : DomainEvent;

/// <summary>سُجّلت حملة ترويجية في منطقة الشريك: تكلفتها تُوزَّع على أيام الحملة (الجدول 3-5).</summary>
public sealed record PromotionRecordedEvent(
    Guid CampaignId,
    string Number,
    string Name,
    Guid CompanyId,
    Guid BranchId,
    PartnerFact Partner,
    DateOnly Start,
    DateOnly End,
    decimal Cost) : DomainEvent;
