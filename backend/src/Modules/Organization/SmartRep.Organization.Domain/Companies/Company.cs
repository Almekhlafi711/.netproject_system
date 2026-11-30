using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Organization.Domain.Companies;

/// <summary>
/// الشركة: قمة الهيكل التنظيمي (شركة ← فرع ← منطقة ← فريق ← مندوب، القسم 3.9.1). ملفها (الاسم، الرقم الضريبي) نسخة قراءة
/// من مجال المحاسبة في نظام الـ ERP (ADR-0007): لا يعدّله أحد في المنصة. التثبيت يُنشئ السجل برمز الشركة فقط، وتملأ
/// المزامنة الأولى بياناته وتربطه بالـ ERP.
/// </summary>
public sealed class Company : AuditableAggregateRoot, IExternallyOwned
{
    private Company(Guid id, string code, string name)
        : base(id)
    {
        Code = code;
        Name = name;
        IsActive = true;
    }

    private Company()
    {
    }

    /// <summary>رمز الشركة؛ يطابق رمزها في الـ ERP.</summary>
    public string Code { get; private set; } = null!;

    public string Name { get; private set; } = null!;

    /// <summary>الرقم الضريبي، يظهر في الفواتير الرسمية. مصدره الـ ERP وحده.</summary>
    public string? TaxNumber { get; private set; }

    public bool IsActive { get; private set; }

    public string? ExternalId { get; private set; }

    public string? SourceSystem { get; private set; }

    public DateTime? SyncedAtUtc { get; private set; }

    public DateTime? SourceModifiedAtUtc { get; private set; }

    /// <summary>سجل التثبيت: رمز الشركة في الـ ERP واسم مؤقت حتى أول مزامنة.</summary>
    public static Company Create(string code, string provisionalName) =>
        new(SequentialGuid.New(), CodeFormat.Normalize(code), provisionalName.Trim());

    /// <summary>
    /// تطبيق ملف الشركة الوارد من الـ ERP. الربط الأول يشترط تطابق الرمز، فلا تُربط شركة بشركة أخرى في الـ ERP. بعد الربط
    /// يتبع الاسمُ والرقمُ الضريبي الـ ERP، ويبقى رمز التثبيت ثابتاً: هو هوية التثبيت التي يبحث بها زرع التشغيل
    /// (<c>Seed:CompanyCode</c>)، وتغييره كان سيجعل التشغيل التالي ينشئ شركة مكررة.
    /// يعيد false إن كانت النسخة الواردة أقدم من المحفوظة أو مطابقة لها.
    /// </summary>
    public Result<bool> ApplyFromSource(
        string externalId, string sourceSystem, string code, string name, string? taxNumber, bool isActive, DateTime sourceModifiedAtUtc, DateTime nowUtc)
    {
        var normalized = CodeFormat.Normalize(code);
        if (ExternalId is null && normalized != Code)
        {
            return OrganizationErrors.CompanyCodeMismatch(normalized, Code);
        }

        if (ExternalId is not null && (ExternalId != externalId || SourceSystem != sourceSystem))
        {
            return OrganizationErrors.CompanyLinkedElsewhere;
        }

        if (!ExternalOwnership.IsNewer(SourceModifiedAtUtc, sourceModifiedAtUtc))
        {
            return false;
        }

        ExternalId = externalId;
        SourceSystem = sourceSystem;
        Name = name.Trim();
        TaxNumber = string.IsNullOrWhiteSpace(taxNumber) ? null : taxNumber.Trim();
        IsActive = isActive;
        SourceModifiedAtUtc = sourceModifiedAtUtc;
        SyncedAtUtc = nowUtc;
        return true;
    }
}
