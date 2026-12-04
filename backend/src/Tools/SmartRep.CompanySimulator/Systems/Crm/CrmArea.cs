using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using SmartRep.CompanySimulator.Contract;
using SmartRep.CompanySimulator.Systems.Accounting;
using SmartRep.CompanySimulator.Systems.Sales;

namespace SmartRep.CompanySimulator.Systems.Crm;

/// <summary>
/// عميل بصيغة العقد v1: بياناته التجارية والمالية وحدها (الموقع والنطاق والإسناد ملك المنصة). <c>requestId</c> مفتاح طلب
/// الإنشاء الذي أنشأه، إن أُنشئ من طلب المنصة.
/// </summary>
public sealed record CustomerDto(
    string ExternalId, string Code, string Name, string? LegalName, string? Phone, string? City, string? Address, string? TaxNumber,
    string? CommercialRegister, decimal CreditLimit, int PaymentTermDays, string? PriceListCode, string BranchCode, string? RequestId,
    bool IsActive, DateTime ModifiedAtUtc);

/// <summary>موزع (<c>distributor</c>) أو وكيل (<c>agent</c>) بصيغة العقد v1، بشروطه التجارية وعقده.</summary>
public sealed record PartnerDto(
    string ExternalId, string Code, string Name, string Kind, string? ContactPerson, string? Phone, string? City, string? Address,
    decimal CreditLimit, int PaymentTermDays, decimal TradeDiscountPercent, DateOnly ContractStart, DateOnly? ContractEnd, string BranchCode,
    bool IsActive, DateTime ModifiedAtUtc);

/// <summary>
/// طلب إنشاء عميل من مستهدف اعتمدته المنصة. الاسم ورمز الفرع لازمان؛ والرمز والحد الائتماني والأجل يقررها الـ ERP.
/// </summary>
public sealed record CustomerRequestDto(
    string Name, string? LegalName, string? Phone, string? City, string? Address, string? TaxNumber, string? CommercialRegister,
    string BranchCode, string? PriceListCode, string? Notes);

/// <summary>
/// تعديل يجريه «محاسب العملاء» على عميل أو إضافته (الاسم، الحد الائتماني، الأجل، قائمة الأسعار، الفرع، الإيقاف).
/// </summary>
public sealed record CustomerChange(
    string? Name, decimal? CreditLimit, int? PaymentTermDays, string? PriceListCode, bool? IsActive, string? BranchCode = null);

/// <summary>تعديل يجريه «محاسب العملاء» على موزع أو وكيل (الاسم، الحد، الأجل، الخصم التجاري، الإيقاف).</summary>
public sealed record PartnerChange(string? Name, decimal? CreditLimit, int? PaymentTermDays, decimal? TradeDiscountPercent, bool? IsActive);

/// <summary>
/// بيانات مجال العملاء في الـ ERP المحاكي: العملاء العشرون والموزعون الثلاثة كما كانوا يُزرعون في المنصة قبل سبرنت 3،
/// برموزهم، فتُربط بهم السجلات القائمة (بإسنادها وفواتيرها وزياراتها) في أول مزامنة دون فقد. كلهم في الفرع الرئيسي.
/// </summary>
public sealed class CrmStore
{
    public const string RequestsPath = "customer-requests";

    /// <summary>الفرع الرئيسي: فرع العملاء والموزعين كلهم، والعميل المضاف بلا رمز فرع.</summary>
    public const string MainBranch = "HQ";

    // الاسم، الحي، الحد الائتماني، الأجل، قائمة الأسعار (بترتيب رموزهم C-00001…)
    private static readonly (string Name, string District, decimal Credit, int Days, string PriceList)[] Customers =
    [
        ("مؤسسة النور التجارية", "الحصبة", 3_500_000, 30, "WHL"),
        ("بقالة الوفاء", "شملان", 250_000, 7, "RTL"),
        ("سوبرماركت المدينة", "مذبح", 1_200_000, 15, "SPM"),
        ("مطعم الريف اليمني", "الحصبة", 300_000, 7, "RTL"),
        ("كشك السعادة", "شملان", 50_000, 0, "RTL"),
        ("مركز الأمانة للمواد الغذائية", "الجراف", 2_800_000, 30, "WHL"),
        ("بقالة الإخلاص", "مذبح", 180_000, 7, "RTL"),
        ("هايبر الشمال", "الحصبة", 1_600_000, 15, "SPM"),
        ("مؤسسة اليمامة للتجارة", "حدة", 4_000_000, 30, "WHL"),
        ("سوبرماركت حدة", "حدة", 1_400_000, 15, "SPM"),
        ("بقالة الريان", "السبعين", 200_000, 7, "RTL"),
        ("مقهى الروضة", "حدة", 150_000, 7, "RTL"),
        ("مستشفى الأمل (مقصف)", "السبعين", 600_000, 30, "SPM"),
        ("بقالة الطموح", "بيت بوس", 120_000, 0, "RTL"),
        ("مركز الجنوب التجاري", "بيت بوس", 2_200_000, 30, "WHL"),
        ("كشك الصفا", "السبعين", 40_000, 0, "RTL"),
        ("أسواق التحرير", "التحرير", 1_800_000, 15, "SPM"),
        ("بقالة باب اليمن", "باب اليمن", 160_000, 7, "RTL"),
        ("مطعم الشيباني", "التحرير", 350_000, 7, "RTL"),
        ("مدرسة الثورة (مقصف)", "الزبيري", 250_000, 30, "RTL"),
    ];

