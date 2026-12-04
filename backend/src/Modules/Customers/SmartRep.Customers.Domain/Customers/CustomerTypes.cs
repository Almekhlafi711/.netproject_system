namespace SmartRep.Customers.Domain.Customers;

/// <summary>شريحة العميل: تؤثر في قائمة أسعاره، وفي تحليل ربحية القنوات (FR-32).</summary>
public enum CustomerSegment
{
    Retail = 0,
    Wholesale = 1,
    Supermarket = 2,
    HoReCa = 3,
    Kiosk = 4,
    Institution = 5,
}

/// <summary>
/// حالة العميل (القسم 3.8.5) كما في الـ ERP (ADR-0009): نشط، أو موقوف هناك فلا بيع له ولا زيارة جديدة. لا يُحذف في أي مسار،
/// فيبقى تاريخه متاحاً للتحليل.
/// </summary>
public enum CustomerStatus
{
    Active = 0,
    Suspended = 1,
}

/// <summary>من يتحمل متابعة دين العميل القائم عند تحويله لمندوب آخر (FR-07).</summary>
public enum DebtResponsibility
{
    /// <summary>الديون السابقة تبقى على المندوب السابق حتى تحصيلها، والجديد مسؤول عمّا يبيعه هو.</summary>
    PreviousRep = 0,

    /// <summary>ينتقل الرصيد القائم كله إلى مسؤولية المندوب الجديد.</summary>
    NewRep = 1,
}

/// <summary>المندوب كما يُحفظ مع الإسناد: معرّفه واسمه وفريقه لحظة الإسناد.</summary>
public sealed record RepInfo(Guid UserId, string Name, Guid? TeamId);

/// <summary>
/// بيانات العميل كما يملكها الـ ERP (ADR-0009)، والفرع وقائمة الأسعار بمعرّفاتهما عندنا بعد مطابقة رمزيهما. قائمة الأسعار
/// الفارغة = الافتراضية.
/// </summary>
public sealed record CustomerSourceData(
    string Code, string Name, string? LegalName, string? Phone, string? City, string? Address, string? TaxNumber,
    string? CommercialRegister, decimal CreditLimit, int PaymentTermDays, Guid? PriceListId, Guid BranchId, bool IsActive);

/// <summary>
/// ما تملكه المنصة من بيانات العميل (D3.5): تنظيمه الميداني (الشريحة، المنطقة)، وموقعه المؤكد ونطاقه الجغرافي، ومن يُسأل
/// عنه في الزيارة، والملاحظات. لا تمسها المزامنة أبداً.
/// </summary>
public sealed record CustomerFieldProfile(
    CustomerSegment Segment, Guid? TerritoryId, string? ContactPerson, decimal? Latitude, decimal? Longitude, int? GeofenceMeters, string? Notes);

/// <summary>بيانات عميل يُفتح من مستهدف معتمد (FR-03)، حتى يصير طلب إنشاء في الـ ERP (F3.7).</summary>
public sealed record CustomerProfile(
    string Name,
    string? LegalName,
    CustomerSegment Segment,
    Guid? TerritoryId,
    string? ContactPerson,
    string? Phone,
    string? City,
    string? Address,
    decimal? Latitude,
    decimal? Longitude,
    int? GeofenceMeters,
    string? TaxNumber,
    string? CommercialRegister,
    string? Notes);
