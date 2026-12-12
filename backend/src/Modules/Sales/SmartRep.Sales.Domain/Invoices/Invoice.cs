using SmartRep.Sales.Domain.Credit;
using SmartRep.Sales.Domain.Pricing;
using SmartRep.SharedKernel.Contracts;
using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Sales.Domain.Invoices;

/// <summary>المستخدم كما يُثبَّت على المستند.</summary>
public sealed record Actor(Guid Id, string Name);

/// <summary>لقطة العميل التجارية لحظة المستند (لا تتغير الفاتورة إن تغيّر العميل لاحقاً).</summary>
public sealed record CustomerSnapshot(
    Guid Id, string Code, string Name, Guid CompanyId, Guid BranchId, Guid? PriceListId, decimal CreditLimit, int PaymentTermDays);

/// <summary>المندوب البائع وفريقه (لنطاق المشرف).</summary>
public sealed record SellerSnapshot(Guid RepId, string RepName, Guid? TeamId);

public enum PaymentType
{
    /// <summary>نقدي: تُسدَّد الفاتورة لحظة إصدارها بسند قبض تلقائي.</summary>
    Cash = 0,

    /// <summary>آجل: تُقيَّد ذمة على العميل حتى تاريخ الاستحقاق.</summary>
    Credit = 1,
}

public enum InvoiceStatus
{
    /// <summary>تجاوزت الحد الائتماني أو صلاحية الخصم: موقوفة بلا رقم ولا أثر حتى القرار (UC-10).</summary>
    PendingApproval = 0,

    /// <summary>مرحّلة برقم رسمي: لا تُعدَّل ولا تُلغى (BR-07).</summary>
    Posted = 1,

    /// <summary>رُفض طلب اعتمادها: أُلغيت دون أي أثر.</summary>
    Rejected = 2,

    /// <summary>ألغاها المندوب قبل اعتمادها.</summary>
    Cancelled = 3,
}

/// <summary>أسباب حاجة الفاتورة للاعتماد (BR-06).</summary>
[Flags]
public enum ApprovalReasons
{
    None = 0,
    CreditLimit = 1,
    Discount = 2,
}

/// <summary>
/// الفاتورة (FR-09): مرتبطة بالزيارة، مسعّرة بقائمة العميل، برقم رسمي يصدره الخادم عند الترحيل.
/// قبل الترحيل: إما مرحّلة مباشرة، أو «بانتظار الاعتماد» إن تجاوزت الحد الائتماني أو صلاحية الخصم (BR-06).
/// بعد الترحيل: ثابتة (BR-07)، ويتغير رصيدها فقط بالتحصيل والمرتجعات.
/// </summary>
public sealed class Invoice : AuditableAggregateRoot
{
    private readonly List<InvoiceLine> _lines = [];

    private Invoice(Guid id)
        : base(id)
    {
    }

    private Invoice()
    {
    }

    /// <summary>
    /// هوية المستند التجاري (F7.1): يولّدها الجهاز لكل بيع ويبقيها ثابتة مع كل إعادة وإن تغيّر مفتاح الطلب، بقيد فريد
    /// (الشركة، المعرّف). فالفاتورة نفسها لا تُنشأ مرتين، وفاتورتان متطابقتان بمعرّفين مختلفين بيعان مستقلان.
    /// </summary>
    public Guid DocumentId { get; private set; }

    /// <summary>بصمة محتوى المستند كما أُرسل أول مرة: المعرّف نفسه بمحتوى آخر يُرفض ولا يعيد هذه الفاتورة. فارغة للمنقول.</summary>
    public string? SourceHash { get; private set; }

    /// <summary>الرقم الرسمي (INV-HQ-2026-000123)؛ فارغ حتى الترحيل فلا تُستهلك أرقام لفواتير مرفوضة.</summary>
    public string? Number { get; private set; }

    public Guid CompanyId { get; private set; }

    public Guid BranchId { get; private set; }

    public Guid? TeamId { get; private set; }

    public Guid RepId { get; private set; }

    public string RepName { get; private set; } = null!;

    public Guid CustomerId { get; private set; }

