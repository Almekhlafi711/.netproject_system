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

    public static readonly Error InvalidValidity = Error.Validation(
        "Catalog.InvalidValidity", "تاريخ نهاية السريان يجب أن يكون بعد تاريخ بدايته.");

    public static readonly Error InvalidMinPrice = Error.BusinessRule(
        "BR-05.InvalidMinPrice", "الحد الأدنى يجب أن يكون أكبر من صفر ولا يتجاوز سعر البيع.");

    public static readonly Error ProductNotInList = Error.Validation(
        "Catalog.ProductNotInList", "بعض الأصناف ليست في هذه القائمة.");

    public static readonly Error DuplicateProductInList = Error.Validation(
        "Catalog.DuplicateProductInList", "الصنف مكرر في القائمة.");

    public static readonly Error DiscountTargetMissing = Error.Validation(
        "Catalog.DiscountTargetMissing", "حدد الفئة أو الصنف الذي تنطبق عليه قاعدة الخصم.");

    public static readonly Error NoCompany = Error.Forbidden(
        "Catalog.NoCompany", "حسابك غير مرتبط بشركة.");

    // ما يرد من الـ ERP ولا يُطبَّق: يُسجَّل في أخطاء المزامنة بسببه، ويُعاد في التشغيل التالي

    public static Error InvalidCode(string code) => Error.Validation(
        "Catalog.InvalidCode", $"الرمز «{code}» غير صالح: حروف لاتينية وأرقام وشرطة فقط.");

    public static Error InvalidSourceData(string what) => Error.Validation(
        "Catalog.InvalidSourceData", $"بيانات غير صالحة من الـ ERP: {what}.");

    public static Error LinkedElsewhere(string code) => Error.Conflict(
        "Catalog.LinkedElsewhere", $"«{code}» مربوط بسجل آخر في الـ ERP.");

    public static Error CodeTaken(string code) => Error.Conflict(
        "Catalog.CodeTaken", $"الرمز «{code}» لسجل آخر مربوط بالـ ERP.");

    public static Error UnknownProductsInList(string listCode, IEnumerable<string> productCodes) => Error.Validation(
        "Catalog.UnknownProductsInList",
        $"قائمة الأسعار «{listCode}» فيها أصناف لم تصل من مجال المخزون: {string.Join("، ", productCodes)}.");
}
