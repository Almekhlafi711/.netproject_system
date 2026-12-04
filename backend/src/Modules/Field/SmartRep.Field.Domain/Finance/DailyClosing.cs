using SmartRep.Field.Domain.Trips;
using SmartRep.SharedKernel.Contracts;
using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Field.Domain.Finance;

// ============================================================================
// الإغلاق اليومي والمطابقة (FR-14، UC-19)
// ============================================================================

public enum ClosingStatus
{
    /// <summary>الفرق ضمن التسامح أو اعتمده المشرف: أُقفلت الرحلة.</summary>
    Closed = 0,

    /// <summary>الفرق فوق التسامح: بانتظار المشرف، والرحلة متوقفة.</summary>
    PendingApproval = 1,

    /// <summary>أعاده المشرف للتصحيح (إعادة العد)؛ يقدّم المندوب إغلاقاً جديداً.</summary>
    Returned = 2,
}

/// <summary>ملخص اليوم الذي يحتسبه النظام (المتوقع) لحظة الإغلاق.</summary>
public sealed record DaySummary(
    int Visits, int PlannedStops, double DistanceKm, int Invoices, decimal SalesTotal, decimal CashSales, decimal CreditSales,
    decimal CashCollected, decimal OtherCollected, decimal ReturnsTotal, decimal Margin, decimal ExpensesTotal)
{
    /// <summary>النقد المتوقع في يد المندوب: المحصَّل نقداً ناقص المصروفات المعتمدة (لا يقل عن صفر).</summary>
    public decimal ExpectedCash => Math.Max(0, CashCollected - ExpensesTotal);

    /// <summary>ما دفعه المندوب من ماله زيادةً عن تحصيله النقدي: مستحق له يُصرف من الخزينة.</summary>
    public decimal Reimbursement => Math.Max(0, ExpensesTotal - CashCollected);
}

/// <summary>
/// الإغلاق اليومي: المتوقع يحتسبه النظام، والفعلي يعدّه المندوب (بالفئات النقدية)، والفرق يُوثَّق.
/// ضمن التسامح تُقفل الرحلة فوراً؛ وفوقه تتوقف بانتظار اعتماد المشرف، ورفضه يعيدها للمندوب للتصحيح.
/// </summary>
public sealed class DailyClosing : AuditableAggregateRoot
{
    private DailyClosing(Guid id)
        : base(id)
    {
    }

    private DailyClosing()
    {
    }

    public Guid CompanyId { get; private set; }

    public Guid BranchId { get; private set; }

    public Guid? TeamId { get; private set; }

    public Guid RepId { get; private set; }

    public string RepName { get; private set; } = null!;

    public Guid TripId { get; private set; }

    public DateOnly Date { get; private set; }

    /// <summary>عدد الزيارات المنفذة في اليوم.</summary>
    public int Visits { get; private set; }

    /// <summary>عدد محطات خطة السير لليوم.</summary>
    public int PlannedStops { get; private set; }

    /// <summary>المسافة المقطوعة بالكيلومتر من نقاط الموقع.</summary>
    public double DistanceKm { get; private set; }

    /// <summary>عدد الفواتير المرحّلة في اليوم.</summary>
    public int Invoices { get; private set; }

    /// <summary>إجمالي مبيعات اليوم.</summary>
    public decimal SalesTotal { get; private set; }

    /// <summary>المبيعات النقدية.</summary>
    public decimal CashSales { get; private set; }

    /// <summary>المبيعات الآجلة.</summary>
    public decimal CreditSales { get; private set; }

    /// <summary>إجمالي النقد المحصَّل (مبيعات نقدية وسندات قبض نقدية).</summary>
    public decimal CashCollected { get; private set; }

    /// <summary>التحصيل بغير النقد (حوالة، شيك).</summary>
    public decimal OtherCollected { get; private set; }

    /// <summary>قيمة المرتجعات في اليوم.</summary>
    public decimal ReturnsTotal { get; private set; }

    /// <summary>مجمل ربح مبيعات اليوم (المبيعات − تكلفة البضاعة).</summary>
    public decimal Margin { get; private set; }

