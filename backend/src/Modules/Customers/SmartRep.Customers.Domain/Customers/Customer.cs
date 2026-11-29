using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Customers.Domain.Customers;

/// <summary>شريحة العميل: تؤثر في قائمة أسعاره، وفي تحليل ربحية القنوات (FR-32).</summary>
public enum CustomerSegment
{
    Retail = 0,
    Wholesale = 1,
    Supermarket = 2,
    HoReCa = 3,
    Kiosk = 4,
    Institution = 5,
}

/// <summary>
/// دورة حياة العميل (القسم 3.8.5): يصبح نشطاً بعد مراجعة المستهدف، ويُوقف ويُعاد تفعيله،
/// ولا يُحذف في أي مسار فيبقى تاريخه متاحاً للتحليل.
/// </summary>
public enum CustomerStatus
{
    Active = 0,
    Suspended = 1,
}

/// <summary>من يتحمل متابعة دين العميل القائم عند تحويله لمندوب آخر (FR-07).</summary>
public enum DebtResponsibility
{
    /// <summary>الديون السابقة تبقى على المندوب السابق حتى تحصيلها، والجديد مسؤول عمّا يبيعه هو.</summary>
    PreviousRep = 0,

    /// <summary>ينتقل الرصيد القائم كله إلى مسؤولية المندوب الجديد.</summary>
    NewRep = 1,
}

/// <summary>المندوب كما يُحفظ مع الإسناد: معرّفه واسمه وفريقه لحظة الإسناد.</summary>
public sealed record RepInfo(Guid UserId, string Name, Guid? TeamId);

/// <summary>بيانات العميل القابلة للتعديل (FR-02).</summary>
public sealed record CustomerProfile(
    string Name,
    string? LegalName,
    CustomerSegment Segment,
    Guid? TerritoryId,
    string? ContactPerson,
    string? Phone,
    string? City,
    string? Address,
    decimal? Latitude,
    decimal? Longitude,
    int? GeofenceMeters,
    string? TaxNumber,
    string? CommercialRegister,
    string? Notes);

/// <summary>
/// العميل (FR-02): بياناته وموقعه ونطاقه الجغرافي وحده الائتماني وقائمة أسعاره وحالته،
/// مع تاريخ إسناده للمناديب كاملاً (FR-07). الإسناد الحالي منسوخ في حقول Current* لتسريع
/// مرشح نطاق البيانات («عملائي» للمندوب، «عملاء فريقي» للمشرف).
/// </summary>
public sealed class Customer : AuditableAggregateRoot
{
    private readonly List<CustomerAssignment> _assignments = [];

    private Customer(Guid id, Guid companyId, Guid branchId, string code)
        : base(id)
    {
        CompanyId = companyId;
        BranchId = branchId;
        Code = code;
        Status = CustomerStatus.Active;
    }

    private Customer()
    {
    }

    public Guid CompanyId { get; private set; }

    public Guid BranchId { get; private set; }

    public Guid? TerritoryId { get; private set; }

    public string Code { get; private set; } = null!;

    public string Name { get; private set; } = null!;

    /// <summary>الاسم القانوني في السجل التجاري (للفواتير الضريبية).</summary>
    public string? LegalName { get; private set; }

    /// <summary>شريحة العميل (حجم التعامل) التي تحدد أولوية زيارته.</summary>
    public CustomerSegment Segment { get; private set; }

    public string? ContactPerson { get; private set; }

    public string? Phone { get; private set; }

    public string? City { get; private set; }

    public string? Address { get; private set; }

    public decimal? Latitude { get; private set; }

    public decimal? Longitude { get; private set; }

    /// <summary>نصف قطر النطاق الجغرافي لقبول الزيارة (BR-11). فارغ = السياسة العامة.</summary>
    public int? GeofenceMeters { get; private set; }

    /// <summary>الرقم الضريبي للعميل.</summary>
    public string? TaxNumber { get; private set; }

    /// <summary>رقم السجل التجاري للعميل.</summary>
    public string? CommercialRegister { get; private set; }

    public string? Notes { get; private set; }

    /// <summary>الحد الائتماني: لا بيع آجل يتجاوزه دون اعتماد (BR-06).</summary>
    public decimal CreditLimit { get; private set; }

    /// <summary>أجل السداد بالأيام (0 = نقدي).</summary>
    public int PaymentTermDays { get; private set; }

