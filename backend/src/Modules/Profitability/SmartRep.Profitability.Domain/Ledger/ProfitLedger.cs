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
