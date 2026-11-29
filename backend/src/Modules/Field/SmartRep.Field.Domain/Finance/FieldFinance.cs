using SmartRep.Field.Domain.Trips;
using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Field.Domain.Finance;

/// <summary>مرفق موثّق (صورة إيصال، محضر تسليم) بعد فحص محتواه وحفظه.</summary>
public sealed record Attachment(string StorageKey, string FileName, string ContentType);

// ============================================================================
// المصروفات الميدانية (FR-14، UC-20)
// ============================================================================

public enum ExpenseCategory
{
    Fuel = 0,
    Meals = 1,
    Maintenance = 2,
    Parking = 3,
    Loading = 4,
    Communication = 5,
    Other = 6,
}

public enum ExpenseStatus
{
    Approved = 0,
    PendingApproval = 1,
    Rejected = 2,
}

/// <summary>
/// مصروف رحلة بمستند: يُسجَّل داخل رحلة مفتوحة (BR-10)، ويُقبل تلقائياً حتى حد السياسة،
/// وما فوقه يحتاج اعتماداً ومرفقاً يثبته. المعتمد منه يُخصم من النقدية المتوقعة في الإغلاق اليومي.
/// </summary>
public sealed class Expense : AuditableAggregateRoot
{
    private Expense(Guid id)
        : base(id)
    {
    }

    private Expense()
    {
    }

    public Guid CompanyId { get; private set; }

    public Guid BranchId { get; private set; }

    public Guid? TeamId { get; private set; }

    public Guid RepId { get; private set; }

    public string RepName { get; private set; } = null!;

    public Guid TripId { get; private set; }

    public DateOnly Date { get; private set; }

    public ExpenseCategory Category { get; private set; }

    public decimal Amount { get; private set; }

    public string Description { get; private set; } = null!;

    /// <summary>صورة إيصال المصروف</summary>
    public Attachment? Attachment { get; private set; }

    public ExpenseStatus Status { get; private set; }

    /// <summary>وقت الصرف (UTC).</summary>
    public DateTime SpentAtUtc { get; private set; }

    public string? DecidedByName { get; private set; }

    public string? DecisionNote { get; private set; }

    public static Result<Expense> Record(
        RepRef rep, Trip trip, ExpenseCategory category, decimal amount, string description, Attachment? attachment, decimal autoApproveMax, DateOnly today, DateTime nowUtc)
    {
        if (trip.Status != TripStatus.Open)
        {
            return FieldErrors.NoOpenTrip;
        }

        if (amount <= 0)
        {
            return FieldErrors.InvalidAmount;
        }

        var needsApproval = amount > autoApproveMax;
        if (needsApproval && attachment is null)
        {
            return FieldErrors.ExpenseAttachmentRequired(autoApproveMax);
        }

        return new Expense(SequentialGuid.New())
        {
            CompanyId = rep.CompanyId,
            BranchId = rep.BranchId,
            TeamId = rep.TeamId,
            RepId = rep.Id,
            RepName = rep.Name,
            TripId = trip.Id,
            Date = today,
            Category = category,
            Amount = Money.Round(amount, 0),
            Description = description.Trim(),
            Attachment = attachment,
            Status = needsApproval ? ExpenseStatus.PendingApproval : ExpenseStatus.Approved,
            SpentAtUtc = nowUtc,
        };
    }

    public Result Decide(bool approve, string decidedBy, string? note)
    {
        if (Status != ExpenseStatus.PendingApproval)
        {
            return Result.Failure(FieldErrors.InvalidStatus);
        }

        Status = approve ? ExpenseStatus.Approved : ExpenseStatus.Rejected;
        DecidedByName = decidedBy;
        DecisionNote = note;
        return Result.Success();
    }
}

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

// ============================================================================
// العهد والأصول (FR-16، UC-22): طلب ← اعتماد ← تسليم بمحضر ← تسوية بمرفق
// ============================================================================

public enum CustodyKind
{
    /// <summary>سلفة نقدية لمصروفات ميدانية، تُسوّى بإرجاع المتبقي.</summary>
    Cash = 0,

    /// <summary>أصل (جهاز، طابعة، ميزان، ثلاجة عرض...) يُسلَّم ويُسترد.</summary>
    Asset = 1,
}

public enum CustodyStatus
{
    PendingApproval = 0,
    Approved = 1,
    Delivered = 2,
    Settled = 3,
    Rejected = 4,
}

/// <summary>عهدة لدى مندوب: سلفة نقدية أو أصل (جهاز، طابعة...) بدورة طلب ثم اعتماد ثم تسليم ثم تسوية.</summary>
public sealed class Custody : AuditableAggregateRoot
{
    private Custody(Guid id)
        : base(id)
    {
    }

    private Custody()
    {
    }

    public string Number { get; private set; } = null!;

