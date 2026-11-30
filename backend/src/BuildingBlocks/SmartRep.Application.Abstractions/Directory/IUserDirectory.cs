namespace SmartRep.Application.Abstractions.Directory;

/// <summary>
/// بيانات المستخدم العامة التي تحتاجها الوحدات الأخرى (بلا أي بيانات أمنية): أدواره وصلاحياته الفعلية (من أدواره)
/// ونطاق بياناته، فتختار الوحدات من تُشعره أو من يحق له القرار بالصلاحية لا باسم الدور.
/// </summary>
public sealed record DirectoryUser(
    Guid Id,
    string FullName,
    IReadOnlyList<string> Roles,
    Guid? BranchId,
    Guid? TeamId,
    bool IsActive,
    Security.ScopeLevel ScopeLevel,
    IReadOnlyList<string> Permissions)
{
    public bool Has(string permission) => Permissions.Contains(permission);

    /// <summary>هل يغطي نطاق بيانات المستخدم سجلاً في هذا الفرع/الفريق/للمندوب؟</summary>
    public bool Covers(Guid branchId, Guid? teamId, Guid repId) => ScopeLevel switch
    {
        Security.ScopeLevel.Company => true,
        Security.ScopeLevel.Branch or Security.ScopeLevel.Warehouse => BranchId == branchId,
        Security.ScopeLevel.Team => teamId is not null && TeamId == teamId,
        Security.ScopeLevel.Own => Id == repId,
        _ => false,
    };
}

/// <summary>
/// دليل المستخدمين: «عقد» بين الوحدات (Module Contract).
///
/// وحدة المراسلات تحتاج أسماء المستخدمين، لكنها لا يجوز أن تقرأ جداول وحدة الهوية مباشرة
/// (اختبارات المعمارية تمنع ذلك). الحل: الواجهة هنا في الطبقة المشتركة، ووحدة الهوية وحدها تنفّذها.
/// لو فُصلت الهوية لاحقاً إلى خدمة مستقلة، يتغير التنفيذ فقط إلى استدعاء HTTP دون لمس المراسلات.
/// </summary>
public interface IUserDirectory
{
    /// <summary>كل المستخدمين النشطين في شركة.</summary>
    Task<IReadOnlyList<DirectoryUser>> GetCompanyUsersAsync(Guid companyId, CancellationToken cancellationToken);

    Task<IReadOnlyList<DirectoryUser>> GetUsersAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken);

    /// <summary>الأعضاء النشطون في فرق محددة (لقوائم الفرق: المشرف وعدد المناديب)، دون تحميل كل مستخدمي الشركة.</summary>
    Task<IReadOnlyList<DirectoryUser>> GetTeamMembersAsync(IReadOnlyCollection<Guid> teamIds, CancellationToken cancellationToken);
}
