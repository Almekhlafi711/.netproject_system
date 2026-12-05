using System.Text.RegularExpressions;
using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Customers.Domain.Customers;

/// <summary>
/// العميل (FR-02): نسخة قراءة من مجال العملاء في الـ ERP (ADR-0009) ببياناته التجارية وحده الائتماني وأجله وقائمة أسعاره
/// وفرعه وحالته، ومعها حقول محلية لا تمسها المزامنة: الموقع ونطاقه، الشريحة والمنطقة، الملاحظات، إيقاف البيع الآجل
/// الميداني (D3.2)، وتاريخ إسناده للمناديب كاملاً (FR-07). الإسناد الحالي منسوخ في حقول Current* لتسريع مرشح نطاق البيانات
/// («عملائي» للمندوب، «عملاء فريقي» للمشرف).
/// </summary>
public sealed class Customer : AuditableAggregateRoot, IExternallyOwned
{
    public const int CodeMaxLength = 20;

    public const decimal MaxCreditLimit = 1_000_000_000;

    /// <summary>سبب الحالة حين يوقف الـ ERP العميل.</summary>
    public const string StoppedInErp = "موقوف في الـ ERP";

    private static readonly Regex CodePattern = new("^[A-Z0-9-]+$", RegexOptions.CultureInvariant);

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

    /// <summary>سبب الإيقاف (من الـ ERP)؛ فارغ للعميل النشط.</summary>
    public string? StatusReason { get; private set; }

    public string? ExternalId { get; private set; }

    public string? SourceSystem { get; private set; }

    public DateTime? SyncedAtUtc { get; private set; }

    public DateTime? SourceModifiedAtUtc { get; private set; }

    /// <summary>المندوب المسند إليه العميل حالياً؛ نسخة من آخر إسناد لتسريع الاستعلام والنطاق.</summary>
    public Guid? CurrentRepId { get; private set; }

    /// <summary>اسم المندوب الحالي (نسخة للعرض).</summary>
    public string? CurrentRepName { get; private set; }

    /// <summary>فريق المندوب الحالي؛ يحدد من يرى العميل من المشرفين.</summary>
    public Guid? CurrentTeamId { get; private set; }

    /// <summary>العميل المستهدف الذي تحوّل إلى هذا العميل (FR-03)، لتتبع مصدره.</summary>
    public Guid? SourceProspectId { get; private set; }

    /// <summary>
    /// تاريخ بدء التعامل مع الشركة (F3.14): به وحده يُعدّ العميل «جديداً». فارغ = غير معروف (عميل التحميل الأول بلا تاريخ موثوق
    /// من الـ ERP)، فلا يُعدّ جديداً، ولا يُستبدل بتاريخ وصوله أو مزامنته أبداً: تلك حقول تقنية لا تدخل مؤشراً.
    /// </summary>
    public DateOnly? CustomerSince { get; private set; }

    /// <summary>من أين جاء السجل: المنصة، أو الـ ERP بعد التحميل الأول، أو التحميل الأول. لا يتغير بعد إنشائه.</summary>
    public CustomerOrigin Origin { get; private set; }

    /// <summary>
    /// إيقاف البيع الآجل الميداني (D3.2، FR-31): محلي، بقرار مدير المبيعات أو بتوصية معتمدة، فلا يُباع له إلا نقداً حتى يُرفع.
    /// أما إيقاف العميل في الـ ERP فيمنع كل بيع (<see cref="Status"/>).
    /// </summary>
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

    /// <summary>
    /// عميل محلي من مستهدف معتمد (FR-03)، برمز محلي لا يتقاطع مع رموز الـ ERP، حتى يصير الاعتماد طلب إنشاء في الـ ERP (F3.7).
    /// بدأ التعامل معه يوم تفعيله (<paramref name="activatedOn"/>).
    /// </summary>
    public static Customer Create(
        Guid companyId, Guid branchId, string code, CustomerProfile profile, decimal creditLimit, int paymentTermDays, Guid? priceListId,
        DateOnly activatedOn, Guid? sourceProspectId = null)
    {
        var customer = new Customer(SequentialGuid.New(), companyId, branchId, code)
        {
            SourceProspectId = sourceProspectId,
            Origin = CustomerOrigin.Platform,
            CustomerSince = activatedOn,
        };
        customer.Update(profile);
        customer.CreditLimit = creditLimit;
        customer.PaymentTermDays = paymentTermDays;
        customer.PriceListId = priceListId;
        return customer;
    }

    /// <summary>
    /// عميل يصل من الـ ERP لأول مرة. من التحميل الأول (<paramref name="bulkLoad"/>) كان عميلاً قبل أن تصل المنصة إلى الـ ERP،
    /// فلا يُعرف بدء تعامله، ويبقى فارغاً حتى تاريخ موثوق من الـ ERP (F3.7). ومن مزامنة لاحقة فتحته الشركة هناك الآن، فبدأ
    /// التعامل يوم وصوله (وبتاريخ الـ ERP إن وُجد، مع F3.7).
    /// </summary>
    public static Result<Customer> FromSource(
        Guid companyId, string externalId, string sourceSystem, CustomerSourceData data, DateTime sourceModifiedAtUtc, DateTime nowUtc, bool bulkLoad)
    {
        // الرمز يُكتب في التطبيق بعد التحقق منه؛ وغيابه علامة السجل الجديد
        var customer = new Customer(SequentialGuid.New(), companyId, data.BranchId, code: null!)
        {
            Origin = bulkLoad ? CustomerOrigin.BulkLoad : CustomerOrigin.ErpIncremental,
            CustomerSince = bulkLoad ? null : DateOnly.FromDateTime(nowUtc),
        };
        var applied = customer.ApplyFromSource(externalId, sourceSystem, data, sourceModifiedAtUtc, nowUtc);
        return applied.IsFailure ? applied.Error : customer;
    }