    public string CustomerCode { get; private set; } = null!;

    public string CustomerName { get; private set; } = null!;

    public Guid? PriceListId { get; private set; }

    /// <summary>اسم قائمة الأسعار المطبّقة (نسخة للعرض).</summary>
    public string? PriceListName { get; private set; }

    public Guid? VisitId { get; private set; }

    public Guid? TripId { get; private set; }

    /// <summary>نوع الدفع.</summary>
    public PaymentType PaymentType { get; private set; }

    public InvoiceStatus Status { get; private set; }

    /// <summary>أسباب حاجة الفاتورة للاعتماد (قد تجتمع أكثر من سبب).</summary>
    public ApprovalReasons ApprovalReasons { get; private set; }

    /// <summary>تاريخ الفاتورة (بتوقيت الشركة)، ويُحدَّث لتاريخ الترحيل.</summary>
    public DateOnly InvoiceDate { get; private set; }

    public DateOnly DueDate { get; private set; }

    public DateTime? PostedAtUtc { get; private set; }

    /// <summary>إجمالي الفاتورة قبل الخصم.</summary>
    public decimal GrossAmount { get; private set; }

    /// <summary>إجمالي الخصم.</summary>
    public decimal DiscountAmount { get; private set; }

    /// <summary>صافي الفاتورة قبل الضريبة.</summary>
    public decimal NetAmount { get; private set; }

    /// <summary>إجمالي الضريبة.</summary>
    public decimal TaxAmount { get; private set; }

    public decimal Total { get; private set; }

    /// <summary>تكلفة البضاعة المثبّتة لحظة البيع (BR-15).</summary>
    public decimal CostAmount { get; private set; }

    /// <summary>ما سُدّد من الفاتورة.</summary>
    public decimal PaidAmount { get; private set; }

    /// <summary>قيمة المرتجعات المخصومة من رصيد الفاتورة.</summary>
    public decimal ReturnedAmount { get; private set; }

    /// <summary>ما خُصم من رصيد الفاتورة بإشعارات دائنة (تصحيح مالي بعد الترحيل، BR-07).</summary>
    public decimal CreditedAmount { get; private set; }

    /// <summary>المتبقي على الفاتورة: الإجمالي − المحصَّل − المرتجع − المخصوم بإشعارات دائنة. يُخزَّن لاستعلامات الذمم والأعمار.</summary>
    public decimal Balance { get; private set; }

    // ----- لقطة الفحص الائتماني لحظة البيع (للمعتمِد وللمراجعة) -----
    /// <summary>حد العميل الائتماني وقت البيع (لقرار الاعتماد).</summary>
    public decimal CreditLimitAtSale { get; private set; }

    /// <summary>رصيد العميل المفتوح وقت البيع.</summary>
    public decimal OpenBalanceAtSale { get; private set; }

    /// <summary>أقصى خصم مسموح للمندوب وقت البيع؛ ما تجاوزه يحتاج اعتماداً.</summary>
    public decimal RepMaxDiscountAtSale { get; private set; }

    /// <summary>مصدر الرصيد الذي قيس عليه الحد (F7.5): لحظي، أو آخر مسحوب بعلامة، أو محلي؛ ولا شيء للنقدي.</summary>
    public CreditSource CreditSource { get; private set; }

    /// <summary>وقت الرصيد في الـ ERP الذي قيس عليه الحد (للحظي والمحفوظ).</summary>
    public DateTime? CreditBalanceAsOfUtc { get; private set; }

    /// <summary>
    /// وقت ترحيل الفاتورة في الـ ERP بساعته (F7.7). الفاتورة المرحّلة هناك في هذا الوقت أو قبل وقت رصيد سُحب داخلة فيه، فلا تُضاف
    /// إليه؛ وما سواها «غير منعكس» يُضاف (F7.5). فارغ = لم تُرحَّل هناك بعد.
    /// </summary>
    public DateTime? ErpPostedAtUtc { get; private set; }

    /// <summary>صاحب قرار الاعتماد أو الرفض.</summary>
    public Guid? DecidedById { get; private set; }

