using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Catalog.Domain.PriceLists;

/// <summary>سعر صنف في القائمة كما يرد من الـ ERP، والصنف معروف في نسخة الأصناف.</summary>
public sealed record SourcePrice(Guid ProductId, string ProductCode, decimal Price);

/// <summary>بيانات القائمة كما يملكها الـ ERP: رأسها وأسعار أصنافها كلها.</summary>
public sealed record PriceListSourceData(
    string Code, string Name, string Currency, DateOnly ValidFrom, DateOnly? ValidTo, bool IsDefault, bool IsActive,
    IReadOnlyList<SourcePrice> Prices);

/// <summary>حد أدنى يضبطه مدير المبيعات لصنف في القائمة.</summary>
public sealed record MinPriceInput(Guid ProductId, decimal MinPrice);

/// <summary>
/// قائمة الأسعار (FR-04): نسخة قراءة من مجال المبيعات في الـ ERP بأسعار أصنافها وسريانها وافتراضيتها (ADR-0009). كل عميل
/// يُربط بقائمة، وغير المرتبط يأخذ الافتراضية. <b>الحد الأدنى للسعر وحده محلي</b> يضبطه مدير المبيعات (D3.1): سعر جديد من
/// الـ ERP يبدأ حده بالسعر نفسه، وسعر ينزل تحت الحد يجعل الحد هو السعر ويُنبَّه المدير.
/// </summary>
public sealed class PriceList : AuditableAggregateRoot, IExternallyOwned
{
    public const int CodeMaxLength = 20;
    public const int NameMaxLength = 120;

    private readonly List<PriceListLine> _lines = [];

