using SmartRep.SharedKernel.Domain;

namespace SmartRep.Integration.Domain;

public enum ExportStatus
{
    /// <summary>بُنيت ولم يؤكد ERP استلامها بعد (أو فشل الإرسال وتنتظر إعادة المحاولة).</summary>
    Pending = 0,

    /// <summary>رحّلها ERP وأعاد مرجع قيده.</summary>
    Posted = 1,

    /// <summary>رفضها ERP لسبب في محتواها (تحتاج تدخلاً، لا إعادة آلية).</summary>
    Rejected = 2,
}

/// <summary>
/// دفعة تصدير يوم عمل لفرع إلى ERP (FR-42، BR-21): معرّفها ثابت لكل (فرع، يوم)، فإعادة إرسالها بعد انقطاع
/// يعيد النتيجة نفسها ولا تُرحَّل مرتين. تُحفظ أسطرها كما أُرسلت، فيُعرف دائماً ما صُدّر وبأي قيمة.
/// </summary>
[NotAudited("سجل تقني لما صُدِّر إلى الـ ERP، يحفظ أسطره كما أُرسلت")]
public sealed class ErpExportBatch : Entity
{
    private ErpExportBatch(Guid id)
        : base(id)
    {
    }

    private ErpExportBatch()
    {
    }

    public Guid CompanyId { get; private set; }

    public Guid BranchId { get; private set; }

    /// <summary>رمز الفرع الذي تخصه الدفعة.</summary>
    public string BranchCode { get; private set; } = null!;

    /// <summary>يوم العمل الذي تُصدَّر قيوده.</summary>
    public DateOnly BusinessDate { get; private set; }

    public ExportStatus Status { get; private set; }

    /// <summary>عدد القيود في الدفعة.</summary>
    public int Lines { get; private set; }

    /// <summary>عدد الفواتير المصدّرة.</summary>
    public int Invoices { get; private set; }

    /// <summary>عدد سندات القبض المصدّرة.</summary>
    public int Receipts { get; private set; }

    /// <summary>عدد المرتجعات المصدّرة.</summary>
    public int Returns { get; private set; }

    /// <summary>إجمالي قيمة الفواتير المصدّرة.</summary>
    public decimal InvoicesTotal { get; private set; }

    /// <summary>إجمالي قيمة سندات القبض المصدّرة.</summary>
    public decimal ReceiptsTotal { get; private set; }

    /// <summary>إجمالي قيمة المرتجعات المصدّرة.</summary>
    public decimal ReturnsTotal { get; private set; }

    /// <summary>أسطر الدفعة كما أُرسلت (JSON).</summary>
    public string LinesJson { get; private set; } = "[]";

    /// <summary>مرجع الدفعة في نظام ERP بعد قبولها.</summary>
    public string? ErpReference { get; private set; }

    public string? Error { get; private set; }

    public int Attempts { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    /// <summary>وقت آخر محاولة إرسال (UTC).</summary>
    public DateTime? LastAttemptAtUtc { get; private set; }

    public DateTime? PostedAtUtc { get; private set; }

    public string RequestedByName { get; private set; } = null!;

    /// <summary>عميل الـ API الذي أكد استلامها بالسحب (فارغ إن رُحّلت بالدفع).</summary>
    public string? AcknowledgedBy { get; private set; }

    public static ErpExportBatch Create(
        Guid companyId, Guid branchId, string branchCode, DateOnly date, IReadOnlyList<(string Type, decimal Amount)> lines, string linesJson, string by, DateTime nowUtc) =>
        new(Guid.NewGuid())
        {
            CompanyId = companyId,
            BranchId = branchId,
            BranchCode = branchCode,
            BusinessDate = date,
            Status = ExportStatus.Pending,
            Lines = lines.Count,
            Invoices = lines.Count(l => l.Type == "Invoice"),
            Receipts = lines.Count(l => l.Type == "Receipt"),
            Returns = lines.Count(l => l.Type is "Return" or "CreditNote"),
            InvoicesTotal = lines.Where(l => l.Type == "Invoice").Sum(l => l.Amount),
            ReceiptsTotal = lines.Where(l => l.Type == "Receipt").Sum(l => l.Amount),
            ReturnsTotal = lines.Where(l => l.Type is "Return" or "CreditNote").Sum(l => l.Amount),
            LinesJson = linesJson,
            CreatedAtUtc = nowUtc,
            RequestedByName = by,
        };

    public void MarkPosted(string reference, DateTime nowUtc)
    {
        Attempts++;
        LastAttemptAtUtc = nowUtc;
        Status = ExportStatus.Posted;
        ErpReference = reference;
        PostedAtUtc ??= nowUtc;
        Error = null;
    }

    /// <summary>
    /// تأكيد الاستلام بالسحب: نظام خارجي قرأ الدفعة ورحّلها عنده بمرجع قيده. مرة واحدة فقط (BR-21):
    /// دفعة مرحّلة تبقى بمرجعها الأول ويعود <c>false</c> مهما تكرر التأكيد.
    /// </summary>
    public bool Acknowledge(string reference, string clientName, DateTime nowUtc)
    {
        if (Status == ExportStatus.Posted)
        {
            return false;
        }

        MarkPosted(reference, nowUtc);
        AcknowledgedBy = clientName;
        return true;
    }

    public void MarkRejected(string error, DateTime nowUtc)
    {
        Attempts++;
        LastAttemptAtUtc = nowUtc;
        Status = ExportStatus.Rejected;
        Error = error.Length > 500 ? error[..500] : error;
    }

    /// <summary>فشل الاتصال: تبقى معلّقة لإعادة المحاولة بالمعرّف نفسه.</summary>
    public void MarkFailedAttempt(string error, DateTime nowUtc)
    {
        Attempts++;
        LastAttemptAtUtc = nowUtc;
        Error = error.Length > 500 ? error[..500] : error;
    }
}