    public string? DecidedByName { get; private set; }

    public DateTime? DecidedAtUtc { get; private set; }

    public string? DecisionNote { get; private set; }

    public string? Notes { get; private set; }

    /// <summary>فاتورة تاريخية منقولة من النظام السابق (رصيد افتتاحي للذمم، بلا أثر مخزني).</summary>
    public bool IsMigrated { get; private set; }

    public IReadOnlyCollection<InvoiceLine> Lines => _lines.AsReadOnly();

    public bool IsOverdue(DateOnly today) => Status == InvoiceStatus.Posted && Balance > 0 && DueDate < today;

    /// <summary>
    /// ينشئ الفاتورة من أسطر مسعّرة. يرفض نهائياً ما يخالف BR-05 (سعر دون الحد الأدنى)، ويحدد أسباب الاعتماد (BR-06).
    /// </summary>
    public static Result<Invoice> Create(
        CustomerSnapshot customer,
        SellerSnapshot seller,
        PaymentType paymentType,
        IReadOnlyList<PricedLine> lines,
        (Guid? Id, string? Name) priceList,
        decimal openBalance,
        decimal repMaxDiscount,
        Guid? visitId,
        Guid? tripId,
        DateOnly today,
        string? notes,
        DocumentIdentity? document = null,
        CreditCheck? credit = null)
    {
        var valid = lines.Where(l => l.Quantity > 0).ToList();
        if (valid.Count == 0)
        {
            return SalesErrors.EmptyLines;
        }

        if (valid.Select(l => l.Product.ProductId).Distinct().Count() != valid.Count)
        {
            return SalesErrors.DuplicateLines;
        }

        if (valid.FirstOrDefault(l => l.BelowMinPrice) is { } below)
        {
            return SalesErrors.BelowMinPrice(below.Product.Name, below.Product.MinPrice);
        }

        var invoice = new Invoice(SequentialGuid.New())
        {
            SourceHash = document?.SourceHash,
            CompanyId = customer.CompanyId,
            BranchId = customer.BranchId,
            TeamId = seller.TeamId,
            RepId = seller.RepId,
            RepName = seller.RepName,
            CustomerId = customer.Id,
            CustomerCode = customer.Code,
            CustomerName = customer.Name,
            PriceListId = priceList.Id,
            PriceListName = priceList.Name,
            VisitId = visitId,
            TripId = tripId,
            PaymentType = paymentType,
            InvoiceDate = today,
            DueDate = paymentType == PaymentType.Credit ? today.AddDays(customer.PaymentTermDays) : today,
            CreditLimitAtSale = customer.CreditLimit,
            OpenBalanceAtSale = openBalance,
            RepMaxDiscountAtSale = repMaxDiscount,
            CreditSource = paymentType == PaymentType.Credit ? credit?.Source ?? CreditSource.Local : CreditSource.None,
            CreditBalanceAsOfUtc = paymentType == PaymentType.Credit ? credit?.AsOfUtc : null,
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
        };
        invoice.DocumentId = document?.Id ?? invoice.Id;

        foreach (var line in valid)
        {
            invoice._lines.Add(InvoiceLine.From(invoice.Id, line));
        }

        invoice.Recalculate();

        // BR-06: البيع الآجل لا يتجاوز الحد الائتماني، والخصم اليدوي لا يتجاوز صلاحية المندوب، إلا باعتماد
        var reasons = ApprovalReasons.None;
        if (paymentType == PaymentType.Credit && openBalance + invoice.Total > customer.CreditLimit)
        {
            reasons |= ApprovalReasons.CreditLimit;
        }

        if (valid.Any(l => l.ManualDiscountPercent > repMaxDiscount))
        {
            reasons |= ApprovalReasons.Discount;
        }

        invoice.ApprovalReasons = reasons;
        invoice.Status = InvoiceStatus.PendingApproval; // يرحّلها المعالج فوراً إن لم تحتج اعتماداً
        return invoice;
    }

