using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Governance.Domain.Archive;

public enum ArchiveDocumentType
{
    Contract = 0,
    Invoice = 1,
    Receipt = 2,
    InventoryReport = 3,
    SettlementMinutes = 4,
    RoutePlan = 5,
    AssetCustody = 6,
    DeliveryNote = 7,
    Other = 99,
}

public enum ArchiveStatus
{
    /// <summary>مفتوح: يقبل المرفقات، ويمكن اعتماده وقفله.</summary>
    Open = 0,

    /// <summary>مقفل نهائياً (قراءة فقط): التغيير الوحيد عبر طلب تعديل معتمد أو تجاوز المدير العام.</summary>
    Locked = 1,
}

/// <summary>
/// سجل في الأرشيف المؤسسي: الذاكرة الرسمية للشركة (عقود، محاضر تسوية، سندات، تقارير جرد...).
///
/// قواعد الحوكمة (مستلهمة من النموذج الأولي ومتسقة مع NFR-08 و BR-02):
///  1) لا يوجد حذف إطلاقاً، لا فعلي ولا منطقي، ولا توجد نقطة API له.
///  2) كل تغيير يُنشئ «نسخة» جديدة غير قابلة للتعديل، والنسخ السابقة تبقى محفوظة للقراءة.
///  3) بعد القفل: لا تعديل مباشر، بل طلب تعديل يراجعه شخص آخر (BR-02)، أو تجاوز موثق للمدير العام.
///  4) كل نسخة تحمل السبب والمنفذ والوقت، فيمكن الإجابة دائماً عن: من غيّر ماذا ومتى ولماذا.
/// </summary>
public sealed class ArchiveRecord : AggregateRoot, IAuditable
{
    private readonly List<ArchiveVersion> _versions = [];
    private readonly List<ArchiveAttachment> _attachments = [];

    private ArchiveRecord(
        Guid id, Guid companyId, Guid? branchId, string title, ArchiveDocumentType documentType,
        string referenceNumber, string? description)
        : base(id)
    {
        CompanyId = companyId;
        BranchId = branchId;
        Title = title;
        DocumentType = documentType;
        ReferenceNumber = referenceNumber;
        Description = description;
        Status = ArchiveStatus.Open;
    }

    private ArchiveRecord()
    {
    }

    public Guid CompanyId { get; private set; }

    /// <summary>الفرع صاحب المستند (فارغ = على مستوى الشركة). يحدد من يراه حسب النطاق.</summary>
    public Guid? BranchId { get; private set; }

    public string Title { get; private set; } = null!;

    /// <summary>نوع المستند المؤرشف.</summary>
    public ArchiveDocumentType DocumentType { get; private set; }

    /// <summary>رقم المستند الأصلي (مثل رقم الفاتورة أو العقد).</summary>
    public string ReferenceNumber { get; private set; } = null!;

    public string? Description { get; private set; }

    public ArchiveStatus Status { get; private set; }

    /// <summary>رقم النسخة الحالية؛ كل تعديل معتمد ينشئ نسخة جديدة ولا يُحذف القديم.</summary>
    public int CurrentVersion { get; private set; }

    /// <summary>سبب آخر تعديل.</summary>
    public string? LastReason { get; private set; }

    public bool IsLocked => Status == ArchiveStatus.Locked;

    public IReadOnlyCollection<ArchiveVersion> Versions => _versions;

    public IReadOnlyCollection<ArchiveAttachment> Attachments => _attachments;

    public DateTime CreatedAtUtc { get; set; }

    public Guid? CreatedBy { get; set; }

    public DateTime? ModifiedAtUtc { get; set; }

    public Guid? ModifiedBy { get; set; }

    public static ArchiveRecord Create(
        Guid companyId, Guid? branchId, string title, ArchiveDocumentType type, string referenceNumber, string? description,
        Actor actor, DateTime nowUtc)
    {
        var record = new ArchiveRecord(SequentialGuid.New(), companyId, branchId, title.Trim(), type, referenceNumber.Trim(), description?.Trim());
        record.AddVersion("إنشاء السجل في الأرشيف", actor, nowUtc, isOverride: false);
        return record;
    }

    /// <summary>إرفاق ملفات مساندة. مسموح للسجل المفتوح فقط، وينشئ نسخة جديدة.</summary>
    public Result AddAttachments(IReadOnlyList<NewAttachment> files, Actor actor, DateTime nowUtc)
    {
        if (IsLocked)
        {
            return Result.Failure(GovernanceErrors.ArchiveLocked);
        }

        if (files.Count == 0)
        {
            return Result.Failure(GovernanceErrors.NoAttachments);
        }

        var version = AddVersion($"إرفاق {files.Count} ملف", actor, nowUtc, isOverride: false);
        _attachments.AddRange(files.Select(f => new ArchiveAttachment(Id, f, actor, nowUtc, version)));
        return Result.Success();
    }

    /// <summary>الاعتماد والقفل: يصبح السجل نهائياً للقراءة فقط.</summary>
    public Result Lock(Actor actor, DateTime nowUtc)
    {
        if (IsLocked)
        {
            return Result.Failure(GovernanceErrors.ArchiveAlreadyLocked);
        }

        Status = ArchiveStatus.Locked;
        AddVersion("اعتماد السجل وقفله نهائياً", actor, nowUtc, isOverride: false);
        return Result.Success();
    }

