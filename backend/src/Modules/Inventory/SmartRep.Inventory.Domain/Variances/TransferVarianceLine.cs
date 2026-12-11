using SmartRep.Inventory.Domain.Stock;
using SmartRep.SharedKernel.Domain;

namespace SmartRep.Inventory.Domain.Variances;

/// <summary>
/// صنف في حالة الفرق: المصروف في هذا التحويل والمبلَّغ كاملاً، والنقص والزيادة منفصلين، وتكلفة لحظة الصرف، وسبب المستلم،
/// ومكان البضاعة وحالتها والطرف المنسوب إليه منفصلة (D5.7، القرار 1)، ونسبة الكمية بعد التسوية.
/// </summary>
public sealed class TransferVarianceLine : Entity
{
    internal TransferVarianceLine(Guid id, Guid varianceId, ProductRef product, decimal dispatched, decimal reported, VarianceReason reason)
        : base(id)
    {
        TransferVarianceId = varianceId;
        ProductId = product.Id;
        ProductCode = product.Code;
        ProductName = product.Name;
        UnitCost = product.UnitCost;
        Dispatched = dispatched;
        Reported = reported;
        Shortage = Math.Max(0, dispatched - reported);
        Overage = Math.Max(0, reported - dispatched);
        Reason = reason;
        (Place, Condition, ClaimedAgainst) = reason switch
        {
            VarianceReason.Damaged => (GoodsPlace.Destination, GoodsCondition.Damaged, ClaimedParty.Undetermined),
            VarianceReason.Lost => (GoodsPlace.Unknown, GoodsCondition.Missing, ClaimedParty.Undetermined),
            VarianceReason.OverDispatched => (GoodsPlace.Destination, GoodsCondition.Sound, ClaimedParty.Sender),
            _ => (GoodsPlace.Source, GoodsCondition.Unverified, ClaimedParty.Sender),
        };
    }

    private TransferVarianceLine()
    {
    }

    public Guid TransferVarianceId { get; private set; }

    public Guid ProductId { get; private set; }

    public string ProductCode { get; private set; } = null!;

    public string ProductName { get; private set; } = null!;

    /// <summary>تكلفة الوحدة لحظة الصرف (لقطة من سطر التحويل)، وبها تُقيَّم الحركة.</summary>
    public decimal UnitCost { get; private set; }

    /// <summary>المصروف في هذا التحويل وحده.</summary>
    public decimal Dispatched { get; private set; }

    /// <summary>العدد المبلَّغ كاملاً وإن زاد على المصروف (D5.9).</summary>
    public decimal Reported { get; private set; }

    /// <summary>النقص في الصنف (المرسل − المبلَّغ إن نقص)، دون مقاصة بالزيادة.</summary>
    public decimal Shortage { get; private set; }

    /// <summary>الزيادة في الصنف (المبلَّغ − المرسل إن زاد)، دون مقاصة بالنقص.</summary>
    public decimal Overage { get; private set; }

    public VarianceReason Reason { get; private set; }

    /// <summary>مكان البضاعة: غير معروف، في المصدر، في الوجهة.</summary>
    public GoodsPlace Place { get; private set; }

    /// <summary>حالة البضاعة: لم يُتحقق منها، تالفة معزولة، مفقودة، سليمة معلّقة.</summary>
    public GoodsCondition Condition { get; private set; }

    /// <summary>الطرف المدَّعى عليه بسبب المستلم: المرسل، أو غير محدد (الطريق). ادعاء لا حكم.</summary>
    public ClaimedParty ClaimedAgainst { get; private set; }

    /// <summary>نسبة الخسارة بعد التنفيذ: موقع «فروق التحويل»، أو من المصدر إلى الوجهة، أو إثبات في الوجهة.</summary>
    public LossAttribution Attribution { get; private set; }

    /// <summary>قيمة الفرق بتكلفة الصرف، النقص والزيادة دون مقاصة.</summary>
    public decimal Value => (Shortage + Overage) * UnitCost;

    /// <summary>زيادة لم يؤكد المرسل صرفها (اعترض أو لم يرد): تُثبت في الوجهة كمية مجهولة المصدر (القرار 5).</summary>
    public bool UnknownSource { get; private set; }

    public ProductRef Product => new(ProductId, ProductCode, ProductName, UnitCost);

    internal void MarkUnknownSource(bool unknown) => UnknownSource = Overage > 0 && unknown;

    internal void Attribute() => Attribution = Shortage > 0 ? LossAttribution.TransferVariance
        : UnknownSource ? LossAttribution.Destination
        : LossAttribution.SourceToDestination;
}
