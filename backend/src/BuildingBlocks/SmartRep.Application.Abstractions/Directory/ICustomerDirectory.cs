namespace SmartRep.Application.Abstractions.Directory;

/// <summary>العميل كما تحتاجه الوحدات الأخرى (التخطيط، الميدان، المبيعات).</summary>
public sealed record DirectoryCustomer(
    Guid Id,
    string Code,
    string Name,
    string Segment,
    Guid BranchId,
    Guid? TerritoryId,
    Guid? CurrentRepId,
    bool IsActive,
    decimal? Latitude,
    decimal? Longitude,
    string? Address,
    int? GeofenceMeters = null);

/// <summary>
/// بيانات العميل التجارية كما تحتاجها وحدة المبيعات لحظة البيع: قائمة أسعاره، وحده الائتماني، وأجل سداده،
/// ومندوبه الحالي (BR-06، FR-10). تُثبَّت لقطة منها على الفاتورة. <c>ExternalId</c> معرّفه في الـ ERP: به يُطلب رصيده هناك
/// (F7.5)، وفارغ للعميل غير المربوط بعد.
/// </summary>
public sealed record DirectorySalesProfile(
    Guid Id,
    string Code,
    string Name,
    string Segment,
    Guid CompanyId,
    Guid BranchId,
    Guid? PriceListId,
    decimal CreditLimit,
    int PaymentTermDays,
    Guid? CurrentRepId,
    string? CurrentRepName,
    Guid? CurrentTeamId,
    bool IsActive,
    string? Phone,
    string? Address,
    string? TaxNumber,
    bool CreditHold = false,
    string? CreditHoldReason = null,
    string? ExternalId = null);

/// <summary>شريحة حافز كمي للشريك.</summary>
public sealed record DirectoryIncentiveTier(decimal MinQuantity, decimal BonusPercent);

/// <summary>
/// الموزع أو الوكيل وشروطه التجارية كما تحتاجها وحدة التوزيع لحظة تسجيل طلبيته (FR-05، FR-15):
/// الخصم التجاري والأجل والحد الائتماني وشرائح الحوافز تُثبَّت لقطةً على الطلبية.
/// </summary>
public sealed record DirectoryPartner(
    Guid Id, Guid CompanyId, Guid BranchId, string Code, string Name, string Kind, Guid? TerritoryId,
    decimal TradeDiscountPercent, int PaymentTermDays, decimal CreditLimit, bool IsActive, DateOnly ContractStart, DateOnly? ContractEnd,
    IReadOnlyList<DirectoryIncentiveTier> Tiers, bool CreditHold = false, string? CreditHoldReason = null);

/// <summary>
/// ضبط تجاري من خارج وحدة العملاء تنفيذاً لتوصية معتمدة (FR-31): تجميد البيع الآجل لعميل أو شريك ورفعه، ومراجعة
/// الخصم التجاري للشريك (يسري على طلبياته القادمة فقط). تنفّذه وحدة العملاء ويُسجَّل في سجل التدقيق كأي تعديل.
/// </summary>
public interface ICommercialControl
{
    Task<bool> SetPartnerTradeDiscountAsync(Guid partnerId, decimal percent, CancellationToken cancellationToken);

    Task<int> SetCustomersCreditHoldAsync(IReadOnlyCollection<Guid> customerIds, bool hold, string reason, CancellationToken cancellationToken);

    Task<bool> SetPartnerCreditHoldAsync(Guid partnerId, bool hold, string reason, CancellationToken cancellationToken);
}

/// <summary>
/// دليل العملاء: عقد بين الوحدات. وحدة التخطيط تتحقق أن عملاء الخطة مسندون للمندوب نفسه
/// (القسم 3.6.2: «يتحقق النظام من أن العملاء ضمن نطاق الفريق») دون قراءة جداول crm.
/// تنفّذه وحدة العملاء، والاستعلامات تمر بنطاق المستخدم الحالي.
/// </summary>
public interface ICustomerDirectory
{
    Task<IReadOnlyList<DirectoryCustomer>> GetCustomersAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>العملاء النشطون المسندون حالياً لمندوب.</summary>
    Task<IReadOnlyList<DirectoryCustomer>> GetRepCustomersAsync(Guid repId, CancellationToken cancellationToken);

    /// <summary>البيانات التجارية لعملاء (ضمن نطاق المستخدم الحالي: المندوب لا يرى إلا عملاءه).</summary>
    Task<IReadOnlyList<DirectorySalesProfile>> GetSalesProfilesAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>
    /// البيانات التجارية لعميل واحد <b>بلا مرشح نطاق</b>: يحتاجها تنفيذ قرار الاعتماد (F7.4) ليعيد فحص حالة العميل وحده الائتماني
    /// لحظة الترحيل، والمنفّذ قد يكون معتمِداً أعلى أو مهمة خلفية لا نطاق لها. لا تُعرض لمستخدم.
    /// </summary>
    Task<DirectorySalesProfile?> GetSalesProfileForDecisionAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>معرّفات عملاء الشركة بمعرّفاتهم في الـ ERP (بلا مرشح نطاق): لتطبيق أرصدتهم الواردة بالمزامنة (F7.5).</summary>
    Task<IReadOnlyDictionary<string, Guid>> GetIdsByExternalIdAsync(Guid companyId, IReadOnlyCollection<string> externalIds, CancellationToken cancellationToken);

    /// <summary>
    /// المنطقة البيعية لكل عميل (بلا مرشح نطاق ولا بيانات حساسة): يحتاجها محرك الربحية في الخلفية
    /// لتجميع الربح حسب المنطقة (FR-25)، حيث لا يوجد مستخدم حالي.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, Guid?>> GetTerritoriesAsync(IReadOnlyCollection<Guid> customerIds, CancellationToken cancellationToken);

    /// <summary>الموزعون والوكلاء بشروطهم (ضمن نطاق المستخدم الحالي).</summary>
    Task<IReadOnlyList<DirectoryPartner>> GetPartnersAsync(IReadOnlyCollection<Guid>? ids, CancellationToken cancellationToken);

    /// <summary>عدد العملاء النشطين المسندين لكل مندوب (لموازنة العبء عند توزيع الفرق).</summary>
    Task<IReadOnlyDictionary<Guid, int>> GetRepCustomerCountsAsync(IReadOnlyCollection<Guid> repIds, CancellationToken cancellationToken);
}