    /// <summary>مصروفات اليوم المعتمدة.</summary>
    public decimal ExpensesTotal { get; private set; }

    /// <summary>النقد المتوقع تسليمه = التحصيل النقدي − المصروفات (لا يقل عن صفر).</summary>
    public decimal ExpectedCash { get; private set; }

    /// <summary>مستحق للمندوب: مصروفات دفعها أكثر من تحصيله النقدي.</summary>
    public decimal Reimbursement { get; private set; }

    /// <summary>النقد الذي سلّمه المندوب فعلاً.</summary>
    public decimal ActualCash { get; private set; }

    /// <summary>الفعلي − المتوقع: سالب = عجز، موجب = زيادة.</summary>
    public decimal CashVariance { get; private set; }

    /// <summary>الفرق المسموح بين المتوقع والفعلي؛ ما تجاوزه يُرسل للاعتماد.</summary>
    public decimal Tolerance { get; private set; }

    /// <summary>عدّ الفئات النقدية كما أدخله المندوب (JSON: الفئة ← العدد).</summary>
    public string? DenominationsJson { get; private set; }

    public string? Notes { get; private set; }

    public ClosingStatus Status { get; private set; }

    public DateTime SubmittedAtUtc { get; private set; }

    public string? DecidedByName { get; private set; }

    public string? DecisionNote { get; private set; }

    public bool WithinTolerance => Math.Abs(CashVariance) <= Tolerance;

    public static DailyClosing Submit(
        RepRef rep, Trip trip, DaySummary day, decimal actualCash, decimal tolerance, string? denominationsJson, string? notes, DateTime nowUtc)
    {
        var closing = new DailyClosing(SequentialGuid.New())
        {
            CompanyId = rep.CompanyId,
            BranchId = rep.BranchId,
            TeamId = rep.TeamId,
            RepId = rep.Id,
            RepName = rep.Name,
            TripId = trip.Id,
            Date = trip.Date,
            Visits = day.Visits,
            PlannedStops = day.PlannedStops,
            DistanceKm = Math.Round(day.DistanceKm, 2),
            Invoices = day.Invoices,
            SalesTotal = day.SalesTotal,
            CashSales = day.CashSales,
            CreditSales = day.CreditSales,
            CashCollected = day.CashCollected,
            OtherCollected = day.OtherCollected,
            ReturnsTotal = day.ReturnsTotal,
            Margin = day.Margin,
            ExpensesTotal = day.ExpensesTotal,
            ExpectedCash = day.ExpectedCash,
            Reimbursement = day.Reimbursement,
            ActualCash = Money.Round(actualCash, 0),
            Tolerance = tolerance,
            DenominationsJson = denominationsJson,
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
            SubmittedAtUtc = nowUtc,
        };
        closing.CashVariance = closing.ActualCash - closing.ExpectedCash;
        closing.Status = closing.WithinTolerance ? ClosingStatus.Closed : ClosingStatus.PendingApproval;
        return closing;
    }

    /// <summary>
    /// يطلب الإغلاق الذي تجاوز فرقه التسامح اعتماده: الطلب يُحفظ معه ومع تعليق الرحلة في معاملة واحدة، ويفتحه المحرك بعد الحفظ (F2.2b).
    /// </summary>
    public void RequestApproval(ApprovalRequestedEvent request)
    {
        if (Status != ClosingStatus.PendingApproval || !request.IsFor(ApprovalTypes.DailyClosing, Id))
        {
            throw new InvalidOperationException("لا يطلب الاعتماد إلا إغلاق بانتظاره، بطلب له.");
        }

        Raise(request);
    }

    public Result Decide(bool approve, string decidedBy, string? note)
    {
        if (Status != ClosingStatus.PendingApproval)
        {
            return Result.Failure(FieldErrors.InvalidStatus);
        }

        Status = approve ? ClosingStatus.Closed : ClosingStatus.Returned;
        DecidedByName = decidedBy;
        DecisionNote = note;
        return Result.Success();
    }
}
