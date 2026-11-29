using SmartRep.SharedKernel.Results;

namespace SmartRep.Distribution.Domain;

/// <summary>أخطاء قناة الموزعين والوكلاء (FR-15).</summary>
public static class DistributionErrors
{
    public static readonly Error PartnerNotFound = Error.NotFound("Dist.PartnerNotFound", "الموزع أو الوكيل غير موجود أو خارج نطاق صلاحياتك.");

    public static readonly Error PartnerInactive = Error.BusinessRule("Dist.PartnerInactive", "الشريك موقوف أو انتهى عقده؛ لا تُسجَّل له عمليات جديدة.");

    public static readonly Error NoWarehouse = Error.BusinessRule("Dist.NoWarehouse", "لا يوجد مستودع نشط في فرع الشريك تُصرف منه الطلبية.");

    public static readonly Error EmptyLines = Error.Validation("Dist.EmptyLines", "أضف صنفاً واحداً على الأقل بكمية موجبة.");

    public static readonly Error DuplicateLines = Error.Validation("Dist.DuplicateLines", "الصنف مكرر في الطلبية؛ اجمع كميته في سطر واحد.");

    public static readonly Error UnknownProducts = Error.Validation("Dist.UnknownProducts", "بعض الأصناف غير موجودة في قائمة الأسعار السارية.");

    public static Error InsufficientStock(string product, decimal available) => Error.BusinessRule(
        "BR-05.InsufficientStock", $"رصيد المستودع من «{product}» ({available:N0}) لا يكفي للطلبية.");

    public static readonly Error OrderNotFound = Error.NotFound("Dist.OrderNotFound", "الطلبية غير موجودة أو خارج نطاق صلاحياتك.");

    public static readonly Error OrderNotPending = Error.BusinessRule("Dist.OrderNotPending", "الطلبية ليست بانتظار الاعتماد.");

    public static readonly Error OrderNotPosted = Error.BusinessRule("Dist.OrderNotPosted", "العملية تتطلب طلبية مرحّلة.");

    public static readonly Error InvalidAmount = Error.Validation("Dist.InvalidAmount", "المبلغ يجب أن يكون أكبر من صفر.");

    public static readonly Error AllocationMismatch = Error.BusinessRule("BR-08.AllocationMismatch", "مجموع توزيع السند يجب أن يساوي مبلغه بالضبط.");

    public static readonly Error AllocationForeignOrder = Error.BusinessRule("BR-08.AllocationForeignOrder", "التوزيع على طلبية لا تخص الشريك أو غير مرحّلة.");

    public static readonly Error AllocationExceedsOrder = Error.BusinessRule("BR-08.AllocationExceedsOrder", "المبلغ الموزَّع يتجاوز رصيد الطلبية.");

    public static readonly Error NothingToAllocate = Error.BusinessRule("BR-08.NothingToAllocate", "لا طلبيات مفتوحة للشريك يوزَّع عليها المبلغ، أو المبلغ يتجاوز مجموع أرصدتها.");

    public static readonly Error ReturnExceedsShipped = Error.BusinessRule("Dist.ReturnExceedsShipped", "الكمية المرتجعة تتجاوز ما صُرف للشريك في الطلبية بعد المرتجعات السابقة.");

    public static readonly Error ReasonRequired = Error.Validation("Dist.ReasonRequired", "سبب المرتجع مطلوب.");

    public static readonly Error ShipmentNeedsOrders = Error.Validation("Dist.ShipmentNeedsOrders", "حدد طلبية مرحّلة واحدة على الأقل للشحنة، كلها لنفس الشريك.");

    public static readonly Error InvalidPeriod = Error.Validation("Dist.InvalidPeriod", "تاريخ نهاية الحملة يجب ألا يسبق بدايتها، ومدتها لا تتجاوز سنة.");
}
