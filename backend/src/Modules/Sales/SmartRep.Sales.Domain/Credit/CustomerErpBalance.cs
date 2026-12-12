using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;

namespace SmartRep.Sales.Domain.Credit;

/// <summary>
/// آخر رصيد ذمة سُحب للعميل من الـ ERP (F7.5، D7.3): من الاستعلام اللحظي عند البيع أو من مسار المزامنة. سطر لكل عميل.
/// يُستعمل حين يتعذّر الاستعلام اللحظي ما دام سحبه أحدث من 24 ساعة، فإن قدم مُنع الآجل. قيمة نسخة لا قرار تجاري، فلا تُدقق.
/// </summary>
[NotAudited("نسخة من رصيد الـ ERP تُحدَّث مع كل استعلام ومزامنة؛ القرار الائتماني نفسه محفوظ على الفاتورة")]
public sealed class CustomerErpBalance : Entity
{
    private CustomerErpBalance(Guid id)
        : base(id)
    {
    }

    private CustomerErpBalance()
    {
    }

    public Guid CompanyId { get; private set; }

    public Guid CustomerId { get; private set; }

    /// <summary>رصيد ذمة العميل في الـ ERP حتى <see cref="AsOfUtc"/>: ما عليه ناقص ما له.</summary>
    public decimal Balance { get; private set; }

    /// <summary>الرصيد يشمل كل مستند رحّله الـ ERP حتى هذا الوقت (بساعته).</summary>
    public DateTime AsOfUtc { get; private set; }

    /// <summary>متى سحبته المنصة: أساس عمر الرصيد المحفوظ.</summary>
    public DateTime PulledAtUtc { get; private set; }

    public static CustomerErpBalance Create(Guid companyId, Guid customerId, decimal balance, DateTime asOfUtc, DateTime pulledAtUtc) =>
        new(SequentialGuid.New())
        {
            CompanyId = companyId,
            CustomerId = customerId,
            Balance = balance,
            AsOfUtc = asOfUtc,
            PulledAtUtc = pulledAtUtc,
        };

    /// <summary>قراءة أحدث (بوقت الـ ERP) تستبدل المحفوظة؛ والأقدم لا تعيده إلى الوراء لكنها تؤكد أنه سُحب الآن.</summary>
    public void Record(decimal balance, DateTime asOfUtc, DateTime pulledAtUtc)
    {
        if (asOfUtc >= AsOfUtc)
        {
            Balance = balance;
            AsOfUtc = asOfUtc;
        }

        if (pulledAtUtc > PulledAtUtc)
        {
            PulledAtUtc = pulledAtUtc;
        }
    }
}
