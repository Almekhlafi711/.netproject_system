namespace SmartRep.Application.Abstractions.Integration.Contracts;

/// <summary>
/// عميل كما يقدّمه مجال العملاء في الـ ERP (<c>GET /crm/v1/customers</c>، ADR-0009): بياناته التجارية والمالية وحدها. أما
/// الموقع والنطاق والشريحة والمنطقة والإسناد فملك المنصة ولا تأتي من هنا. والعميل الموقوف هناك يصل <c>isActive: false</c>.
/// </summary>
public sealed record CustomerRecord : ExternalRecord
{
    public required string Code { get; init; }

    public required string Name { get; init; }

    /// <summary>الاسم القانوني في السجل التجاري (للفواتير الضريبية).</summary>
    public string? LegalName { get; init; }

    public string? Phone { get; init; }

    public string? City { get; init; }

    public string? Address { get; init; }

    public string? TaxNumber { get; init; }

    public string? CommercialRegister { get; init; }

    /// <summary>الحد الائتماني.</summary>
    public decimal CreditLimit { get; init; }

    /// <summary>أجل السداد بالأيام (0 = نقدي).</summary>
    public int PaymentTermDays { get; init; }

    /// <summary>رمز قائمة أسعاره في مورد <c>price-lists</c>؛ فارغ = القائمة الافتراضية.</summary>
    public string? PriceListCode { get; init; }

    /// <summary>رمز فرعه في مورد <c>branches</c> بمجال المحاسبة.</summary>
    public required string BranchCode { get; init; }

    /// <summary>
    /// مفتاح منع التكرار لطلب الإنشاء الذي أنشأ هذا العميل (<c>POST /crm/v1/customer-requests</c>)، إن أُنشئ من طلب المنصة؛
    /// به يُربط بالعميل المستهدف الذي طلبه.
    /// </summary>
    public string? RequestId { get; init; }
}

/// <summary>
/// موزع أو وكيل كما يقدّمه مجال العملاء في الـ ERP (<c>GET /crm/v1/partners</c>، ADR-0009): بياناته وشروطه التجارية وعقده.
/// أما منطقته البيعية وشرائح حوافزه الكمية فملك المنصة (D3.3).
/// </summary>
public sealed record PartnerRecord : ExternalRecord
{
    public const string Distributor = "distributor";
    public const string Agent = "agent";

    public required string Code { get; init; }

    public required string Name { get; init; }

    /// <summary><c>distributor</c> (يشتري ويعيد البيع) أو <c>agent</c> (يبيع باسم الشركة بعمولة).</summary>
    public required string Kind { get; init; }

    public string? ContactPerson { get; init; }

    public string? Phone { get; init; }

    public string? City { get; init; }

    public string? Address { get; init; }

    public decimal CreditLimit { get; init; }

    public int PaymentTermDays { get; init; }

    /// <summary>نسبة الخصم التجاري في عقده (0–100).</summary>
    public decimal TradeDiscountPercent { get; init; }

    public DateOnly ContractStart { get; init; }

    /// <summary>نهاية العقد؛ فارغ = مفتوح المدة.</summary>
    public DateOnly? ContractEnd { get; init; }

    /// <summary>رمز الفرع الذي يتبعه في مورد <c>branches</c> بمجال المحاسبة.</summary>
    public required string BranchCode { get; init; }
}

/// <summary>
/// طلب إنشاء عميل في الـ ERP من عميل مستهدف اعتمدته المنصة (<c>POST /crm/v1/customer-requests</c>، ADR-0009 القرار 7).
/// يُرسل بمفتاح منع تكرار هو معرّف المستهدف، ويعود العميل بمسار العملاء حاملاً المفتاح في <c>requestId</c>. والـ ERP يقرر
/// الرمز والحد الائتماني والأجل.
/// </summary>
public sealed record CustomerCreationRequest
{
    public required string Name { get; init; }

    public string? LegalName { get; init; }

    public string? Phone { get; init; }

    public string? City { get; init; }

    public string? Address { get; init; }

    public string? TaxNumber { get; init; }

    public string? CommercialRegister { get; init; }

    /// <summary>رمز الفرع الذي يتبعه العميل.</summary>
    public required string BranchCode { get; init; }

    /// <summary>رمز قائمة الأسعار المقترحة؛ فارغ = يقررها الـ ERP.</summary>
    public string? PriceListCode { get; init; }

    /// <summary>ما يلزم الـ ERP معرفته من المراجعة (تقدير المشتريات، ملاحظة الرافع).</summary>
    public string? Notes { get; init; }
}