    /// <summary>تنفيذ طلب تعديل بعد اعتماده من مراجع مستقل: نسخة جديدة، والقفل يبقى.</summary>
    public void ApplyApprovedChange(string reason, string? newTitle, Actor reviewer, DateTime nowUtc)
    {
        if (!string.IsNullOrWhiteSpace(newTitle))
        {
            Title = newTitle.Trim();
        }

        AddVersion($"طلب تعديل معتمد: {reason}", reviewer, nowUtc, isOverride: false);
    }

    /// <summary>
    /// تجاوز القفل (المدير العام فقط، تفحص الصلاحية طبقة التطبيق): يتطلب سبباً وأثراً موثقين،
    /// وينشئ نسخة مميزة بعلامة Override، ولا يمس النسخ السابقة.
    /// </summary>
    public Result Override(string reason, string impact, string? newTitle, Actor actor, DateTime nowUtc)
    {
        if (reason.Trim().Length < 10)
        {
            return Result.Failure(GovernanceErrors.OverrideReasonTooShort);
        }

        if (string.IsNullOrWhiteSpace(impact))
        {
            return Result.Failure(GovernanceErrors.OverrideImpactRequired);
        }

        if (!string.IsNullOrWhiteSpace(newTitle))
        {
            Title = newTitle.Trim();
        }

        AddVersion($"تجاوز: {reason.Trim()} | الأثر: {impact.Trim()}", actor, nowUtc, isOverride: true);
        return Result.Success();
    }

    private int AddVersion(string reason, Actor actor, DateTime nowUtc, bool isOverride)
    {
        CurrentVersion++;
        LastReason = reason;
        _versions.Add(new ArchiveVersion(Id, CurrentVersion, Title, Status, reason, actor, nowUtc, isOverride));
        return CurrentVersion;
    }
}

/// <summary>من نفّذ العملية: المعرّف للربط، والاسم للعرض (يُحفظ كما كان وقت العملية).</summary>
public sealed record Actor(Guid UserId, string Name);

/// <summary>ملف تم حفظه في المخزن وينتظر ربطه بالسجل.</summary>
public sealed record NewAttachment(string FileName, string ContentType, long SizeBytes, string StorageKey, string Sha256);

/// <summary>
/// نسخة من السجل: لقطة غير قابلة للتعديل. الجدول في القاعدة من نوع Ledger للإضافة فقط،
/// فلا يمكن تعديل أي نسخة أو حذفها حتى من مدير القاعدة.
/// </summary>
public sealed class ArchiveVersion
{
    internal ArchiveVersion(Guid recordId, int version, string title, ArchiveStatus status, string reason, Actor actor, DateTime atUtc, bool isOverride)
    {
        Id = SequentialGuid.New();
        RecordId = recordId;
        Version = version;
        Title = title;
        Status = status;
        Reason = reason;
        ByUserId = actor.UserId;
        ByName = actor.Name;
        AtUtc = atUtc;
        IsOverride = isOverride;
    }

    private ArchiveVersion()
    {
    }

    public Guid Id { get; private set; }

    public Guid RecordId { get; private set; }

    /// <summary>رقم النسخة متسلسلاً من 1.</summary>
    public int Version { get; private set; }

    public string Title { get; private set; } = null!;

    public ArchiveStatus Status { get; private set; }

    public string Reason { get; private set; } = null!;

    /// <summary>المستخدم الذي أنشأ النسخة.</summary>
    public Guid ByUserId { get; private set; }

    /// <summary>اسم منشئ النسخة.</summary>
    public string ByName { get; private set; } = null!;

    public DateTime AtUtc { get; private set; }

    /// <summary>نسخة بتجاوز إداري دون مسار طلب التعديل.</summary>
    public bool IsOverride { get; private set; }
}

/// <summary>ملف مرفق. المحتوى في مخزن الملفات، وهنا بياناته وبصمته (SHA-256) لكشف أي تلاعب بالملف.</summary>
public sealed class ArchiveAttachment
{
    internal ArchiveAttachment(Guid recordId, NewAttachment file, Actor actor, DateTime atUtc, int addedInVersion)
    {
        Id = SequentialGuid.New();
        RecordId = recordId;
        FileName = file.FileName;
        ContentType = file.ContentType;
        SizeBytes = file.SizeBytes;
        StorageKey = file.StorageKey;
        Sha256 = file.Sha256;
        UploadedBy = actor.UserId;
        UploadedByName = actor.Name;
        UploadedAtUtc = atUtc;
        AddedInVersion = addedInVersion;
    }

    private ArchiveAttachment()
    {
    }

    public Guid Id { get; private set; }

    public Guid RecordId { get; private set; }

    /// <summary>اسم الملف الأصلي.</summary>
    public string FileName { get; private set; } = null!;

    /// <summary>نوع المحتوى (MIME).</summary>
    public string ContentType { get; private set; } = null!;

    /// <summary>حجم الملف بالبايت.</summary>
    public long SizeBytes { get; private set; }

    /// <summary>مفتاح الملف في التخزين (خارج القاعدة).</summary>
    public string StorageKey { get; private set; } = null!;

    /// <summary>بصمة SHA-256 للملف لكشف أي تلاعب بمحتواه.</summary>
    public string Sha256 { get; private set; } = null!;

    /// <summary>المستخدم الذي رفع الملف.</summary>
    public Guid UploadedBy { get; private set; }

    /// <summary>اسم من رفع الملف.</summary>
    public string UploadedByName { get; private set; } = null!;

    /// <summary>وقت الرفع (UTC).</summary>
    public DateTime UploadedAtUtc { get; private set; }

    /// <summary>رقم نسخة المستند التي أُضيف فيها المرفق.</summary>
    public int AddedInVersion { get; private set; }
}
