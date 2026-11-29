using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Planning.Domain;
using SmartRep.Planning.Domain.RoutePlans;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Planning.Application.Shared;

/// <summary>مندوب صالح للتخطيط: معرّفه واسمه وفرعه وفريقه.</summary>
public sealed record PlannableRep(Guid Id, string Name, Guid CompanyId, Guid BranchId, Guid? TeamId);

/// <summary>
/// من يجوز التخطيط له: مندوب مبيعات نشط ضمن نطاق المستخدم الحالي
/// (المشرف لفريقه، مدير المبيعات لفرعه، الإدارة للشركة). يمر عبر دليل المستخدمين لا جداول الهوية.
/// </summary>
public sealed class PlanningAccess(IUserDirectory users, ICurrentUser currentUser)
{
    public Person Me => new(currentUser.UserId, currentUser.FullName ?? currentUser.UserName ?? "—");

    public async Task<Result<PlannableRep>> FindRepAsync(Guid repId, CancellationToken cancellationToken)
    {
        var scope = currentUser.Scope;
        if (scope.CompanyId is not { } companyId)
        {
            return PlanningErrors.NoCompany;
        }

        var found = await users.GetUsersAsync([repId], cancellationToken);
        var rep = found.Count > 0 ? found[0] : null;
        if (rep is null || !rep.IsActive || !rep.Roles.Contains(Roles.SalesRep) || rep.BranchId is not { } branchId || !InScope(rep, scope))
        {
            return PlanningErrors.RepNotFound;
        }

        return new PlannableRep(rep.Id, rep.FullName, companyId, branchId, rep.TeamId);
    }

    /// <summary>كل المناديب النشطين ضمن نطاق المستخدم (للوحة المتابعة).</summary>
    public async Task<IReadOnlyList<DirectoryUser>> RepsInScopeAsync(CancellationToken cancellationToken)
    {
        var scope = currentUser.Scope;
        if (scope.CompanyId is not { } companyId)
        {
            return [];
        }

        return (await users.GetCompanyUsersAsync(companyId, cancellationToken))
            .Where(u => u.IsActive && u.Roles.Contains(Roles.SalesRep) && InScope(u, scope))
            .OrderBy(u => u.FullName)
            .ToList();
    }

    private static bool InScope(DirectoryUser rep, DataScope scope) => scope.Level switch
    {
        ScopeLevel.Company => true,
        ScopeLevel.Branch => rep.BranchId == scope.BranchId,
        ScopeLevel.Team => rep.TeamId == scope.TeamId,
        ScopeLevel.Own => rep.Id == scope.UserId,
        _ => false,
    };
}
