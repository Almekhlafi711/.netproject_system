using SmartRep.SharedKernel.Results;

namespace SmartRep.Customers.Domain;

/// <summary>أخطاء وحدة العملاء. ما يخص قاعدة عمل يبدأ رمزه برقمها من الوثيقة.</summary>
public static class CustomersErrors
{
    public static readonly Error CustomerNotFound =
        Error.NotFound("Customers.NotFound", "العميل غير موجود أو خارج نطاق صلاحياتك.");

    public static readonly Error ProspectNotFound =
        Error.NotFound("Customers.ProspectNotFound", "العميل المستهدف غير موجود أو خارج نطاق صلاحياتك.");

    public static readonly Error PartnerNotFound =
        Error.NotFound("Customers.PartnerNotFound", "الموزع أو الوكيل غير موجود أو خارج نطاق صلاحياتك.");

    public static readonly Error BranchNotFound =
        Error.NotFound("Customers.BranchNotFound", "الفرع غير موجود أو خارج نطاق صلاحياتك.");

    public static readonly Error TerritoryNotInBranch = Error.BusinessRule(
        "Customers.TerritoryNotInBranch", "المنطقة البيعية المختارة لا تتبع فرع العميل.");

    public static readonly Error PriceListNotFound =
        Error.NotFound("Customers.PriceListNotFound", "قائمة الأسعار غير موجودة أو موقوفة.");

    public static readonly Error RepNotFound = Error.BusinessRule(
        "Customers.RepNotFound", "المندوب غير موجود، أو ليس مندوب مبيعات نشطاً في فرع العميل.");

    public static readonly Error AlreadyAssignedToRep = Error.Conflict(
        "BR-04.AlreadyAssigned", "العميل مسند لهذا المندوب حالياً.");

    public static readonly Error AssignmentOverlap = Error.BusinessRule(
        "BR-04.Overlap",
        "تاريخ السريان يتداخل مع إسناد سابق. العميل لا يُسند إلا لمندوب واحد في الفترة الواحدة، والفترات السابقة لا تُعدَّل.");

    public static readonly Error FutureAssignment = Error.Validation(
        "Customers.FutureAssignment", "تاريخ السريان لا يكون في المستقبل.");

    public static readonly Error CustomerSinceInFuture = Error.Validation(
        "Customers.CustomerSinceInFuture", "تاريخ بدء التعامل لا يكون في المستقبل.");

    public static readonly Error CustomerSinceKnown = Error.Conflict(
        "Customers.CustomerSinceKnown", "تاريخ بدء التعامل مع هذا العميل معروف، ولا يُغيَّر.");

    public static readonly Error SelfReview = Error.BusinessRule(
        "BR-02.SelfReview", "لا يمكنك مراجعة عميل مستهدف رفعته بنفسك. يراجعه مشرف أو مدير آخر.");

    public static readonly Error ProspectAlreadyReviewed = Error.Conflict(
        "Customers.ProspectAlreadyReviewed", "تمت مراجعة هذا العميل المستهدف مسبقاً.");

    public static readonly Error RejectReasonRequired = Error.Validation(
        "Customers.RejectReasonRequired", "سبب الرفض مطلوب.");

    public static readonly Error IncompleteLocation = Error.Validation(
        "Customers.IncompleteLocation", "أدخل خطي العرض والطول معاً.");

    public static readonly Error CreditHoldReasonRequired = Error.Validation(
        "Customers.CreditHoldReasonRequired", "سبب إيقاف البيع الآجل مطلوب.");

    // ما يرد من الـ ERP ولا يُطبَّق: يُسجَّل في أخطاء المزامنة بسببه، ويُعاد في التشغيل التالي

    public static Error InvalidCode(string code) => Error.Validation(
        "Customers.InvalidCode", $"رمز العميل «{code}» غير صالح: حروف لاتينية وأرقام وشرطة، حتى 20.");

    public static Error InvalidSourceData(string what) => Error.Validation(
        "Customers.InvalidSourceData", $"بيانات غير صالحة من الـ ERP: {what}.");

    public static Error LinkedElsewhere(string code) => Error.Conflict(
        "Customers.LinkedElsewhere", $"العميل «{code}» مربوط بسجل آخر في الـ ERP.");

    public static Error UnknownBranch(string customerCode, string branchCode) => Error.Validation(
        "Customers.UnknownBranch", $"فرع العميل «{customerCode}» برمز «{branchCode}» لا يقابل فرعاً نشطاً عندنا.");

    public static Error UnknownPriceList(string customerCode, string priceListCode) => Error.Validation(
        "Customers.UnknownPriceList", $"قائمة أسعار العميل «{customerCode}» برمز «{priceListCode}» لم تصل من مجال المبيعات.");

    public static readonly Error InvalidTiers = Error.Validation(
        "Customers.InvalidTiers", "شرائح الحوافز يجب أن تكون بكميات مختلفة تصاعدية ونسب بين 0 و30%.");

    public static readonly Error NoCompany = Error.Forbidden(
        "Customers.NoCompany", "حسابك غير مرتبط بشركة.");
}