    /// <summary>قائمة أسعار العميل في وحدة Catalog (معرّف فقط، لا مفتاح أجنبي بين الوحدات). فارغ = القائمة الافتراضية.</summary>
    public Guid? PriceListId { get; private set; }

    public CustomerStatus Status { get; private set; }

    /// <summary>سبب آخر تغيير في حالة العميل (إيقاف، إعادة تفعيل).</summary>
    public string? StatusReason { get; private set; }

    /// <summary>المندوب المسند إليه العميل حالياً؛ نسخة من آخر إسناد لتسريع الاستعلام والنطاق.</summary>
    public Guid? CurrentRepId { get; private set; }

    /// <summary>اسم المندوب الحالي (نسخة للعرض).</summary>
    public string? CurrentRepName { get; private set; }

    /// <summary>فريق المندوب الحالي؛ يحدد من يرى العميل من المشرفين.</summary>
    public Guid? CurrentTeamId { get; private set; }

    /// <summary>العميل المستهدف الذي تحوّل إلى هذا العميل (FR-03)، لتتبع مصدره.</summary>
    public Guid? SourceProspectId { get; private set; }

    /// <summary>تجميد البيع الآجل (FR-31): يُفرض بتوصية معتمدة، فلا يُباع له إلا نقداً حتى يُرفع.</summary>
    public bool CreditHold { get; private set; }

    /// <summary>سبب إيقاف البيع الآجل.</summary>
    public string? CreditHoldReason { get; private set; }

    /// <summary>وقت إيقاف البيع الآجل للعميل (UTC)؛ فارغ يعني الآجل متاح.</summary>
    public DateTime? CreditHoldAtUtc { get; private set; }

    public void HoldCredit(string reason, DateTime nowUtc)
    {
        CreditHold = true;
        CreditHoldReason = reason.Length > 300 ? reason[..300] : reason;
        CreditHoldAtUtc = nowUtc;
    }

    public void ReleaseCredit()
    {
        CreditHold = false;
        CreditHoldReason = null;
        CreditHoldAtUtc = null;
    }

    public IReadOnlyCollection<CustomerAssignment> Assignments => _assignments.AsReadOnly();

    public static Customer Create(Guid companyId, Guid branchId, string code, CustomerProfile profile, decimal creditLimit, int paymentTermDays, Guid? priceListId, Guid? sourceProspectId = null)
    {
        var customer = new Customer(SequentialGuid.New(), companyId, branchId, code) { SourceProspectId = sourceProspectId };
        customer.Update(profile);
        customer.SetCommercialTerms(creditLimit, paymentTermDays, priceListId);
        return customer;
    }

    public void Update(CustomerProfile profile)
    {
        Name = profile.Name.Trim();
        LegalName = Clean(profile.LegalName);
        Segment = profile.Segment;
        TerritoryId = profile.TerritoryId;
        ContactPerson = Clean(profile.ContactPerson);
        Phone = Clean(profile.Phone);
        City = Clean(profile.City);
        Address = Clean(profile.Address);
        Latitude = profile.Latitude;
        Longitude = profile.Longitude;
        GeofenceMeters = profile.GeofenceMeters;
        TaxNumber = Clean(profile.TaxNumber);
        CommercialRegister = Clean(profile.CommercialRegister);
        Notes = Clean(profile.Notes);
    }

    public void SetCommercialTerms(decimal creditLimit, int paymentTermDays, Guid? priceListId)
    {
        CreditLimit = creditLimit;
        PaymentTermDays = paymentTermDays;
        PriceListId = priceListId;
    }

