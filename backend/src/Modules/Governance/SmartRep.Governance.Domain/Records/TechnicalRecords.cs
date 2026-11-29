namespace SmartRep.Governance.Domain.Records;

/// <summary>
/// عدّاد الترقيم الرسمي لكل (نوع مستند، فرع، سنة). يُقرأ ويُزاد بـ SQL مع قفل
/// داخل معاملة حفظ المستند (انظر DocumentNumbering في البنية المشتركة).
/// </summary>
public sealed class DocumentSequence
{
    /// <summary>نوع المستند (INV فاتورة، RCP سند...).</summary>
    public required string DocumentType { get; init; }

    /// <summary>رمز الفرع.</summary>
    public required string BranchCode { get; init; }

    /// <summary>السنة؛ الترقيم يبدأ من 1 كل سنة.</summary>
    public int Year { get; init; }

    /// <summary>آخر رقم صُرف؛ يُزاد ذرّياً داخل القاعدة فلا يتكرر رقم ولا يُفقد.</summary>
    public long LastNumber { get; set; }
}

/// <summary>
/// نتيجة طلب سابق محفوظة بمفتاح عدم التكرار (NFR-12). تُحذف تلقائياً بعد انتهاء صلاحيتها.
/// </summary>
public sealed class IdempotentRequest
{
    public Guid Id { get; init; }

    public Guid UserId { get; init; }

    public required string Key { get; init; }

    /// <summary>مسار الطلب الأصلي.</summary>
    public required string RequestPath { get; init; }

    /// <summary>رمز حالة HTTP للرد الأصلي.</summary>
    public int StatusCode { get; init; }

    /// <summary>جسم الرد الأصلي، يُعاد كما هو إن تكرر الطلب بالمفتاح نفسه (منع الازدواج عند ضعف الشبكة).</summary>
    public string? ResponseBody { get; init; }

    public DateTime CreatedAtUtc { get; init; }

    public DateTime ExpiresAtUtc { get; init; }
}
