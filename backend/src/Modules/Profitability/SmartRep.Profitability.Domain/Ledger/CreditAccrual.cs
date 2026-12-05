using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;

namespace SmartRep.Profitability.Domain.Ledger;

/// <summary>
/// حالة تحميل تكلفة التأخر لمستند آجل: حتى أي يوم حُمّلت، وكم مجموعها. التحميل الليلي يبدأ من هنا (فلا يتكرر يوم)،
/// والتحصيل يستثني الأيام المحمّلة سلفاً من تصحيحه.
/// </summary>
[NotAudited("تكلفة ائتمان يحسبها المحرك من الذمم")]
public sealed class CreditAccrual : Entity
{
    private CreditAccrual(Guid id)
        : base(id)
    {
    }

    private CreditAccrual()
    {
    }

    public Guid CompanyId { get; private set; }

    /// <summary>الفاتورة أو الطلبية المتأخرة التي تُستحق عليها تكلفة التمويل.</summary>
    public Guid DocumentId { get; private set; }

    public DateOnly DueDate { get; private set; }

    /// <summary>آخر يوم احتُسبت تكلفته؛ الاستحقاق الليلي يكمل منه.</summary>
    public DateOnly AccruedThrough { get; private set; }

    /// <summary>إجمالي تكلفة الائتمان المستحقة حتى الآن.</summary>
    public decimal Accrued { get; private set; }

    /// <summary>أيام التأخر بعد الاستحقاق التي حُمّلت حتى الآن.</summary>
    public int AccruedLateDays => Math.Max(0, AccruedThrough.DayNumber - DueDate.DayNumber);

    public static CreditAccrual Start(Guid companyId, Guid documentId, DateOnly dueDate) =>
        new(SequentialGuid.New()) { CompanyId = companyId, DocumentId = documentId, DueDate = dueDate, AccruedThrough = dueDate };

    public void Advance(DateOnly through, decimal amount)
    {
        AccruedThrough = through;
        Accrued += amount;
    }
}
