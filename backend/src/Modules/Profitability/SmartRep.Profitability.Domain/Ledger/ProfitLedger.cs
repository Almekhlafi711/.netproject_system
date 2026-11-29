using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;

namespace SmartRep.Profitability.Domain.Ledger;

/// <summary>
/// مكوّنات سلسلة صافي الربح (القسم 3.3.5):
/// إجمالي المبيعات − الخصومات − المرتجعات = صافي المبيعات ← − تكلفة البضاعة = مجمل الربح
/// ← − المتغيرة وتكلفة الائتمان = ربح المساهمة ← − حصص الثابتة والهيكلية = صافي الربح الحقيقي.
/// </summary>
public enum ProfitComponent
{
    GrossSales = 0,
    Discount = 1,
    ReturnedSales = 2,
    Cogs = 3,
    ReturnedCogs = 4,
    Fuel = 5,
    Depreciation = 6,
    TimeCost = 7,
    CreditCost = 8,
    FixedCost = 9,
    StructuralShare = 10,
    Commission = 11,

    /// <summary>تقدير الحصة الميدانية لحظة البيع؛ يُعكس عند إقفال الرحلة ويحل محله الفعلي.</summary>
    FieldEstimate = 12,

    // ---------- مكونات الموزع والوكيل (الجدول 3-5) ----------

    /// <summary>الخصم التجاري المتفق عليه من قيمة كل طلبية (يُخفّض صافي المبيعات).</summary>
    TradeDiscount = 13,

    /// <summary>الحوافز الكمية حسب الشريحة التي يبلغها حجم مسحوبات الشهر.</summary>
    Incentive = 14,

    /// <summary>النقل والشحن والتفريغ: تكلفة كل شحنة على الطلبيات التي نقلتها.</summary>
    Transport = 15,

    /// <summary>الحملات الترويجية في منطقة الشريك، موزعة على أيام الحملة.</summary>
    Promotion = 16,

    // ---------- الهيكل الإداري (StructuralShare = حصة المشرف المباشر) ----------

    /// <summary>حصة مدير المبيعات من تكلفة المندوب اليومية.</summary>
    ManagementShare = 17,

    /// <summary>تكاليف الدعم التشغيلي للمنطقة (مكتب ومستودع وخدمات) لكل مندوب.</summary>
    RegionSupport = 18,
}

/// <summary>قناة البيع: مناديب الشركة مباشرة، أو موزع، أو وكيل — لكل منها مركز ربحية.</summary>
public static class Channels
{
    public const string Direct = "Direct";
    public const string Distributor = "Distributor";
    public const string Agent = "Agent";
}

/// <summary>مصدر القيد: فاتورة، مرتجع، زيارة بلا بيع، أو رحلة بلا زيارات.</summary>
public enum ProfitSource
{
    Invoice = 0,
    Return = 1,
    Visit = 2,
    Trip = 3,
    PartnerOrder = 4,
    PartnerReturn = 5,
    Shipment = 6,
    Promotion = 7,

    /// <summary>فرق تكلفة الائتمان الفعلية عند التحصيل (مدة الدين الحقيقية مقابل الأجل).</summary>
    Collection = 8,

    /// <summary>إشعار دائن على فاتورة مرحّلة: تخفيض صافي مبيعاتها وعكس عمولته (UC-13).</summary>
    CreditNote = 9,
}

/// <summary>
/// قيد ربحية (FR-24): مكوّن واحد من عملية واحدة، بقيمة موقّعة (الإيراد موجب والتكلفة سالبة)،
/// مرتبط بالعملية التي سببته وبنسخ المعاملات التي احتُسب بها وأساس احتسابه (BR-16).
/// سجل إضافة فقط: التصحيح قيد جديد معاكس، فيبقى أثر كل قرار قابلاً للتتبع.
/// </summary>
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

/// <summary>هوية العملية التي تُنشأ لها القيود (أبعاد التجميع: المندوب والفريق والفرع والعميل والمنطقة).</summary>
public sealed record OperationRef(
    Guid CompanyId, Guid BranchId, Guid? TeamId, Guid? RepId, string? RepName, Guid? CustomerId, string? CustomerName, Guid? TerritoryId,
    DateOnly Date, ProfitSource Source, Guid SourceId, string SourceNumber, Guid? VisitId, Guid? TripId = null,
    string Channel = Channels.Direct, Guid? PartnerId = null, string? PartnerName = null)
{
    /// <summary>هوية عملية مأخوذة من قيد محفوظ (لتحميل تكلفة فعلية لاحقة على العملية نفسها).</summary>
    public static OperationRef Of(ProfitEntry e) => new(
        e.CompanyId, e.BranchId, e.TeamId, e.RepId, e.RepName, e.CustomerId, e.CustomerName, e.TerritoryId,
        e.Date, e.Source, e.SourceId, e.SourceNumber, e.VisitId, e.TripId, e.Channel, e.PartnerId, e.PartnerName);

    /// <summary>عملية لشريك (موزع/وكيل): مركز الربحية هو الشريك لا مندوب.</summary>
    public static OperationRef ForPartner(
        Guid companyId, Guid branchId, Guid partnerId, string partnerName, string kind, Guid? territoryId, DateOnly date, ProfitSource source, Guid sourceId, string number) =>
        new(companyId, branchId, null, null, null, null, null, territoryId, date, source, sourceId, number, null, null,
            kind == Channels.Agent ? Channels.Agent : Channels.Distributor, partnerId, partnerName);
}

