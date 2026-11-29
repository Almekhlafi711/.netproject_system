namespace SmartRep.SharedKernel.Integration;

/// <summary>
/// أنظمة الشركة التي تتكامل معها المنصة (ADR-0004). الاسم يُخزَّن في عمود <c>SourceSystem</c> لكل سجل نسخة،
/// ويُستخدم مفتاحاً لإعدادات الاتصال بكل نظام، فلا يُكتب نصاً حراً في أي مكان آخر.
/// </summary>
public static class SourceSystems
{
    /// <summary>الموارد البشرية: الموظفون والفروع والرواتب.</summary>
    public const string Hr = "hr";

    /// <summary>المحاسبة: مراكز التكلفة والذمم والقيود والمصروفات الفعلية.</summary>
    public const string Accounting = "accounting";

    /// <summary>المخزون: الأصناف والمستودعات والأرصدة.</summary>
    public const string Inventory = "inventory";

    /// <summary>العملاء: العملاء والموزعون والوكلاء وشروطهم.</summary>
    public const string Crm = "crm";

    /// <summary>المبيعات: قوائم الأسعار والمبيعات غير الميدانية.</summary>
    public const string Sales = "sales";

    public static IReadOnlyList<string> All { get; } = [Hr, Accounting, Inventory, Crm, Sales];

    /// <summary>أطول اسم نظام مسموح (طول العمود في القاعدة).</summary>
    public const int MaxLength = 20;

    public static bool IsKnown(string? system) => system is not null && All.Contains(system, StringComparer.Ordinal);
}
