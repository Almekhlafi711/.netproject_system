using SmartRep.SharedKernel.Domain;

namespace SmartRep.Governance.Domain.Records;

/// <summary>
/// عدّاد الترقيم الرسمي لكل (نوع مستند، فرع، سنة). يُقرأ ويُزاد بـ SQL مع قفل
/// داخل معاملة حفظ المستند (انظر DocumentNumbering في البنية المشتركة).
/// </summary>
[NotAudited("عدّاد الترقيم: كل رقم مسجل على مستنده المدقق")]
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