    // بقالة الطموح موقوفة في الـ ERP (شيك مرتجع بانتظار التسوية)
    private const int SuspendedIndex = 13;

    public RecordStore<CustomerDto> CustomerRecords { get; } = new(
        Customers.Select((c, i) => new CustomerDto(
            (5001 + i).ToString(CultureInfo.InvariantCulture), CustomerCode(i + 1), c.Name, LegalName: null,
            Phone: $"77{(1234500 + (i * 37)).ToString("D7", CultureInfo.InvariantCulture)}", City: "صنعاء", Address: $"{c.District}، صنعاء",
            TaxNumber: null, CommercialRegister: null, c.Credit, c.Days, c.PriceList, MainBranch, RequestId: null,
            IsActive: i != SuspendedIndex, DemoCatalog.Origin.AddMinutes(100 + i))),
        c => c.Code,
        DemoCatalog.Origin.AddMinutes(100 + Customers.Length));

    public RecordStore<PartnerDto> Partners { get; } = new(SeedPartners(), p => p.Code, DemoCatalog.Origin.AddMinutes(130));

    /// <summary>
    /// ينشئ العميل من طلب المنصة مرة واحدة لكل مفتاح: برمز تالٍ، بلا حد ائتماني ولا أجل (نقدي حتى يقررهما المحاسب)، حاملاً
    /// المفتاح في <c>RequestId</c>، فيظهر في الصفحة التالية لمسار العملاء.
    /// </summary>
    public CustomerDto CreateFromRequest(string requestId, CustomerRequestDto request) =>
        CustomerRecords.FindOrAdd(
            c => string.Equals(c.RequestId, requestId, StringComparison.Ordinal),
            (n, at) => new CustomerDto(
                (5000 + n).ToString(CultureInfo.InvariantCulture), CustomerCode(n), request.Name.Trim(), request.LegalName, request.Phone,
                request.City, request.Address, request.TaxNumber, request.CommercialRegister, CreditLimit: 0, PaymentTermDays: 0,
                request.PriceListCode?.ToUpperInvariant(), request.BranchCode.ToUpperInvariant(), requestId, IsActive: true, at)).Item;

    private static string CustomerCode(int number) => $"C-{number.ToString("D5", CultureInfo.InvariantCulture)}";

    private static List<PartnerDto> SeedPartners()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        return
        [
            new("7001", "D-0001", "مؤسسة الرواد للتوزيع", "distributor", "وليد الزهيري", "771000042", "صنعاء", "شارع الزبيري",
                150_000_000, 45, 7, today.AddMonths(-10), today.AddMonths(14), MainBranch, true, DemoCatalog.Origin.AddMinutes(127)),
            new("7002", "D-0002", "شركة النخبة للإمداد", "distributor", "سامي الحميري", "771000043", "صنعاء", "حدة",
                40_000_000, 30, 5, today.AddMonths(-11), today.AddDays(20), MainBranch, true, DemoCatalog.Origin.AddMinutes(128)),
            new("7003", "A-0001", "وكالة الأمين التجارية", "agent", "عبدالله الأمين", "771000044", "صنعاء", "الجراف",
                8_000_000, 15, 5, today.AddMonths(-3), null, MainBranch, true, DemoCatalog.Origin.AddMinutes(129)),
        ];
    }
}