    /// <summary>
    /// إسناد العميل لمندوب أو تحويله إليه (FR-07، BR-04).
    /// الإسناد السابق لا يُحذف ولا يُعدَّل إلا بإغلاق فترته في اليوم السابق لبداية الجديد،
    /// فتبقى الفواتير السابقة منسوبة لمن أصدرها، ويُحفظ قرار مسؤولية الدين مع الإسناد الجديد.
    /// </summary>
    public Result AssignTo(RepInfo rep, DateOnly effectiveFrom, DateTime nowUtc, string? reason, DebtResponsibility debt, Guid byUserId, string byName)
    {
        if (effectiveFrom > DateOnly.FromDateTime(nowUtc))
        {
            return Result.Failure(CustomersErrors.FutureAssignment);
        }

        var current = _assignments.Find(a => a.ValidTo is null);
        if (current is not null && current.RepId == rep.UserId)
        {
            return Result.Failure(CustomersErrors.AlreadyAssignedToRep);
        }

        // BR-04: الفترة الجديدة تبدأ بعد بداية الحالية وبعد نهاية كل الفترات المغلقة
        var lastClosedEnd = _assignments.Where(a => a.ValidTo is not null).Select(a => a.ValidTo).Max();
        if ((current is not null && effectiveFrom <= current.ValidFrom) || (lastClosedEnd is { } end && effectiveFrom <= end))
        {
            return Result.Failure(CustomersErrors.AssignmentOverlap);
        }

        current?.Close(effectiveFrom.AddDays(-1));
        _assignments.Add(new CustomerAssignment(
            SequentialGuid.New(), Id, rep, effectiveFrom, current is null ? null : debt, reason?.Trim(), byUserId, byName, current?.RepName, nowUtc));

        CurrentRepId = rep.UserId;
        CurrentRepName = rep.Name;
        CurrentTeamId = rep.TeamId;
        return Result.Success();
    }

    /// <summary>
    /// انتقل المندوب المسند إلى فريق آخر: يتبعه العميل (المشرف الجديد يراه ويتابعه). الإسناد نفسه لا يتغير،
    /// وسجل الإسنادات يحفظ الفريق وقت كل إسناد.
    /// </summary>
    public bool FollowRepTeam(Guid repId, Guid? teamId)
    {
        if (CurrentRepId != repId || CurrentTeamId == teamId)
        {
            return false;
        }

        CurrentTeamId = teamId;
        return true;
    }

    public Result Suspend(string reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            return Result.Failure(CustomersErrors.SuspendReasonRequired);
        }

        if (Status == CustomerStatus.Suspended)
        {
            return Result.Failure(CustomersErrors.AlreadyInStatus);
        }

        Status = CustomerStatus.Suspended;
        StatusReason = reason.Trim();
        return Result.Success();
    }

    public Result Reactivate()
    {
        if (Status == CustomerStatus.Active)
        {
            return Result.Failure(CustomersErrors.AlreadyInStatus);
        }

        Status = CustomerStatus.Active;
        StatusReason = null;
        return Result.Success();
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

/// <summary>
/// فترة إسناد العميل لمندوب. سجل تاريخي: يُنشأ ثم تُغلق فترته عند التحويل، ولا يُحذف أبداً (BR-04).
/// </summary>
public sealed class CustomerAssignment : Entity
{
    internal CustomerAssignment(
        Guid id, Guid customerId, RepInfo rep, DateOnly validFrom, DebtResponsibility? debt, string? reason,
        Guid assignedById, string assignedByName, string? previousRepName, DateTime assignedAtUtc)
        : base(id)
    {
        CustomerId = customerId;
        RepId = rep.UserId;
        RepName = rep.Name;
        TeamId = rep.TeamId;
        ValidFrom = validFrom;
        DebtResponsibility = debt;
        Reason = reason;
        AssignedById = assignedById;
        AssignedByName = assignedByName;
        PreviousRepName = previousRepName;
        AssignedAtUtc = assignedAtUtc;
    }

    private CustomerAssignment()
    {
    }

    public Guid CustomerId { get; private set; }

    public Guid RepId { get; private set; }

    public string RepName { get; private set; } = null!;

    public Guid? TeamId { get; private set; }

    public DateOnly ValidFrom { get; private set; }

    /// <summary>فارغ = الإسناد الحالي.</summary>
    public DateOnly? ValidTo { get; private set; }

    /// <summary>قرار مسؤولية الدين عند التحويل (فارغ في أول إسناد).</summary>
    public DebtResponsibility? DebtResponsibility { get; private set; }

    public string? Reason { get; private set; }

    /// <summary>اسم المندوب السابق قبل هذا الإسناد (فارغ في الإسناد الأول).</summary>
    public string? PreviousRepName { get; private set; }

    /// <summary>المستخدم الذي نفّذ الإسناد.</summary>
    public Guid AssignedById { get; private set; }

    /// <summary>اسم من نفّذ الإسناد (نسخة للعرض).</summary>
    public string AssignedByName { get; private set; } = null!;

    /// <summary>وقت تنفيذ الإسناد (UTC).</summary>
    public DateTime AssignedAtUtc { get; private set; }

    internal void Close(DateOnly validTo) => ValidTo = validTo;
}
