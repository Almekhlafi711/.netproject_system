namespace SmartRep.Governance.Domain.Approvals;

/// <summary>
/// مستويات الاعتماد الثلاثة (UC-21): المشرف الميداني لفريقه، ثم مدير المبيعات لفرعه، ثم الإدارة العليا
/// (المدير المالي أو المدير العام) للشركة. المستوى المطلوب يحدده مبلغ الطلب وفق حدود السياسات (FR-40).
/// </summary>
public static class ApprovalLevels
{
    public const int Supervisor = 1;
    public const int SalesManager = 2;
    public const int Executive = 3;

    public static string Name(int level) => level switch
    {
        Supervisor => "المشرف الميداني",
        SalesManager => "مدير المبيعات",
        _ => "الإدارة العليا",
    };

    /// <summary>المستوى بحسب المبلغ: حتى الحد الأول للمشرف، وحتى الثاني لمدير المبيعات، وما فوقه للإدارة.</summary>
    public static int ForAmount(decimal amount, decimal level1Max, decimal level2Max) =>
        amount <= level1Max ? Supervisor : amount <= level2Max ? SalesManager : Executive;
}

/// <summary>من يقرر: المستخدم ومستواه الأعلى بين أدواره.</summary>
public sealed record Approver(Guid Id, string Name, int Level);
