using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;

namespace SmartRep.Profitability.Domain.Ledger;

/// <summary>
/// قيد ربحية (FR-24): مكوّن واحد من عملية واحدة، بقيمة موقّعة (الإيراد موجب والتكلفة سالبة)،
/// مرتبط بالعملية التي سببته وبنسخ المعاملات التي احتُسب بها وأساس احتسابه (BR-16).
/// سجل إضافة فقط: التصحيح قيد جديد معاكس، فيبقى أثر كل قرار قابلاً للتتبع.
/// </summary>
[NotAudited("قيد ربحية يحسبه المحرك من مستند مدقق ويعيد حسابه")]
public sealed class ProfitEntry : Entity
{
    private ProfitEntry(Guid id)
        : base(id)
    {
    }

    private ProfitEntry()
    {
    }

    public Guid CompanyId { get; private set; }

    public Guid BranchId { get; private set; }

    public Guid? TeamId { get; private set; }

    /// <summary>المندوب صاحب العملية (فارغ لعمليات قناة الشركاء).</summary>
    public Guid? RepId { get; private set; }

    public string? RepName { get; private set; }

    public Guid? CustomerId { get; private set; }

    public string? CustomerName { get; private set; }

    public Guid? TerritoryId { get; private set; }

    /// <summary><see cref="Channels"/>: مباشر أو موزع أو وكيل.</summary>
    public string Channel { get; private set; } = Channels.Direct;

    /// <summary>الموزع أو الوكيل صاحب العملية (مركز ربحيته، FR-26).</summary>
    public Guid? PartnerId { get; private set; }

    public string? PartnerName { get; private set; }

    public Guid? ProductId { get; private set; }

    public string? ProductName { get; private set; }

    public string? Category { get; private set; }

    public DateOnly Date { get; private set; }

    /// <summary>نوع المستند مصدر القيد.</summary>
    public ProfitSource Source { get; private set; }

    public Guid SourceId { get; private set; }

    /// <summary>رقم المستند المصدر (نسخة للعرض).</summary>
    public string SourceNumber { get; private set; } = null!;

    public Guid? VisitId { get; private set; }

    public Guid? TripId { get; private set; }

    /// <summary>مكوّن الربح الذي يمثله القيد (مبيعات، بضاعة، وقود...).</summary>
    public ProfitComponent Component { get; private set; }

    public decimal Amount { get; private set; }

    public decimal Quantity { get; private set; }

    /// <summary>كيف احتُسب القيد بالأرقام (مثل: 12 كم × 12 لتر/100 كم × 1,200).</summary>
    public string? Basis { get; private set; }

    /// <summary>معرّفات نسخ المعاملات المستخدمة (BR-16).</summary>
    public string? ParameterRefs { get; private set; }

    /// <summary>
    /// قيمة تقديرية لا فعلية: تقدير الحصة الميدانية لحظة البيع (يُعكس عند إقفال الرحلة)، أو وقود ووقت يوم
    /// بلا بيانات تتبع. التقارير تُظهر نسبة التقديري صراحة، فلا يُقدَّم رقم مقدّر على أنه فعلي.
    /// </summary>
    public bool IsEstimate { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public static ProfitEntry Create(OperationRef op, EntryDraft d, DateTime nowUtc) => new(SequentialGuid.New())
    {
        CompanyId = op.CompanyId,
        BranchId = op.BranchId,
        TeamId = op.TeamId,
        RepId = op.RepId,
        RepName = op.RepName,
        CustomerId = op.CustomerId,
        CustomerName = op.CustomerName,
        TerritoryId = op.TerritoryId,
        Channel = op.Channel,
        PartnerId = op.PartnerId,
        PartnerName = op.PartnerName,
        ProductId = d.ProductId,
        ProductName = d.ProductName,
        Category = d.Category,
        Date = op.Date,
        Source = op.Source,
        SourceId = op.SourceId,
        SourceNumber = op.SourceNumber,
        VisitId = op.VisitId,
        TripId = op.TripId,
        Component = d.Component,
        Amount = Money.Round(d.Amount, Money.DisplayScale),
        Quantity = d.Quantity,
        Basis = d.Basis,
        ParameterRefs = d.ParameterRefs,
        IsEstimate = d.IsEstimate,
        CreatedAtUtc = nowUtc,
    };
}
