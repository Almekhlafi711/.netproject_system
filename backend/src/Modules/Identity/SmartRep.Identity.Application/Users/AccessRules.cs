using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Identity.Application.Abstractions;
using SmartRep.Identity.Domain;
using SmartRep.Identity.Domain.Salespersons;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Identity.Application.Users;

/// <summary>
/// قواعد إنشاء الحساب وتعديل وصوله المشتركة (الوحدة 2):
///  - D4: وحدات النطاق (الفرع، الفريق، المستودع) موجودة ونشطة وفي شركة المستخدم ومتسقة فيما بينها.
///  - D1: حساب مندوب المبيعات مربوط بمندوب الـ ERP (واحد لواحد)، ولا ربط لغير المناديب.
///  - D2: فرع المندوب هو فرعه في الـ ERP، فلا يُحدَّد من المنصة.
/// </summary>
public sealed class AccessRules(IIdentityDbContext db, IOrganizationDirectory organization, IInventoryDirectory inventory)
{
    /// <summary>الوحدات المحددة موجودة ونشطة وفي الشركة ومتسقة: الفريق في الفرع، والمستودع في الفرع.</summary>
    public async Task<Result> ValidateUnitsAsync(Guid companyId, Guid? branchId, Guid? teamId, Guid? warehouseId, CancellationToken cancellationToken)
    {
        if (branchId is { } b)
        {
            var branch = await organization.GetBranchAsync(b, cancellationToken);
            if (branch is null || branch.CompanyId != companyId || !branch.IsActive)
            {
                return Result.Failure(IdentityErrors.ScopeBranchInvalid);
            }
        }

        if (teamId is { } t)
        {
            var team = await organization.GetTeamAsync(t, cancellationToken);
            if (team is null || team.CompanyId != companyId || !team.IsActive || (branchId is not null && team.BranchId != branchId))
            {
                return Result.Failure(IdentityErrors.ScopeTeamInvalid);
            }
        }

        if (warehouseId is { } w)
        {
            var warehouse = (await inventory.GetWarehousesAsync(companyId, cancellationToken)).FirstOrDefault(x => x.Id == w);
            if (warehouse is null || (branchId is not null && warehouse.BranchId != branchId))
            {
                return Result.Failure(IdentityErrors.ScopeWarehouseInvalid);
            }
        }

        return Result.Success();
    }

    /// <summary>
    /// مندوب الـ ERP الذي سيُربط بحساب مندوب: المحدد في الطلب، أو المربوط بالحساب حالياً. يتحقق أنه في الشركة ونشط وغير
    /// مربوط بحساب آخر، وأن الفرع المطلوب (إن حُدد) هو فرعه في الـ ERP.
    /// </summary>
    public async Task<Result<Salesperson>> RepSalespersonAsync(
        Guid companyId, Guid? userId, Guid? salespersonId, Guid? requestedBranchId, CancellationToken cancellationToken)
    {
        var current = userId is { } id ? await db.Salespersons.FirstOrDefaultAsync(s => s.UserId == id, cancellationToken) : null;
        var target = salespersonId is { } sid
            ? await db.Salespersons.FirstOrDefaultAsync(s => s.Id == sid && s.CompanyId == companyId, cancellationToken)
            : current;
        if (salespersonId is not null && target is null)
        {
            return IdentityErrors.SalespersonNotFound;
        }

        if (target is null)
        {
            return IdentityErrors.SalespersonRequired;
        }

        if (!target.IsActive)
        {
            return IdentityErrors.SalespersonInactive(target.Code);
        }

        if (target.UserId is { } linked && linked != userId)
        {
            return IdentityErrors.SalespersonAlreadyLinked(target.Code);
        }

        if (requestedBranchId is not null && requestedBranchId != target.BranchId)
        {
            return IdentityErrors.RepBranchFollowsErp;
        }

        return target;
    }

    public static bool IsRep(IReadOnlyCollection<string> roles) => roles.Contains(Roles.SalesRep);
}