    /// <summary>
    /// تطبيق نسخة واردة من الـ ERP (أو ربط عميل محلي قائم بالرمز، فيبقى معرّفه وإسناده وفواتيره وزياراته). لا يكتب إلا ما
    /// يملكه الـ ERP؛ والنسخة الأقدم من المحفوظة لا تُطبَّق، والإيقاف هناك يُقبل دائماً. وإن نقله الـ ERP إلى فرع آخر فُرِّغت
    /// منطقته (مناطق الفرع السابق).
    /// </summary>
    public Result<SourceChange> ApplyFromSource(
        string externalId, string sourceSystem, CustomerSourceData data, DateTime sourceModifiedAtUtc, DateTime nowUtc)
    {
        var code = data.Code.Trim().ToUpperInvariant();
        if (code.Length is 0 or > CodeMaxLength || !CodePattern.IsMatch(code))
        {
            return CustomersErrors.InvalidCode(data.Code);
        }

        if (Invalid(code, data) is { } reason)
        {
            return CustomersErrors.InvalidSourceData(reason);
        }

        if (this.IsLinkedElsewhere(externalId, sourceSystem))
        {
            return CustomersErrors.LinkedElsewhere(Code);
        }

        if (this.HasNewerThan(sourceModifiedAtUtc))
        {
            return SourceChange.Unchanged;
        }

        var wasActive = Status == CustomerStatus.Active;
        var isNew = Code is null;
        if (BranchId != data.BranchId)
        {
            TerritoryId = null;
        }

        ExternalId = externalId;
        SourceSystem = sourceSystem;
        Code = code;
        Name = data.Name.Trim();
        LegalName = Clean(data.LegalName);
        Phone = Clean(data.Phone);
        City = Clean(data.City);
        Address = Clean(data.Address);
        TaxNumber = Clean(data.TaxNumber);
        CommercialRegister = Clean(data.CommercialRegister);
        CreditLimit = data.CreditLimit;
        PaymentTermDays = data.PaymentTermDays;
        PriceListId = data.PriceListId;
        BranchId = data.BranchId;
        Status = data.IsActive ? CustomerStatus.Active : CustomerStatus.Suspended;
        StatusReason = data.IsActive ? null : StoppedInErp;
        SourceModifiedAtUtc = sourceModifiedAtUtc;
        SyncedAtUtc = nowUtc;

        return isNew || wasActive == data.IsActive ? SourceChange.Updated
            : data.IsActive ? SourceChange.Reactivated
            : SourceChange.Deactivated;
    }

    /// <summary>
    /// تاريخ بدء تعامل موثوق يأتي من خارج المزامنة لعميل لا يُعرف بدء تعامله: تواريخ بيانات العرض اليوم، وتاريخ الـ ERP بعد فحص
    /// عينته مع F3.7. لا يُكتب تاريخ في المستقبل، ولا يُغيَّر تاريخ معروف.
    /// </summary>
    public Result RecordCustomerSince(DateOnly since, DateOnly today)
    {
        if (since > today)
        {
            return Result.Failure(CustomersErrors.CustomerSinceInFuture);
        }

        if (CustomerSince is not null)
        {
            return Result.Failure(CustomersErrors.CustomerSinceKnown);
        }

        CustomerSince = since;
        return Result.Success();
    }

    /// <summary>ما تملكه المنصة (D3.5): الشريحة والمنطقة والموقع ونطاقه ومن يُسأل عنه والملاحظات. المزامنة لا تمسها.</summary>
    public Result UpdateFieldProfile(CustomerFieldProfile profile)
    {
        if (profile.Latitude.HasValue != profile.Longitude.HasValue)
        {
            return Result.Failure(CustomersErrors.IncompleteLocation);
        }

        Segment = profile.Segment;
        TerritoryId = profile.TerritoryId;
        ContactPerson = Clean(profile.ContactPerson);
        Latitude = profile.Latitude;
        Longitude = profile.Longitude;
        GeofenceMeters = profile.GeofenceMeters;
        Notes = Clean(profile.Notes);
        return Result.Success();
    }

    private void Update(CustomerProfile profile)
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

    private static string? Invalid(string code, CustomerSourceData data) =>
        string.IsNullOrWhiteSpace(data.Name) || data.Name.Trim().Length > 200 ? $"اسم العميل «{code}» فارغ أو أطول من 200 حرف"
        : data.CreditLimit is < 0 or > MaxCreditLimit ? $"الحد الائتماني للعميل «{code}» خارج 0–{MaxCreditLimit:N0}"
        : data.PaymentTermDays is < 0 or > 365 ? $"أجل السداد للعميل «{code}» خارج 0–365 يوماً"
        : data.LegalName?.Trim().Length > 200 ? $"الاسم القانوني للعميل «{code}» أطول من 200 حرف"
        : data.Phone?.Trim().Length > 30 ? $"هاتف العميل «{code}» أطول من 30 حرفاً"
        : data.City?.Trim().Length > 80 ? $"مدينة العميل «{code}» أطول من 80 حرفاً"
        : data.Address?.Trim().Length > 300 ? $"عنوان العميل «{code}» أطول من 300 حرف"
        : data.TaxNumber?.Trim().Length > 50 || data.CommercialRegister?.Trim().Length > 50 ? $"الرقم الضريبي أو السجل التجاري للعميل «{code}» أطول من 50 حرفاً"
        : null;

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
