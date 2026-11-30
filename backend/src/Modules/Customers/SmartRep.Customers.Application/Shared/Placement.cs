using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Customers.Domain;
using SmartRep.Customers.Domain.Customers;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Customers.Application.Shared;

/// <summary>
/// التحقق من «مكان» السجل في الهيكل التنظيمي: الفرع ضمن نطاق المستخدم، والمنطقة تتبع الفرع نفسه.
/// يمر عبر عقد <see cref="IOrganizationDirectory"/> لا عبر جداول وحدة الهيكل.
/// </summary>
public sealed class Placement(IOrganizationDirectory organization, ICurrentUser currentUser)
{
    public async Task<Result<DirectoryBranch>> ResolveAsync(Guid? branchId, Guid? territoryId, CancellationToken cancellationToken)
    {
        // من لم يحدد فرعاً يُستخدم فرعه هو (المندوب والمشرف يعملان في فرع واحد)
        var id = branchId ?? currentUser.Scope.BranchId;
        if (id is null)
        {
            return CustomersErrors.BranchNotFound;
        }

        var branch = await organization.GetBranchAsync(id.Value, cancellationToken);
        if (branch is null || branch.CompanyId != currentUser.Scope.CompanyId || !branch.IsActive)
        {
            return CustomersErrors.BranchNotFound;
        }

        if (territoryId is { } tid)
        {
            var territory = await organization.GetTerritoryAsync(tid, cancellationToken);
            if (territory is null || territory.BranchId != branch.Id)
            {
                return CustomersErrors.TerritoryNotInBranch;
            }
        }

        return branch;
    }
}

/// <summary>البحث عن مندوب مبيعات نشط في فرع محدد عبر دليل المستخدمين.</summary>
public sealed class RepLookup(IUserDirectory users)
{
    public async Task<Result<RepInfo>> FindAsync(Guid repId, Guid branchId, CancellationToken cancellationToken)
    {
        var found = await users.GetUsersAsync([repId], cancellationToken);
        var rep = found.Count > 0 ? found[0] : null;
        if (rep is null || !rep.IsActive || !rep.Roles.Contains(Roles.SalesRep) || rep.BranchId != branchId)
        {
            return CustomersErrors.RepNotFound;
        }

        return new RepInfo(rep.Id, rep.FullName, rep.TeamId);
    }
}

internal static class Actor
{
    public static string NameOf(ICurrentUser user) => user.FullName ?? user.UserName ?? "—";
}
