using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Identity.Domain;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Identity.Application.Users;

/// <summary>
/// صحة وحدات نطاق المستخدم قبل إسناده (S5، F1.4): الوحدة المطلوبة لمستواه موجودة، والفرع موجود ونشط وفي شركة المسؤول،
/// والفريق والمستودع كذلك وتابعان لفرع المستخدم. فلا يُسند مستخدم لفرع موقوف أو لفريق من فرع آخر فيرى بيانات غير
/// بياناته أو لا يرى شيئاً. يقرأ الهيكل والمخزون عبر دليليهما لا جداولهما.
/// </summary>
public sealed class ScopeAssignment(IOrganizationDirectory organization, IInventoryDirectory inventory)
{
    public async Task<Result> ValidateAsync(
        Guid? companyId, ScopeLevel level, Guid? branchId, Guid? teamId, Guid? warehouseId, CancellationToken cancellationToken)
    {
        var required = AccessPolicyGuard.ValidateScope(level, branchId, teamId, warehouseId);
        if (required.IsFailure)
        {
            return required;
        }

        if (branchId is null)
        {
            return teamId is null && warehouseId is null ? Result.Success() : Result.Failure(IdentityErrors.ScopeUnitWithoutBranch);
        }

        var company = companyId ?? Guid.Empty;
        var branch = await organization.FindCompanyBranchAsync(company, branchId.Value, cancellationToken);
        if (branch is null)
        {
            return Result.Failure(IdentityErrors.ScopeBranchNotFound);
        }

        if (!branch.IsActive)
        {
            return Result.Failure(IdentityErrors.ScopeBranchInactive(branch.Name));
        }

        if (teamId is { } team
            && TeamProblem(await organization.FindCompanyTeamAsync(company, team, cancellationToken), branch.Id) is { } teamError)
        {
            return Result.Failure(teamError);
        }

        if (warehouseId is { } warehouse
            && WarehouseProblem(await inventory.FindCompanyWarehouseAsync(company, warehouse, cancellationToken), branch.Id) is { } warehouseError)
        {
            return Result.Failure(warehouseError);
        }

        return Result.Success();
    }

    private static Error? TeamProblem(DirectoryTeam? team, Guid branchId) => team switch
    {
        null => IdentityErrors.ScopeTeamNotFound,
        { IsActive: false } => IdentityErrors.ScopeTeamInactive(team.Name),
        _ when team.BranchId != branchId => IdentityErrors.ScopeTeamInOtherBranch(team.Name),
        _ => null,
    };

    private static Error? WarehouseProblem(DirectoryWarehouse? warehouse, Guid branchId) => warehouse switch
    {
        null => IdentityErrors.ScopeWarehouseNotFound,
        { IsActive: false } => IdentityErrors.ScopeWarehouseInactive(warehouse.Name),
        _ when warehouse.BranchId != branchId => IdentityErrors.ScopeWarehouseInOtherBranch(warehouse.Name),
        _ => null,
    };
}
