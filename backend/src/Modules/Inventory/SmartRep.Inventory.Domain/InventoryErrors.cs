using SmartRep.SharedKernel.Results;

namespace SmartRep.Inventory.Domain;

/// <summary>أخطاء وحدة المخزون المتحرك (FR-13، BR-09).</summary>
public static class InventoryErrors
{
    public static readonly Error LocationNotFound = Error.NotFound("Inventory.LocationNotFound", "الموقع المخزني غير موجود أو خارج نطاق صلاحياتك.");

    public static readonly Error TransferNotFound = Error.NotFound("Inventory.TransferNotFound", "التحويل غير موجود أو خارج نطاق صلاحياتك.");

    public static readonly Error RequestNotFound = Error.NotFound("Inventory.RequestNotFound", "طلب المخزون غير موجود أو خارج نطاق صلاحياتك.");

    public static readonly Error CountNotFound = Error.NotFound("Inventory.CountNotFound", "الجرد غير موجود أو خارج نطاق صلاحياتك.");

    public static readonly Error UnknownProducts = Error.Validation("Inventory.UnknownProducts", "بعض الأصناف غير موجودة أو موقوفة.");

    public static Error InsufficientStock(string product, decimal available, decimal requested) => Error.BusinessRule(
        "Inventory.InsufficientStock", $"رصيد «{product}» في المصدر {available:0.##} فقط، والمطلوب {requested:0.##}.");

    public static readonly Error SameLocation = Error.Validation("Inventory.SameLocation", "المصدر والوجهة نفس الموقع.");

    public static readonly Error EmptyLines = Error.Validation("Inventory.EmptyLines", "أضف صنفاً واحداً على الأقل بكمية أكبر من صفر.");

    public static readonly Error DuplicateLines = Error.Validation("Inventory.DuplicateLines", "الصنف مكرر في المستند.");

    public static readonly Error InvalidStatus = Error.Conflict("Inventory.InvalidStatus", "لا يمكن تنفيذ العملية في حالة المستند الحالية.");

    public static readonly Error NegativeReceipt = Error.Validation("Inventory.NegativeReceipt", "الكمية المستلمة لا تكون سالبة.");

    public static readonly Error RecountBelowEntered = Error.BusinessRule(
        "Inventory.RecountBelowEntered", "إعادة العدّ لا تقل عما دخل الوجهة من هذا التحويل في الجولة السابقة.");

    public static readonly Error VarianceReasonRequired = Error.Validation(
        "Inventory.VarianceReasonRequired", "حدد سبب النقص لكل صنف ناقص: نقص في الصرف، أو تالف، أو مفقود.");

    public static Error VarianceSettlementFailed(string? reason) => Error.Conflict(
        "Inventory.VarianceSettlementFailed", $"تعذّر تنفيذ تسوية الفرق: {reason}. تُعاد من «إعادة التنفيذ» بعد زوال السبب.");

    public static readonly Error VarianceNotFound = Error.NotFound("Inventory.VarianceNotFound", "حالة الفرق غير موجودة أو خارج نطاق صلاحياتك.");

    public static readonly Error NotStatementParty = Error.Forbidden("Inventory.NotStatementParty", "الإفادة للطرف المطلوب رده وحده.");

    public static readonly Error VarianceParty = Error.BusinessRule("BR-02.PartyApproval", "لا يقرر المستخدم في واقعة هو طرف فيها.");

    public static Error VarianceUnknownCost(string product) => Error.BusinessRule(
        "Inventory.VarianceUnknownCost", $"تكلفة «{product}» لحظة الصرف غير معروفة، فلا تُثبت الزيادة حتى تُعرف.");

    public static Error OpenCountOnLocation(string product) => Error.Conflict(
        "Inventory.OpenCountOnLocation", $"على الوجهة جرد مفتوح يشمل «{product}»: يُحسم الجرد قبل إثبات الزيادة حتى لا تُثبت مرتين.");

    public static Error PendingTransferOverage(string product) => Error.Conflict(
        "Inventory.PendingTransferOverage", $"على «{product}» في هذا الموقع زيادة استلام معلّقة: تُسوّى قبل اعتماد الجرد حتى لا تُثبت مرتين.");

    public static readonly Error VarianceLocation = Error.Validation(
        "Inventory.VarianceLocation", "موقع «فروق التحويل» لا يُحوَّل منه أو إليه ولا يُجرد؛ تسجّل عليه حركات الفروق وحدها.");

    public static readonly Error NotReceiver = Error.Forbidden("Inventory.NotReceiver", "تأكيد الاستلام لمستلم الوجهة فقط (مندوب السيارة أو أمين المستودع).");

    public static readonly Error SelfApproval = Error.BusinessRule(
        "BR-02.SelfApproval", "لا يعتمد المستخدم فروق جرد أو استلام سجّلها بنفسه، ولا يعتمد المندوب تسوية فروق عهدته.");

    public static readonly Error ReasonRequired = Error.Validation("Inventory.ReasonRequired", "السبب مطلوب.");

    public static readonly Error NotYourVan = Error.Forbidden("Inventory.NotYourVan", "تطلب وتجرد سيارتك فقط.");

    public static readonly Error NoVan = Error.BusinessRule("Inventory.NoVan", "لا توجد سيارة (موقع مخزني) مسجلة لك. اطلب من أمين المستودع تعريفها.");

    public static readonly Error PendingCountExists = Error.Conflict("Inventory.PendingCount", "يوجد جرد لهذا الموقع بانتظار الاعتماد.");

    public static readonly Error DuplicateCode = Error.Conflict("Inventory.DuplicateCode", "رمز الموقع مستخدم مسبقاً.");

    public static readonly Error NoCompany = Error.Forbidden("Inventory.NoCompany", "حسابك غير مرتبط بشركة.");
}