    private PriceList(Guid id, Guid companyId)
        : base(id)
    {
        CompanyId = companyId;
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

    /// <summary>القائمة التي تُطبَّق على العميل غير المرتبط بقائمة. واحدة لكل شركة كما في الـ ERP.</summary>
    public bool IsDefault { get; private set; }

    public bool IsActive { get; private set; }

    public string? ExternalId { get; private set; }

    public string? SourceSystem { get; private set; }

    public DateTime? SyncedAtUtc { get; private set; }

    public DateTime? SourceModifiedAtUtc { get; private set; }

    public IReadOnlyCollection<PriceListLine> Lines => _lines.AsReadOnly();

    public static Result<PriceList> FromSource(
        Guid companyId, string externalId, string sourceSystem, PriceListSourceData data, DateTime sourceModifiedAtUtc, DateTime nowUtc)
    {
        var list = new PriceList(SequentialGuid.New(), companyId) { IsActive = data.IsActive };
        var applied = list.ApplyFromSource(externalId, sourceSystem, data, sourceModifiedAtUtc, nowUtc);
        return applied.IsFailure ? applied.Error : list;
    }

    /// <summary>
    /// تطبيق نسخة واردة من الـ ERP (أو ربط قائمة محلية قائمة بالرمز). الأسعار تُستبدل كما وردت: السطر القائم يبقى بحدّه
    /// المحلي ما دام السعر فوقه، والصنف الذي خرج من القائمة يخرج من النسخة. النسخة الأقدم من المحفوظة لا تُطبَّق.
    /// </summary>
    public Result<SourceChange> ApplyFromSource(
        string externalId, string sourceSystem, PriceListSourceData data, DateTime sourceModifiedAtUtc, DateTime nowUtc)
    {
        var code = CatalogCode.Normalize(data.Code);
        if (!CatalogCode.IsValid(code, CodeMaxLength))
        {
            return CatalogErrors.InvalidCode(data.Code);
        }

        if (Invalid(code, data) is { } error)
        {
            return error;
        }

        if (this.IsLinkedElsewhere(externalId, sourceSystem))
        {
            return CatalogErrors.LinkedElsewhere(Code);
        }

        if (this.HasNewerThan(sourceModifiedAtUtc))
        {
            return SourceChange.Unchanged;
        }

        var wasActive = IsActive;
        var isNew = Code is null;
        ExternalId = externalId;
        SourceSystem = sourceSystem;
        Code = code;
        Name = data.Name.Trim();
        Currency = data.Currency.Trim().ToUpperInvariant();
        ValidFrom = data.ValidFrom;
        ValidTo = data.ValidTo;
        IsDefault = data.IsDefault;
        IsActive = data.IsActive;
        SourceModifiedAtUtc = sourceModifiedAtUtc;
        SyncedAtUtc = nowUtc;
        ApplyPrices(data.Prices);

        return isNew || wasActive == IsActive ? SourceChange.Updated
            : IsActive ? SourceChange.Reactivated
            : SourceChange.Deactivated;
    }

    /// <summary>
    /// الحد الأدنى للسعر (BR-05، D3.1): يضبطه مدير المبيعات لأصناف في القائمة، أكبر من صفر ولا يتجاوز سعرها. البيع دونه
    /// يحتاج اعتماداً.
    /// </summary>
    public Result SetMinPrices(IReadOnlyCollection<MinPriceInput> minimums)
    {
        if (minimums.Select(m => m.ProductId).Distinct().Count() != minimums.Count)
        {
            return Result.Failure(CatalogErrors.DuplicateProductInList);
        }

        var lines = new List<(PriceListLine Line, decimal MinPrice)>(minimums.Count);
        foreach (var minimum in minimums)
        {
            if (_lines.Find(l => l.ProductId == minimum.ProductId) is not { } line)
            {
                return Result.Failure(CatalogErrors.ProductNotInList);
            }

            if (minimum.MinPrice <= 0 || minimum.MinPrice > line.Price)
            {
                return Result.Failure(CatalogErrors.InvalidMinPrice);
            }

            lines.Add((line, minimum.MinPrice));
        }

        lines.ForEach(l => l.Line.Change(l.Line.Price, l.MinPrice));
        return Result.Success();
    }

    /// <summary>صارت قائمة أخرى في الـ ERP هي الافتراضية: الافتراضية واحدة.</summary>
    public void YieldDefault() => IsDefault = false;

    public bool IsValidOn(DateOnly date) => IsActive && ValidFrom <= date && (ValidTo is null || ValidTo >= date);

    private void ApplyPrices(IReadOnlyList<SourcePrice> prices)
    {
        _lines.RemoveAll(l => prices.All(p => p.ProductId != l.ProductId));

        var lowered = new List<LoweredMinimum>();
        foreach (var price in prices)
        {
            var line = _lines.Find(l => l.ProductId == price.ProductId);
            if (line is null)
            {
                // سعر جديد بلا حد محلي: لا بيع دونه بلا اعتماد حتى يضبط المدير حده
                _lines.Add(new PriceListLine(SequentialGuid.New(), Id, price.ProductId, price.Price, price.Price));
            }
            else if (line.MinPrice > price.Price)
            {
                lowered.Add(new LoweredMinimum(price.ProductId, price.ProductCode, line.MinPrice, price.Price));
                line.Change(price.Price, price.Price);
            }
            else
            {
                line.Change(price.Price, line.MinPrice);
            }
        }

        if (lowered.Count > 0)
        {
            Raise(new PricesBelowMinimumEvent(Id, CompanyId, Code, Name, lowered));
        }
    }

    private static Error? Invalid(string code, PriceListSourceData data) =>
        string.IsNullOrWhiteSpace(data.Name) || data.Name.Trim().Length > NameMaxLength
            ? CatalogErrors.InvalidSourceData($"اسم القائمة «{code}» فارغ أو أطول من {NameMaxLength} حرفاً")
        : data.Currency.Trim().Length != 3 || !data.Currency.Trim().All(char.IsAsciiLetter)
            ? CatalogErrors.InvalidSourceData($"عملة القائمة «{code}» ليست رمزاً من 3 أحرف")
        : data.ValidTo is { } to && to < data.ValidFrom ? CatalogErrors.InvalidValidity
        : data.Prices.Select(p => p.ProductId).Distinct().Count() != data.Prices.Count ? CatalogErrors.DuplicateProductInList
        : data.Prices.FirstOrDefault(p => p.Price <= 0) is { } free
            ? CatalogErrors.InvalidSourceData($"سعر الصنف «{free.ProductCode}» في القائمة «{code}» ليس أكبر من صفر")
        : null;
}

/// <summary>سعر صنف واحد داخل قائمة أسعار، مع الحد الأدنى المحلي الذي لا يجوز البيع دونه بلا اعتماد.</summary>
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

    /// <summary>سعر البيع للوحدة قبل الخصم والضريبة، من الـ ERP.</summary>
    public decimal Price { get; private set; }

    /// <summary>أدنى سعر مسموح للوحدة (محلي، D3.1)؛ البيع دونه يحتاج اعتماداً. لا يتجاوز السعر.</summary>
    public decimal MinPrice { get; private set; }

    internal void Change(decimal price, decimal minPrice)
    {
        Price = price;
        MinPrice = minPrice;
    }
}

/// <summary>حد محلي نزل إلى سعر الـ ERP الجديد.</summary>
public sealed record LoweredMinimum(Guid ProductId, string ProductCode, decimal PreviousMinPrice, decimal Price);

/// <summary>خفّض الـ ERP أسعاراً تحت حدودها المحلية في قائمة، فصار الحد هو السعر: يُنبَّه مدير المبيعات (D3.1).</summary>
public sealed record PricesBelowMinimumEvent(Guid PriceListId, Guid CompanyId, string Code, string Name, IReadOnlyList<LoweredMinimum> Items) : DomainEvent;