/// <summary>قيد قبل الحفظ كما يحتسبه المحرك.</summary>
public sealed record EntryDraft(
    ProfitComponent Component, decimal Amount, Guid? ProductId = null, string? ProductName = null, string? Category = null, decimal Quantity = 0,
    string? Basis = null, string? ParameterRefs = null, bool IsEstimate = false);

/// <summary>
/// إنذار فوري (FR-30، BR-18): فاتورة رُحّلت وصافي ربحها سالب. يُشعَر به مدير المبيعات والمدير المالي لحظتها،
/// ويبقى في سجل الإنذارات بأسبابه حتى يُطّلع عليه.
/// </summary>
public sealed class ProfitAlert : Entity
{
    private ProfitAlert(Guid id)
        : base(id)
    {
    }

    private ProfitAlert()
    {
    }

    public Guid CompanyId { get; private set; }

    public Guid BranchId { get; private set; }

    public Guid? TeamId { get; private set; }

    public Guid? RepId { get; private set; }

    public string RepName { get; private set; } = null!;

    public string CustomerName { get; private set; } = null!;

    public Guid InvoiceId { get; private set; }

    public string InvoiceNumber { get; private set; } = null!;

    public DateOnly Date { get; private set; }

    /// <summary>صافي مبيعات العملية الخاسرة.</summary>
    public decimal NetSales { get; private set; }

    /// <summary>صافي الربح (سالب) للعملية.</summary>
    public decimal NetProfit { get; private set; }

    /// <summary>أسباب الخسارة مفصولة بفواصل منقوطة.</summary>
    public string Reasons { get; private set; } = null!;

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime? AcknowledgedAtUtc { get; private set; }

    /// <summary>اسم من اطّلع على الإنذار.</summary>
    public string? AcknowledgedByName { get; private set; }

    public static ProfitAlert ForInvoice(OperationRef op, decimal netSales, decimal netProfit, string reasons, DateTime nowUtc) => new(SequentialGuid.New())
    {
        CompanyId = op.CompanyId,
        BranchId = op.BranchId,
        TeamId = op.TeamId,
        RepId = op.RepId,
        RepName = op.RepName ?? (op.Channel == Channels.Agent ? "قناة الوكلاء" : "قناة الموزعين"),
        CustomerName = op.CustomerName ?? op.PartnerName ?? "—",
        InvoiceId = op.SourceId,
        InvoiceNumber = op.SourceNumber,
        Date = op.Date,
        NetSales = netSales,
        NetProfit = netProfit,
        Reasons = reasons,
        CreatedAtUtc = nowUtc,
    };

    public void Acknowledge(string by, DateTime nowUtc)
    {
        AcknowledgedAtUtc ??= nowUtc;
        AcknowledgedByName ??= by;
    }
}

/// <summary>
/// علامة «عولجت العملية» (فاتورة أو مرتجع أو رحلة): تجعل معالجة الحدث متساوية الأثر،
/// فإعادة تشغيل الـ Outbox أو الاحتساب الأولي للتاريخ لا تكرر القيود.
/// </summary>
public sealed class ProfitPosting : Entity
{
    private ProfitPosting(Guid id)
        : base(id)
    {
    }

    private ProfitPosting()
    {
    }

    public string Kind { get; private set; } = null!;

    public Guid SourceId { get; private set; }

    public DateTime PostedAtUtc { get; private set; }

    public static ProfitPosting Of(string kind, Guid sourceId, DateTime nowUtc) =>
        new(SequentialGuid.New()) { Kind = kind, SourceId = sourceId, PostedAtUtc = nowUtc };
}

public static class PostingKinds
{
    public const string Invoice = "invoice";
    public const string Return = "return";
    public const string Trip = "trip";

    /// <summary>إقفال يوم مبيعات بلا رحلة مسجلة (مبيعات مستوردة من النظام السابق).</summary>
    public const string Day = "day";

    public const string CreditNote = "crnote";

    /// <summary>معرّف ثابت ليوم مندوب (يمنع إقفال اليوم مرتين).</summary>
    public static Guid DayKey(Guid repId, DateOnly date)
    {
        var bytes = repId.ToByteArray();
        var day = BitConverter.GetBytes(date.DayNumber);
        for (var i = 0; i < day.Length; i++)
        {
            bytes[i] ^= day[i];
        }

        bytes[15] ^= 0x5A; // يميّزه عن معرّف المندوب نفسه
        return new Guid(bytes);
    }
}

/// <summary>
/// حالة تحميل تكلفة التأخر لمستند آجل: حتى أي يوم حُمّلت، وكم مجموعها. التحميل الليلي يبدأ من هنا (فلا يتكرر يوم)،
/// والتحصيل يستثني الأيام المحمّلة سلفاً من تصحيحه.
/// </summary>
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