/// <summary>
/// مسارات مجال العملاء: <c>/crm/v1/customers</c> و<c>/crm/v1/partners</c> بترقيم «ما تغيّر»، و<c>POST /crm/v1/customer-requests</c>
/// لطلب إنشاء عميل بمفتاح منع تكرار.
/// </summary>
public static class CrmArea
{
    public static void Map(RouteGroupBuilder crm, RouteGroupBuilder control)
    {
        crm.MapGet("customers", (DateTime? changedSince, string? cursor, int? limit, CrmStore store) =>
                ChangeFeed.Respond(store.CustomerRecords.Items, c => c.ModifiedAtUtc, c => c.ExternalId, changedSince, cursor, limit))
            .WithName("GetCustomers")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .WithSummary("العملاء ببياناتهم التجارية وشروطهم الائتمانية");

        crm.MapGet("partners", (DateTime? changedSince, string? cursor, int? limit, CrmStore store) =>
                ChangeFeed.Respond(store.Partners.Items, p => p.ModifiedAtUtc, p => p.ExternalId, changedSince, cursor, limit))
            .WithName("GetPartners")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .WithSummary("الموزعون والوكلاء بشروطهم التجارية وعقودهم");

        crm.MapPost(CrmStore.RequestsPath, RequestCustomer)
            .WithName("RequestCustomer")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithSummary("طلب إنشاء عميل من مستهدف معتمد (بمفتاح منع التكرار في الرأس Idempotency-Key)")
            .WithDescription("يُنشأ العميل مرة واحدة لكل مفتاح ويظهر في الصفحة التالية لمورد customers حاملاً المفتاح في requestId. " +
                             "الاسم ورمز الفرع لازمان؛ والفرع أو قائمة الأسعار غير المعروفة ترفض الطلب (422).");

        control.MapPut("crm/customers/{code}", (string code, CustomerChange change, CrmStore store) =>
                Results.Ok(store.CustomerRecords.ChangeOrAdd(
                    code,
                    (c, at) => c with
                    {
                        Name = change.Name ?? c.Name,
                        CreditLimit = change.CreditLimit ?? c.CreditLimit,
                        PaymentTermDays = change.PaymentTermDays ?? c.PaymentTermDays,
                        PriceListCode = change.PriceListCode?.ToUpperInvariant() ?? c.PriceListCode,
                        BranchCode = change.BranchCode?.ToUpperInvariant() ?? c.BranchCode,
                        IsActive = change.IsActive ?? c.IsActive,
                        ModifiedAtUtc = at,
                    },
                    (n, at) => new CustomerDto(
                        (5000 + n).ToString(CultureInfo.InvariantCulture), code.ToUpperInvariant(), change.Name ?? code, LegalName: null,
                        Phone: null, City: null, Address: null, TaxNumber: null, CommercialRegister: null, change.CreditLimit ?? 0,
                        change.PaymentTermDays ?? 0, change.PriceListCode?.ToUpperInvariant(), change.BranchCode?.ToUpperInvariant() ?? CrmStore.MainBranch,
                        RequestId: null, change.IsActive ?? true, at))))
            .WithSummary("محاكاة تعديل محاسب العملاء لعميل أو إضافته (الاسم، الحد الائتماني، الأجل، قائمة الأسعار، الفرع، الإيقاف)");

        control.MapPut("crm/partners/{code}", (string code, PartnerChange change, CrmStore store) =>
                store.Partners.Change(code, (p, at) => p with
                {
                    Name = change.Name ?? p.Name,
                    CreditLimit = change.CreditLimit ?? p.CreditLimit,
                    PaymentTermDays = change.PaymentTermDays ?? p.PaymentTermDays,
                    TradeDiscountPercent = change.TradeDiscountPercent ?? p.TradeDiscountPercent,
                    IsActive = change.IsActive ?? p.IsActive,
                    ModifiedAtUtc = at,
                }) is { } partner ? Results.Ok(partner) : Results.NotFound())
            .WithSummary("محاكاة تعديل محاسب العملاء لموزع أو وكيل (الاسم، الحد، الأجل، الخصم التجاري، الإيقاف)");
    }

    private static Results<Ok<SendResponse>, ProblemHttpResult> RequestCustomer(
        [FromHeader(Name = ContractDocuments.IdempotencyHeader)] string idempotencyKey,
        CustomerRequestDto request,
        CrmStore crm,
        AccountingStore accounting,
        SalesStore sales,
        Inbox inbox)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey))
        {
            return Problem(StatusCodes.Status400BadRequest, "مفتاح منع التكرار مفقود", $"أرسل الرأس {ContractDocuments.IdempotencyHeader}.");
        }

        if (string.IsNullOrWhiteSpace(request.Name) || string.IsNullOrWhiteSpace(request.BranchCode))
        {
            return Problem(StatusCodes.Status400BadRequest, "بيانات ناقصة", "اسم العميل ورمز فرعه لازمان.");
        }

        if (!accounting.Branches.Any(b => b.IsActive && string.Equals(b.Code, request.BranchCode, StringComparison.OrdinalIgnoreCase)))
        {
            return Problem(StatusCodes.Status422UnprocessableEntity, "فرع غير معروف", $"لا فرع نشط بالرمز «{request.BranchCode}».");
        }

        if (request.PriceListCode is { } priceList && sales.PriceLists.Find(priceList) is not { IsActive: true })
        {
            return Problem(StatusCodes.Status422UnprocessableEntity, "قائمة أسعار غير معروفة", $"لا قائمة أسعار نشطة بالرمز «{priceList}».");
        }

        var received = inbox.Receive("crm", CrmStore.RequestsPath, idempotencyKey, JsonSerializer.SerializeToElement(request), "CR");
        crm.CreateFromRequest(idempotencyKey, request);
        return TypedResults.Ok(received);
    }

    private static ProblemHttpResult Problem(int status, string title, string detail) =>
        TypedResults.Problem(statusCode: status, title: title, detail: detail);
}