    /// <summary>فاتورة تاريخية من النظام السابق (للبيانات التجريبية والأرصدة الافتتاحية).</summary>
    public static Invoice Migrated(
        string number, CustomerSnapshot customer, SellerSnapshot seller, PaymentType paymentType, IReadOnlyList<PricedLine> lines, DateOnly date, DateTime postedAtUtc)
    {
        var invoice = new Invoice(SequentialGuid.New())
        {
            Number = number,
            CompanyId = customer.CompanyId,
            BranchId = customer.BranchId,
            TeamId = seller.TeamId,
            RepId = seller.RepId,
            RepName = seller.RepName,
            CustomerId = customer.Id,
            CustomerCode = customer.Code,
            CustomerName = customer.Name,
            PriceListId = customer.PriceListId,
            PaymentType = paymentType,
            Status = InvoiceStatus.Posted,
            InvoiceDate = date,
            DueDate = paymentType == PaymentType.Credit ? date.AddDays(customer.PaymentTermDays) : date,
            PostedAtUtc = postedAtUtc,
            CreditLimitAtSale = customer.CreditLimit,
            IsMigrated = true,
        };
        invoice.DocumentId = invoice.Id;

        foreach (var line in lines)
        {
            invoice._lines.Add(InvoiceLine.From(invoice.Id, line));
        }

        invoice.Recalculate();
        return invoice;
    }

    /// <summary>الترحيل: رقم رسمي وتاريخ الترحيل. المعتمِد (إن وُجد) لا يكون منشئ الفاتورة (BR-02).</summary>
    public Result Post(string number, DateOnly today, DateTime nowUtc, Actor? approver = null, string? note = null)
    {
        if (Status != InvoiceStatus.PendingApproval)
        {
            return Result.Failure(SalesErrors.InvalidStatus);
        }

        if (approver is not null)
        {
            if (approver.Id == RepId || approver.Id == CreatedBy)
            {
                return Result.Failure(SalesErrors.SelfApproval);
            }

            DecidedById = approver.Id;
            DecidedByName = approver.Name;
            DecidedAtUtc = nowUtc;
            DecisionNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        }
        else if (ApprovalReasons != ApprovalReasons.None)
        {
            return Result.Failure(SalesErrors.InvalidStatus);
        }

        // تاريخ الفاتورة هو تاريخ ترحيلها، والاستحقاق يُحسب منه
        var term = DueDate.DayNumber - InvoiceDate.DayNumber;
        InvoiceDate = today;
        DueDate = today.AddDays(term);
        Number = number;
        PostedAtUtc = nowUtc;
        Status = InvoiceStatus.Posted;

        // محرك الربحية يحمّل الفاتورة بتكاليفها في الخلفية (FR-24) عبر الـ Outbox، ضمن معاملة الترحيل نفسها
        Raise(PostedFact());
        return Result.Success();
    }

    /// <summary>
    /// حقيقة الترحيل كما تحتاجها الربحية: تُرفع حدثاً عند الترحيل، وتُبنى أيضاً للفواتير السابقة عند الاحتساب الأولي للتاريخ.
    /// </summary>
    public InvoicePostedEvent PostedFact() => new(
        Id, Number ?? string.Empty, CompanyId, BranchId, TeamId, RepId, RepName, CustomerId, CustomerName, InvoiceDate, PaymentType == PaymentType.Credit,
        DueDate.DayNumber - InvoiceDate.DayNumber, Total, VisitId, TripId,
        _lines.Select(l => new SaleLineFact(l.ProductId, l.ProductName, l.Category, l.Quantity, l.GrossAmount, l.DiscountAmount, l.NetAmount, l.CostAmount)).ToList());

    public Result Reject(Actor approver, string reason, DateTime nowUtc)
    {
        if (Status != InvoiceStatus.PendingApproval)
        {
            return Result.Failure(SalesErrors.InvalidStatus);
        }

        if (approver.Id == RepId)
        {
            return Result.Failure(SalesErrors.SelfApproval);
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            return Result.Failure(SalesErrors.ReasonRequired);
        }

        Status = InvoiceStatus.Rejected;
        DecidedById = approver.Id;
        DecidedByName = approver.Name;
        DecidedAtUtc = nowUtc;
        DecisionNote = reason.Trim();
        return Result.Success();
    }

