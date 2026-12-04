namespace SmartRep.Application.Abstractions.Integration.Contracts;

/// <summary>
/// فئة أصناف كما يقدّمها مجال المخزون في الـ ERP (<c>GET /inventory/v1/product-categories</c>، ADR-0009). الصنف يحمل
/// رمزها، وعليها تُبنى أهداف المزيج (سبرنت 4، D4.4).
/// </summary>
public sealed record ProductCategoryRecord : ExternalRecord
{
    public required string Code { get; init; }

    public required string Name { get; init; }
}

/// <summary>
/// صنف كما يقدّمه مجال المخزون في الـ ERP (<c>GET /inventory/v1/products</c>، ADR-0009). سعره ليس هنا بل في قوائم الأسعار،
/// وتكلفته تكلفة الوحدة المعتمدة في الـ ERP (مدخل الربحية).
/// </summary>
public sealed record ProductRecord : ExternalRecord
{
    public required string Code { get; init; }

    public required string Name { get; init; }

    public string? Barcode { get; init; }

    /// <summary>رمز الفئة في مورد <c>product-categories</c>؛ فارغ = بلا فئة.</summary>
    public string? CategoryCode { get; init; }

    public string? Brand { get; init; }

    /// <summary>وحدة البيع (كرتون، كيس...).</summary>
    public required string Unit { get; init; }

    /// <summary>عدد الحبات في وحدة البيع.</summary>
    public int PackSize { get; init; }

    /// <summary>تكلفة الوحدة في الـ ERP.</summary>
    public decimal UnitCost { get; init; }

    /// <summary>وقت آخر تغيّر لتكلفة الوحدة في الـ ERP (UTC)، لتُعرف التكلفة السارية في كل تاريخ.</summary>
    public DateTime? UnitCostChangedAtUtc { get; init; }

    /// <summary>نسبة الضريبة من 0 إلى 100.</summary>
    public decimal TaxRate { get; init; }
}

/// <summary>
/// قائمة أسعار بأسعارها كما يقدّمها مجال المبيعات في الـ ERP (<c>GET /sales/v1/price-lists</c>، ADR-0009). القائمة سجل واحد
/// بكل أسعارها، فتغيّر سعر صنف يعيد القائمة كاملة. الحد الأدنى للسعر ليس هنا: يضبطه مدير المبيعات في المنصة (D3.1).
/// </summary>
public sealed record PriceListRecord : ExternalRecord
{
    public required string Code { get; init; }

    public required string Name { get; init; }

    /// <summary>رمز العملة (ISO 4217).</summary>
    public required string Currency { get; init; }

    public DateOnly ValidFrom { get; init; }

    public DateOnly? ValidTo { get; init; }

    /// <summary>القائمة التي تُطبَّق على العميل غير المرتبط بقائمة؛ واحدة في الشركة.</summary>
    public bool IsDefault { get; init; }

    /// <summary>سعر كل صنف في القائمة.</summary>
    public required IReadOnlyList<PriceListPriceRecord> Prices { get; init; }
}

/// <summary>سعر صنف في قائمة أسعار، والصنف برمزه في مورد <c>products</c>.</summary>
public sealed record PriceListPriceRecord
{
    public required string ProductCode { get; init; }

    public decimal Price { get; init; }
}
