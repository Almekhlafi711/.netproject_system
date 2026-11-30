using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Identity.Application.Users;

/// <summary>فهرس الصلاحيات بأسمائها العربية لبناء شاشة الأدوار.</summary>
public sealed record GetPermissionCatalogQuery : IQuery<IReadOnlyList<PermissionDefinition>>;

internal sealed class GetPermissionCatalogHandler : IQueryHandler<GetPermissionCatalogQuery, IReadOnlyList<PermissionDefinition>>
{
    public Task<Result<IReadOnlyList<PermissionDefinition>>> Handle(GetPermissionCatalogQuery query, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Success(Permissions.All));
}
