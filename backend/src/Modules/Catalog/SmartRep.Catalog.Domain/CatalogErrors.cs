using SmartRep.SharedKernel.Results;

namespace SmartRep.Catalog.Domain;

/// <summary>أخطاء وحدة المنتجات والأسعار (FR-04). الرمز ثابت، والرسالة عربية تُعرض كما هي.</summary>
public static class CatalogErrors
{
    public static readonly Error ProductNotFound =
        Error.NotFound("Catalog.ProductNotFound", "الصنف غير موجود.");

    public static readonly Error PriceListNotFound =
        Error.NotFound("Catalog.PriceListNotFound", "قائمة الأسعار غير موجودة.");

    public static readonly Error DiscountNotFound =
        Error.NotFound("Catalog.DiscountNotFound", "قاعدة الخصم غير موجودة.");

    public static Error DuplicateCode(string code) =>
        Error.Conflict("Catalog.DuplicateCode", $"الرمز «{code}» مستخدم مسبقاً.");

    public static readonly Error InvalidValidity = Error.Validation(
        "Catalog.InvalidValidity", "تاريخ نهاية السريان يجب أن يكون بعد تاريخ بدايته.");

    public static readonly Error InvalidMinPrice = Error.BusinessRule(
        "BR-05.InvalidMinPrice", "السعر والحد الأدنى يجب أن يكونا أكبر من صفر، والحد الأدنى لا يتجاوز سعر البيع.");

    public static readonly Error DuplicateProductInList = Error.Validation(
        "Catalog.DuplicateProductInList", "الصنف مكرر في القائمة.");

    public static readonly Error UnknownProducts = Error.Validation(
        "Catalog.UnknownProducts", "بعض الأصناف غير موجودة أو موقوفة.");

    public static readonly Error CannotDeactivateDefault = Error.BusinessRule(
        "Catalog.CannotDeactivateDefault", "لا يمكن إيقاف القائمة الافتراضية. عيّن قائمة أخرى افتراضية أولاً.");

    public static readonly Error DiscountTargetMissing = Error.Validation(
        "Catalog.DiscountTargetMissing", "حدد الفئة أو الصنف الذي تنطبق عليه قاعدة الخصم.");

    public static readonly Error NoCompany = Error.Forbidden(
        "Catalog.NoCompany", "حسابك غير مرتبط بشركة.");
}
