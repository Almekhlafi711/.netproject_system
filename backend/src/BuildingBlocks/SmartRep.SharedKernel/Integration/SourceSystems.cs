namespace SmartRep.SharedKernel.Integration;

/// <summary>
/// مجالات نظام الـ ERP التي تتكامل معها المنصة (ADR-0004، ADR-0007). هي مجالات منطقية يخدمها في الإنتاج محوّل واحد لنظام
/// الـ ERP (Odoo، Onyx Pro...)، ونواة الـ ERP هي المصدر الإلزامي الوحيد للبيانات الأساسية. الاسم يُخزَّن في عمود
/// <c>SourceSystem</c> لكل سجل نسخة، ويُستخدم مفتاحاً لإعدادات الاتصال بكل مجال، فلا يُكتب نصاً حراً في أي مكان آخر.
/// </summary>
public static class SourceSystems
{
    /// <summary>الموارد البشرية: <b>اختيارية</b> وليست مصدراً إلزامياً لشيء (ADR-0007)؛ إثراء فقط إن وُجدت (مثل الرواتب الفعلية).</summary>
    public const string Hr = "hr";

    /// <summary>المحاسبة والإعدادات (نواة الـ ERP): ملف الشركة، والفروع بمراكز تكلفتها، والذمم، والقيود، والمصروفات الفعلية.</summary>
    public const string Accounting = "accounting";

    /// <summary>المخزون: الأصناف والمستودعات والأرصدة.</summary>
    public const string Inventory = "inventory";

    /// <summary>العملاء: العملاء والموزعون والوكلاء وشروطهم.</summary>
    public const string Crm = "crm";

    /// <summary>المبيعات: مندوبو المبيعات برموزهم، وقوائم الأسعار، والمبيعات غير الميدانية.</summary>
    public const string Sales = "sales";

    public static IReadOnlyList<string> All { get; } = [Hr, Accounting, Inventory, Crm, Sales];

    /// <summary>أطول اسم نظام مسموح (طول العمود في القاعدة).</summary>
    public const int MaxLength = 20;

    public static bool IsKnown(string? system) => system is not null && All.Contains(system, StringComparer.Ordinal);
}