    public Guid CompanyId { get; private set; }

    public Guid BranchId { get; private set; }

    public Guid? TeamId { get; private set; }

    /// <summary>صاحب العهدة (المسؤول عنها بعد تسليمها).</summary>
    public Guid HolderId { get; private set; }

    /// <summary>اسم المندوب حامل العهدة.</summary>
    public string HolderName { get; private set; } = null!;

    public CustodyKind Kind { get; private set; }

    public string Title { get; private set; } = null!;

    public string? Description { get; private set; }

    public decimal Amount { get; private set; }

    /// <summary>المستخدم الذي طلب العهدة.</summary>
    public Guid RequestedById { get; private set; }

    public string RequestedByName { get; private set; } = null!;

    public DateTime RequestedAtUtc { get; private set; }

    public CustodyStatus Status { get; private set; }

    /// <summary>اسم من اعتمد العهدة.</summary>
    public string? ApprovedByName { get; private set; }

    /// <summary>وقت الاعتماد (UTC).</summary>
    public DateTime? ApprovedAtUtc { get; private set; }

    /// <summary>اسم من سلّم العهدة.</summary>
    public string? DeliveredByName { get; private set; }

    /// <summary>وقت التسليم (UTC).</summary>
    public DateTime? DeliveredAtUtc { get; private set; }

    /// <summary>إيصال التسليم الموقّع</summary>
    public Attachment? DeliveryAttachment { get; private set; }

    /// <summary>اسم من سوّى العهدة.</summary>
    public string? SettledByName { get; private set; }

    /// <summary>وقت التسوية (UTC).</summary>
    public DateTime? SettledAtUtc { get; private set; }

    /// <summary>للسلفة: المبلغ المعاد نقداً (والفرق = ما صُرف بمستندات). للأصل: القيمة المستردة.</summary>
    public decimal? SettledAmount { get; private set; }

    /// <summary>ملاحظة التسوية.</summary>
    public string? SettlementNote { get; private set; }

    /// <summary>مستند التسوية</summary>
    public Attachment? SettlementAttachment { get; private set; }

    /// <summary>سبب رفض الطلب.</summary>
    public string? RejectReason { get; private set; }

    public static Custody Request(
        string number, Guid companyId, Guid branchId, Guid? teamId, (Guid Id, string Name) holder, CustodyKind kind, string title, string? description,
        decimal amount, (Guid Id, string Name) requestedBy, DateTime nowUtc) => new(SequentialGuid.New())
        {
            Number = number,
            CompanyId = companyId,
            BranchId = branchId,
            TeamId = teamId,
            HolderId = holder.Id,
            HolderName = holder.Name,
            Kind = kind,
            Title = title.Trim(),
            Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim(),
            Amount = Money.Round(amount, 0),
            RequestedById = requestedBy.Id,
            RequestedByName = requestedBy.Name,
            RequestedAtUtc = nowUtc,
            Status = CustodyStatus.PendingApproval,
        };

    public Result Decide(bool approve, string decidedBy, string? note, DateTime nowUtc)
    {
        if (Status != CustodyStatus.PendingApproval)
        {
            return Result.Failure(FieldErrors.InvalidStatus);
        }

        if (approve)
        {
            Status = CustodyStatus.Approved;
            ApprovedByName = decidedBy;
            ApprovedAtUtc = nowUtc;
        }
        else
        {
            Status = CustodyStatus.Rejected;
            RejectReason = note;
        }

        return Result.Success();
    }

    /// <summary>التسليم الفعلي بمحضر: من لحظتها صاحب العهدة مسؤول عنها.</summary>
    public Result Deliver(string deliveredBy, Attachment? attachment, DateTime nowUtc)
    {
        if (Status != CustodyStatus.Approved)
        {
            return Result.Failure(FieldErrors.InvalidStatus);
        }

        Status = CustodyStatus.Delivered;
        DeliveredByName = deliveredBy;
        DeliveredAtUtc = nowUtc;
        DeliveryAttachment = attachment;
        return Result.Success();
    }

    /// <summary>التسوية: إرجاع الأصل أو تصفية السلفة بمستند، ولا تسوية لعهدة لم تُسلَّم.</summary>
    public Result Settle(string settledBy, decimal settledAmount, string? note, Attachment? attachment, DateTime nowUtc)
    {
        if (Status != CustodyStatus.Delivered)
        {
            return Result.Failure(FieldErrors.InvalidStatus);
        }

        if (settledAmount < 0 || settledAmount > Amount)
        {
            return Result.Failure(FieldErrors.InvalidAmount);
        }

        Status = CustodyStatus.Settled;
        SettledByName = settledBy;
        SettledAtUtc = nowUtc;
        SettledAmount = settledAmount;
        SettlementNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        SettlementAttachment = attachment;
        return Result.Success();
    }
}
