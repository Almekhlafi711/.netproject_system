using SmartRep.SharedKernel.Primitives;

namespace SmartRep.Sales.Domain.Pricing;

/// <summary>الصنف كما يُسعَّر: سعر القائمة وحده الأدنى وضريبته وتكلفته المعيارية لحظة البيع.</summary>
public sealed record PriceInfo(
    Guid ProductId, string Code, string Name, string Category, string Unit, decimal ListPrice, decimal MinPrice, decimal TaxRate, decimal UnitCost);

/// <summary>قاعدة خصم كمي كما يحتاجها التسعير.</summary>
public sealed record QuantityRule(string Name, string Target, string? Category, Guid? ProductId, decimal MinQuantity, decimal Percent);

/// <summary>سطر بعد التسعير. كل المبالغ مقرّبة بسياسة واحدة (NFR-10).</summary>
public sealed record PricedLine(
    PriceInfo Product,
    decimal Quantity,
    decimal AutoDiscountPercent,
    string? AutoRuleName,
    decimal ManualDiscountPercent,
    decimal DiscountPercent,
    decimal UnitPrice,
    decimal GrossAmount,
    decimal DiscountAmount,
    decimal NetAmount,
    decimal TaxAmount,
    decimal LineTotal,
    decimal CostAmount)
{
    /// <summary>BR-05: السعر الصافي للوحدة دون الحد الأدنى.</summary>
    public bool BelowMinPrice => UnitPrice < Product.MinPrice;

    /// <summary>هامش السطر قبل الضريبة (الصافي − التكلفة المثبّتة).</summary>
    public decimal Margin => NetAmount - CostAmount;
}

/// <summary>
/// محرك التسعير (UC-10، الخطوة 3): سعر قائمة العميل ← خصم كمي تلقائي (FR-04) ← خصم يدوي من المندوب ← الضريبة.
/// - الخصم الكمي يأتي من قواعد معتمدة مسبقاً، فلا يحتاج اعتماداً، ويُختار أعلاها انطباقاً على السطر.
/// - الخصم اليدوي يُضاف إليه، ويُقارن وحده بحد صلاحية المندوب في السياسات (BR-06).
/// - السعر الصافي لا ينزل عن الحد الأدنى في القائمة أبداً، حتى باعتماد (BR-05).
/// - تكلفة البضاعة تُثبَّت على السطر لحظة البيع ولا تتغير بعدها (BR-15).
/// </summary>
public static class PricingEngine
{
    /// <summary>
    /// مبالغ الأسطر تُقرَّب لأقرب ريال: الريال اليمني بلا كسور متداولة، فلا يظهر للعميل مبلغ لا يمكن دفعه.
    /// سعر الوحدة يبقى بأربع منازل للدقة، والتقريب في مكان واحد (NFR-10).
    /// </summary>
    public const int AmountScale = 0;

    public static PricedLine Price(PriceInfo product, decimal quantity, decimal manualDiscountPercent, IEnumerable<QuantityRule> rules)
    {
        var auto = BestRule(product, quantity, rules);
        var autoPercent = auto?.Percent ?? 0m;
        var manual = Math.Clamp(manualDiscountPercent, 0m, 100m);
        var discount = Math.Min(100m, autoPercent + manual);

        var unitPrice = Money.Round(product.ListPrice * (1m - (discount / 100m)), Money.StorageScale);
        var gross = Money.Round(quantity * product.ListPrice, AmountScale);
        var net = Money.Round(quantity * unitPrice, AmountScale);
        var tax = Money.Round(net * product.TaxRate / 100m, AmountScale);
        var cost = Money.Round(quantity * product.UnitCost, Money.DisplayScale);

        return new PricedLine(product, quantity, autoPercent, auto?.Name, manual, discount, unitPrice, gross, gross - net, net, tax, net + tax, cost);
    }

    /// <summary>أعلى قاعدة خصم تنطبق على الصنف والكمية (صنف محدد، أو فئته، أو كل الأصناف).</summary>
    public static QuantityRule? BestRule(PriceInfo product, decimal quantity, IEnumerable<QuantityRule> rules) =>
        rules.Where(r => quantity >= r.MinQuantity && r.Target switch
            {
                "Product" => r.ProductId == product.ProductId,
                "Category" => string.Equals(r.Category, product.Category, StringComparison.Ordinal),
                _ => true,
            })
            .OrderByDescending(r => r.Percent)
            .FirstOrDefault();
}