    /// <summary>إلغاء قبل الترحيل (FR-12) من منشئها فقط؛ بعد الترحيل لا إلغاء (BR-07).</summary>
    public Result Cancel(Guid byId)
    {
        if (Status == InvoiceStatus.Posted)
        {
            return Result.Failure(SalesErrors.PostedImmutable);
        }

        if (Status != InvoiceStatus.PendingApproval)
        {
            return Result.Failure(SalesErrors.InvalidStatus);
        }

        if (byId != RepId)
        {
            return Result.Failure(SalesErrors.NotCreator);
        }

        Status = InvoiceStatus.Cancelled;

        // يُسحب طلب اعتمادها مع الإلغاء في معاملته (F2.2b)، فلا يبقى طلب ينتظر قراراً في فاتورة ملغاة
        Raise(new ApprovalWithdrawnEvent(ApprovalTypes.SalesInvoice, Id, byId, RepName));
        return Result.Success();
    }

    /// <summary>
    /// تطلب الفاتورة الموقوفة اعتمادها (BR-06، FR-38): الطلب يُحفظ معها في معاملتها، ويفتحه المحرك بعد الحفظ (F2.2b).
    /// </summary>
    public void RequestApproval(ApprovalRequestedEvent request)
    {
        // كل فاتورة تبدأ «بانتظار الاعتماد» ثم تُرحَّل فوراً إن لم تحتجه؛ فالموقوفة هي التي لها سبب اعتماد
        if (Status != InvoiceStatus.PendingApproval || ApprovalReasons == ApprovalReasons.None || !request.IsFor(ApprovalTypes.SalesInvoice, Id))
        {
            throw new InvalidOperationException("لا تطلب الاعتماد إلا فاتورة موقوفة، بطلب لها.");
        }

        Raise(request);
    }

    /// <summary>تسديد جزء من الفاتورة بسند قبض.</summary>
    internal Result ApplyPayment(decimal amount)
    {
        if (Status != InvoiceStatus.Posted)
        {
            return Result.Failure(SalesErrors.AllocationForeignInvoice);
        }

        if (amount <= 0)
        {
            return Result.Failure(SalesErrors.InvalidAmount);
        }

        if (amount > Balance)
        {
            return Result.Failure(SalesErrors.AllocationExceedsInvoice);
        }

        PaidAmount += amount;
        Balance -= amount;
        return Result.Success();
    }

    /// <summary>
    /// أثر مرتجع مرحّل: تُزاد الكميات المرتجعة على الأسطر، وتُخصم القيمة من رصيد الفاتورة بقدر المتبقي عليها.
    /// </summary>
    /// <returns>ما زاد عن رصيد الفاتورة (يصدر به إشعار دائن للعميل).</returns>
    internal decimal ApplyReturn(IEnumerable<(Guid ProductId, decimal Quantity)> lines, decimal amount)
    {
        foreach (var (productId, quantity) in lines)
        {
            _lines.First(l => l.ProductId == productId).AddReturned(quantity);
        }

        var applied = Math.Min(amount, Balance);
        ReturnedAmount += applied;
        Balance -= applied;
        return amount - applied;
    }

    /// <summary>
    /// أثر إشعار دائن: يُخصم من رصيد الفاتورة بقدر المتبقي عليها، والزائد (فاتورة مسددة) يبقى رصيداً دائناً للعميل.
    /// </summary>
    /// <returns>ما خُصم من رصيد الفاتورة.</returns>
    internal decimal ApplyCredit(decimal amount)
    {
        var applied = Math.Min(amount, Balance);
        CreditedAmount += applied;
        Balance -= applied;
        return applied;
    }

    private void Recalculate()
    {
        GrossAmount = _lines.Sum(l => l.GrossAmount);
        DiscountAmount = _lines.Sum(l => l.DiscountAmount);
        NetAmount = _lines.Sum(l => l.NetAmount);
        TaxAmount = _lines.Sum(l => l.TaxAmount);
        Total = _lines.Sum(l => l.LineTotal);
        CostAmount = _lines.Sum(l => l.CostAmount);
        Balance = Total - PaidAmount - ReturnedAmount - CreditedAmount;
    }
}

