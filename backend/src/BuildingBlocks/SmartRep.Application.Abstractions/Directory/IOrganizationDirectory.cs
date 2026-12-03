namespace SmartRep.Application.Abstractions.Directory;

/// <summary>
/// فرع كما تحتاجه الوحدات الأخرى (للتحقق والعرض فقط). <see cref="IsActive"/> false = أوقفه الـ ERP: لا عمليات جديدة فيه،
/// ويبقى ظاهراً لعرض مستنداته السابقة واستكمال ما فُتح قبل إيقافه (ADR-0007، القرار D4).
/// </summary>
public sealed record DirectoryBranch(Guid Id, Guid CompanyId, string Code, string Name, bool IsActive);

/// <summary>منطقة بيعية كما تحتاجها الوحدات الأخرى.</summary>
public sealed record DirectoryTerritory(Guid Id, Guid BranchId, string Code, string Name);

/// <summary>فريق مبيعات كما تحتاجه شاشة توزيع المناديب: منطقته ومشرفه الحالي.</summary>
public sealed record DirectoryTeam(Guid Id, Guid CompanyId, Guid BranchId, string Code, string Name, Guid? TerritoryId, string? TerritoryName, Guid? SupervisorUserId, bool IsActive);

/// <summary>
/// دليل الهيكل التنظيمي: عقد بين الوحدات (مثل <see cref="IUserDirectory"/>).
/// وحدة العملاء تحتاج التأكد أن الفرع والمنطقة موجودان وضمن نطاق المستخدم، وتحتاج أسماءهما للعرض،
/// لكنها لا تقرأ جداول org مباشرة. وحدة الهيكل التنظيمي وحدها تنفّذ هذه الواجهة.
/// كل الاستعلامات تمر بنطاق بيانات المستخدم الحالي.
/// </summary>
public interface IOrganizationDirectory
{
    /// <summary>الفرع ضمن نطاق المستخدم، نشطاً كان أو موقوفاً (تتحقق الوحدة من <see cref="DirectoryBranch.IsActive"/> قبل أي عملية جديدة).</summary>
    Task<DirectoryBranch?> GetBranchAsync(Guid branchId, CancellationToken cancellationToken);

    /// <summary>
    /// رمز الفرع للترقيم الرسمي للمستندات: موقوفاً كان أو نشطاً، ودون مرشح النطاق (الرمز ليس بيانات تُخفى، والترقيم قد
    /// يجري في الخلفية). يرمي استثناءً إن لم يوجد الفرع، فلا يصدر مستند برقم بلا فرع.
    /// </summary>
    Task<string> GetBranchCodeAsync(Guid branchId, CancellationToken cancellationToken);

    Task<DirectoryTerritory?> GetTerritoryAsync(Guid territoryId, CancellationToken cancellationToken);

    /// <summary>أسماء مجموعة فروع ومناطق وفرق دفعة واحدة (لعرض القوائم بلا استعلام لكل صف).</summary>
    Task<IReadOnlyDictionary<Guid, string>> GetNamesAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>فروع الشركة وفرقها النشطة (أسماء فقط، لقوائم الاختيار في إدارة المستخدمين).</summary>
    Task<IReadOnlyList<DirectoryBranch>> GetCompanyBranchesAsync(Guid companyId, CancellationToken cancellationToken);

    /// <summary>الشركات (للمهام الليلية التي تعمل بلا مستخدم).</summary>
    Task<IReadOnlyList<Guid>> GetCompanyIdsAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<DirectoryTeam>> GetCompanyTeamsAsync(Guid companyId, CancellationToken cancellationToken);

    /// <summary>فرق فرع (ضمن نطاق المستخدم الحالي).</summary>
    Task<IReadOnlyList<DirectoryTeam>> GetTeamsAsync(Guid branchId, CancellationToken cancellationToken);

    Task<DirectoryTeam?> GetTeamAsync(Guid teamId, CancellationToken cancellationToken);

    /// <summary>
    /// فرع في الشركة، نشطاً كان أو موقوفاً، دون مرشح نطاق المستخدم الحالي: للتحقق من وحدة نطاق مستخدم يسنده مسؤول النظام
    /// (نطاقه إداري فلا يرى الفروع بالمرشح). null إن لم يوجد في هذه الشركة.
    /// </summary>
    Task<DirectoryBranch?> FindCompanyBranchAsync(Guid companyId, Guid branchId, CancellationToken cancellationToken);

    /// <summary>فريق في الشركة، نشطاً كان أو موقوفاً، دون مرشح النطاق (مثل <see cref="FindCompanyBranchAsync"/>).</summary>
    Task<DirectoryTeam?> FindCompanyTeamAsync(Guid companyId, Guid teamId, CancellationToken cancellationToken);
}
