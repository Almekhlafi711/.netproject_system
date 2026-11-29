using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Catalog.Domain.PriceLists;

/// <summary>سعر صنف داخل قائمة: سعر البيع والحد الأدنى الذي لا يُباع دونه (BR-05).</summary>
public sealed record PriceInput(Guid ProductId, decimal Price, decimal MinPrice);

/// <summary>
/// قائمة الأسعار (FR-04): سعر لكل صنف مع حد أدنى، ولها فترة سريان.
/// كل عميل يُربط بقائمة (جملة، تجزئة، سوبرماركت...)، وغير المرتبط يأخذ القائمة الافتراضية.
/// </summary>
public sealed class PriceList : AuditableAggregateRoot
{
    private readonly List<PriceListLine> _lines = [];

    private PriceList(Guid id, Guid companyId, string code)
        : base(id)
    {
        CompanyId = companyId;
        Code = code;
        IsActive = true;
    }

    private PriceList()
    {
    }

    public Guid CompanyId { get; private set; }

    public string Code { get; private set; } = null!;

    public string Name { get; private set; } = null!;

    /// <summary>رمز العملة (ISO 4217) لأسعار القائمة.</summary>
    public string Currency { get; private set; } = null!;

    public DateOnly ValidFrom { get; private set; }

    public DateOnly? ValidTo { get; private set; }

    /// <summary>القائمة التي تُطبَّق على العميل غير المرتبط بقائمة. واحدة فقط لكل شركة.</summary>
    public bool IsDefault { get; private set; }

    public bool IsActive { get; private set; }

    public IReadOnlyCollection<PriceListLine> Lines => _lines.AsReadOnly();

    public static Result<PriceList> Create(Guid companyId, string code, string name, string currency, DateOnly validFrom, DateOnly? validTo)
    {
        var list = new PriceList(SequentialGuid.New(), companyId, code.Trim().ToUpperInvariant());
        var updated = list.Update(name, currency, validFrom, validTo);
        if (updated.IsFailure)
        {
            return updated.Error;
        }

        return list;
    }

    public Result Update(string name, string currency, DateOnly validFrom, DateOnly? validTo)
    {
        if (validTo is { } to && to < validFrom)
        {
            return Result.Failure(CatalogErrors.InvalidValidity);
        }

        Name = name.Trim();
        Currency = currency.Trim().ToUpperInvariant();
        ValidFrom = validFrom;
        ValidTo = validTo;
        return Result.Success();
    }

    /// <summary>
    /// استبدال أسعار القائمة دفعة واحدة (شاشة تحرير الأسعار ترسل الجدول كاملاً).
    /// يُحدَّث السطر الموجود بدل حذفه وإعادة إنشائه، فيبقى سجل التدقيق واضحاً: «تغير سعر الصنف من كذا إلى كذا».
    /// </summary>
    public Result SetPrices(IReadOnlyCollection<PriceInput> prices)
    {
        if (prices.Select(p => p.ProductId).Distinct().Count() != prices.Count)
        {
            return Result.Failure(CatalogErrors.DuplicateProductInList);
        }

        foreach (var price in prices)
        {
            // BR-05: لا بيع بسعر دون الحد الأدنى؛ لذلك يجب أن يكون الحد الأدنى نفسه منطقياً
            if (price.Price <= 0 || price.MinPrice <= 0 || price.MinPrice > price.Price)
            {
                return Result.Failure(CatalogErrors.InvalidMinPrice);
            }
        }

        _lines.RemoveAll(l => prices.All(p => p.ProductId != l.ProductId));
        foreach (var price in prices)
        {
            var line = _lines.Find(l => l.ProductId == price.ProductId);
            if (line is null)
            {
                _lines.Add(new PriceListLine(SequentialGuid.New(), Id, price.ProductId, price.Price, price.MinPrice));
            }
            else
            {
                line.Change(price.Price, price.MinPrice);
            }
        }

        return Result.Success();
    }

    public void SetDefault(bool isDefault) => IsDefault = isDefault;

    public Result SetActive(bool active)
    {
        if (!active && IsDefault)
        {
            return Result.Failure(CatalogErrors.CannotDeactivateDefault);
        }

        IsActive = active;
        return Result.Success();
    }

    public bool IsValidOn(DateOnly date) => IsActive && ValidFrom <= date && (ValidTo is null || ValidTo >= date);
}

/// <summary>سعر صنف واحد داخل قائمة أسعار، مع الحد الأدنى الذي لا يجوز البيع دونه.</summary>
public sealed class PriceListLine : Entity
{
    internal PriceListLine(Guid id, Guid priceListId, Guid productId, decimal price, decimal minPrice)
        : base(id)
    {
        PriceListId = priceListId;
        ProductId = productId;
        Price = price;
        MinPrice = minPrice;
    }

    private PriceListLine()
    {
    }

    public Guid PriceListId { get; private set; }

    public Guid ProductId { get; private set; }

    /// <summary>سعر البيع الافتراضي للوحدة قبل الخصم والضريبة.</summary>
    public decimal Price { get; private set; }

    /// <summary>أدنى سعر مسموح للوحدة؛ البيع دونه يحتاج اعتماداً.</summary>
    public decimal MinPrice { get; private set; }

    internal void Change(decimal price, decimal minPrice)
    {
        Price = price;
        MinPrice = minPrice;
    }
}
