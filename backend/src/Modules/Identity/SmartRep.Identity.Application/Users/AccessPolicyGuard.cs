using SmartRep.Application.Abstractions.Security;
using SmartRep.Identity.Domain;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Identity.Application.Users;

/// <summary>
/// حارس فصل المهام (Segregation of Duties). يُستدعى قبل أي منح لأدوار أو صلاحيات،
/// ويطبق قاعدتين من الوثيقة:
///  - BR-03: مسؤول النظام ومسؤول التقنية لا يملكان أي صلاحية تجارية.
///  - FR-35: لا تجتمع صلاحيتان متعارضتان لدى نفس المستخدم (مثل التنفيذ والاعتماد لنفس العملية).
/// </summary>
internal static class AccessPolicyGuard
{
    public static Result Validate(IReadOnlyCollection<string> roleNames, IReadOnlyCollection<string> permissions)
    {
        var hasAdminRole = roleNames.Any(Roles.NonCommercial.Contains);
        var hasCommercialRole = roleNames.Any(r => !Roles.NonCommercial.Contains(r));

        if (hasAdminRole && (hasCommercialRole || permissions.Any(Permissions.IsCommercial)))
        {
            return Result.Failure(IdentityErrors.CommercialPermissionForAdmin);
        }

        var set = permissions.ToHashSet(StringComparer.Ordinal);
        foreach (var (first, second) in Permissions.ConflictingPairs)
        {
            if (set.Contains(first) && set.Contains(second))
            {
                return Result.Failure(IdentityErrors.ConflictingPermissions(first, second));
            }
        }

        return Result.Success();
    }

    /// <summary>
    /// يتحقق من اكتمال بيانات النطاق: مستوى «فرع» يحتاج فرعاً، و«فريق» يحتاج فريقاً... إلخ،
    /// حتى لا يُنشأ مستخدم بنطاق ناقص فيرى بيانات أكثر أو أقل مما يجب.
    /// </summary>
    public static Result ValidateScope(ScopeLevel level, Guid? branchId, Guid? teamId, Guid? warehouseId) => level switch
    {
        ScopeLevel.Branch when branchId is null => Result.Failure(IdentityErrors.ScopeRequiresUnit),
        ScopeLevel.Team when branchId is null || teamId is null => Result.Failure(IdentityErrors.ScopeRequiresUnit),
        ScopeLevel.Own when branchId is null || teamId is null => Result.Failure(IdentityErrors.ScopeRequiresUnit),
        ScopeLevel.Warehouse when branchId is null || warehouseId is null => Result.Failure(IdentityErrors.ScopeRequiresUnit),
        _ => Result.Success(),
    };
}
