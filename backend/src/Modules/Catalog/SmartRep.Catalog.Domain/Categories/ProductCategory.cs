using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Catalog.Domain.Categories;

/// <summary>بيانات الفئة كما يملكها الـ ERP.</summary>
public sealed record ProductCategorySourceData(string Code, string Name, bool IsActive);

/// <summary>
/// فئة الأصناف (مشروبات، ألبان، منظفات...): نسخة قراءة من مجال المخزون في الـ ERP (ADR-0009، D4.4). الصنف يحمل رمزها
/// واسمها معاً؛ فالاسم يُعرض ويُجمَّع به في الربحية، والرمز ثابت تُبنى عليه أهداف المزيج.
/// </summary>
public sealed class ProductCategory : AuditableAggregateRoot, IExternallyOwned
{
    public const int CodeMaxLength = 30;
    public const int NameMaxLength = 80;

    private ProductCategory(Guid id, Guid companyId)
        : base(id)
    {
        CompanyId = companyId;
    }

    private ProductCategory()
    {
    }

    public Guid CompanyId { get; private set; }

    public string Code { get; private set; } = null!;

    public string Name { get; private set; } = null!;

    public bool IsActive { get; private set; }

    public string? ExternalId { get; private set; }

    public string? SourceSystem { get; private set; }

    public DateTime? SyncedAtUtc { get; private set; }

    public DateTime? SourceModifiedAtUtc { get; private set; }

    public static Result<ProductCategory> FromSource(
        Guid companyId, string externalId, string sourceSystem, ProductCategorySourceData data, DateTime sourceModifiedAtUtc, DateTime nowUtc)
    {
        var category = new ProductCategory(SequentialGuid.New(), companyId) { IsActive = data.IsActive };
        var applied = category.ApplyFromSource(externalId, sourceSystem, data, sourceModifiedAtUtc, nowUtc);
        return applied.IsFailure ? applied.Error : category;
    }

    /// <summary>تطبيق نسخة واردة. الأقدم من المحفوظة لا تُطبَّق، والإيقاف هناك يُقبل دائماً.</summary>
    public Result<SourceChange> ApplyFromSource(
        string externalId, string sourceSystem, ProductCategorySourceData data, DateTime sourceModifiedAtUtc, DateTime nowUtc)
    {
        var code = CatalogCode.Normalize(data.Code);
        if (!CatalogCode.IsValid(code, CodeMaxLength))
        {
            return CatalogErrors.InvalidCode(data.Code);
        }

        if (string.IsNullOrWhiteSpace(data.Name) || data.Name.Trim().Length > NameMaxLength)
        {
            return CatalogErrors.InvalidSourceData($"اسم الفئة «{code}» فارغ أو أطول من {NameMaxLength} حرفاً");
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
        IsActive = data.IsActive;
        SourceModifiedAtUtc = sourceModifiedAtUtc;
        SyncedAtUtc = nowUtc;

        return isNew || wasActive == IsActive ? SourceChange.Updated
            : IsActive ? SourceChange.Reactivated
            : SourceChange.Deactivated;
    }
}