/// <summary>سطر الفاتورة: السعر والخصم والضريبة، وتكلفة البضاعة المثبّتة لحظة البيع (BR-15).</summary>
public sealed class InvoiceLine : Entity
{
    private InvoiceLine(Guid id)
        : base(id)
    {
    }

    private InvoiceLine()
    {
    }

    public Guid InvoiceId { get; private set; }

    public Guid ProductId { get; private set; }

    public string ProductCode { get; private set; } = null!;

    public string ProductName { get; private set; } = null!;

    public string Category { get; private set; } = null!;

    public string Unit { get; private set; } = null!;

    public decimal Quantity { get; private set; }

    /// <summary>سعر الوحدة من قائمة الأسعار.</summary>
    public decimal ListPrice { get; private set; }

    /// <summary>أدنى سعر مسموح وقت البيع.</summary>
    public decimal MinPrice { get; private set; }

    /// <summary>نسبة الخصم الآلي من قاعدة الكمية.</summary>
    public decimal AutoDiscountPercent { get; private set; }

    /// <summary>اسم قاعدة الخصم الآلي المطبّقة.</summary>
    public string? AutoRuleName { get; private set; }

    /// <summary>نسبة الخصم اليدوي الذي منحه المندوب.</summary>
    public decimal ManualDiscountPercent { get; private set; }

    /// <summary>نسبة الخصم الكلية (الآلي + اليدوي).</summary>
    public decimal DiscountPercent { get; private set; }

    /// <summary>سعر الوحدة بعد الخصم.</summary>
    public decimal UnitPrice { get; private set; }

    /// <summary>إجمالي السطر قبل الخصم.</summary>
    public decimal GrossAmount { get; private set; }

    /// <summary>قيمة الخصم.</summary>
    public decimal DiscountAmount { get; private set; }

    /// <summary>صافي السطر بعد الخصم وقبل الضريبة.</summary>
    public decimal NetAmount { get; private set; }

    public decimal TaxRate { get; private set; }

    /// <summary>قيمة الضريبة.</summary>
    public decimal TaxAmount { get; private set; }

    /// <summary>إجمالي السطر شاملاً الضريبة.</summary>
    public decimal LineTotal { get; private set; }

    public decimal UnitCost { get; private set; }

    public decimal CostAmount { get; private set; }

    /// <summary>ما أُرجع من كمية السطر؛ لا يتجاوز المباع.</summary>
    public decimal ReturnedQuantity { get; private set; }

    /// <summary>قيمة الوحدة شاملة الضريبة والخصم (أساس قيمة المرتجع).</summary>
    public decimal UnitGross => Quantity == 0 ? 0 : LineTotal / Quantity;

    internal static InvoiceLine From(Guid invoiceId, PricedLine line) => new(SequentialGuid.New())
    {
        InvoiceId = invoiceId,
        ProductId = line.Product.ProductId,
        ProductCode = line.Product.Code,
        ProductName = line.Product.Name,
        Category = line.Product.Category,
        Unit = line.Product.Unit,
        Quantity = line.Quantity,
        ListPrice = line.Product.ListPrice,
        MinPrice = line.Product.MinPrice,
        AutoDiscountPercent = line.AutoDiscountPercent,
        AutoRuleName = line.AutoRuleName,
        ManualDiscountPercent = line.ManualDiscountPercent,
        DiscountPercent = line.DiscountPercent,
        UnitPrice = line.UnitPrice,
        GrossAmount = line.GrossAmount,
        DiscountAmount = line.DiscountAmount,
        NetAmount = line.NetAmount,
        TaxRate = line.Product.TaxRate,
        TaxAmount = line.TaxAmount,
        LineTotal = line.LineTotal,
        UnitCost = line.Product.UnitCost,
        CostAmount = line.CostAmount,
    };

    internal void AddReturned(decimal quantity) => ReturnedQuantity += quantity;
}
