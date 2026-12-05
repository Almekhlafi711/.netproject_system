namespace SmartRep.Customers.Domain.Customers;

/// <summary>من أين جاء سجل العميل إلى المنصة (F3.14). يحدد من أين يُؤخذ تاريخ بدء تعامله.</summary>
public enum CustomerOrigin
{
    /// <summary>فُتح في المنصة من مستهدف معتمد. بدأ التعامل يوم اعتماده.</summary>
    Platform = 0,

    /// <summary>فتحته الشركة في الـ ERP بعد التحميل الأول. بدأ التعامل بتاريخ الـ ERP إن وُجد، وإلا يوم وصوله بالمزامنة.</summary>
    ErpIncremental = 1,

    /// <summary>كان عميلاً قبل وصول المنصة إلى الـ ERP. لا يُعرف بدء تعامله إلا من تاريخ موثوق في الـ ERP.</summary>
    BulkLoad = 2,
}
