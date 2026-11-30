using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Identity.Application.Abstractions;
using SmartRep.Identity.Domain.Access;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Identity.Application.Access;

/// <summary>سجل الصلاحيات الإضافية في الشركة، بالموظف أو بالحالة (Active / Expired / Revoked).</summary>
public sealed record GetPermissionGrantsQuery(PageRequest Page, Guid? UserId, string? Status) : IQuery<PagedResult<PermissionGrantItem>>;

internal sealed class GetPermissionGrantsValidator : AbstractValidator<GetPermissionGrantsQuery>
{
    public GetPermissionGrantsValidator() =>
        RuleFor(q => q.Status)
            .Must(s => s is null || Enum.TryParse<PermissionGrantStatus>(s, ignoreCase: true, out _))
            .WithMessage("الحالة إحدى: Active أو Expired أو Revoked.");
}

internal sealed class GetPermissionGrantsHandler(IIdentityDbContext db, ICurrentUser currentUser, TimeProvider timeProvider)
    : IQueryHandler<GetPermissionGrantsQuery, PagedResult<PermissionGrantItem>>
{
    public async Task<Result<PagedResult<PermissionGrantItem>>> Handle(GetPermissionGrantsQuery query, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var companyId = currentUser.Scope.CompanyId;
        var grants = db.PermissionGrants.AsNoTracking().Where(g => g.CompanyId == companyId && companyId != null);

        if (query.UserId is { } userId)
        {
            grants = grants.Where(g => g.UserId == userId);
        }

        // الحالة كما هي الآن: السارية المتجاوزة لمدتها منتهية ولو لم تسجلها المهمة الدورية بعد
        grants = Enum.TryParse<PermissionGrantStatus>(query.Status, ignoreCase: true, out var status) ? status switch
        {
            PermissionGrantStatus.Active => grants.Where(g =>
                g.Status == PermissionGrantStatus.Active && (g.ExpiresAtUtc == null || g.ExpiresAtUtc > now)),
            PermissionGrantStatus.Expired => grants.Where(g =>
                g.Status == PermissionGrantStatus.Expired || (g.Status == PermissionGrantStatus.Active && g.ExpiresAtUtc <= now)),
            _ => grants.Where(g => g.Status == status),
        } : grants;

        var total = await grants.CountAsync(cancellationToken);
        var page = grants.OrderByDescending(g => g.GrantedAtUtc).ThenBy(g => g.Id).Skip(query.Page.Skip).Take(query.Page.SafePageSize);
        var items = await PermissionGrantList.ProjectAsync(db, page, now, cancellationToken);
        return new PagedResult<PermissionGrantItem>(items, query.Page.SafePage, query.Page.SafePageSize, total);
    }
}

internal static class PermissionGrantList
{
    public static async Task<IReadOnlyList<PermissionGrantItem>> ProjectAsync(
        IIdentityDbContext db, IQueryable<PermissionGrant> grants, DateTime nowUtc, CancellationToken cancellationToken)
    {
        var rows = await grants
            .Join(db.Users, g => g.UserId, u => u.Id, (g, u) => new { Grant = g, u.UserName, u.FullName })
            .ToListAsync(cancellationToken);

        return
        [
            .. rows
                .OrderByDescending(r => r.Grant.GrantedAtUtc)
                .Select(r => new PermissionGrantItem(
                    r.Grant.Id, r.Grant.UserId, r.UserName!, r.FullName, r.Grant.Permission, PermissionNames.Of(r.Grant.Permission),
                    r.Grant.Reason, r.Grant.GrantedById, r.Grant.GrantedByName, r.Grant.GrantedAtUtc, r.Grant.ExpiresAtUtc,
                    r.Grant.StatusAt(nowUtc).ToString(), r.Grant.Status == PermissionGrantStatus.Active && r.Grant.ExpiresAtUtc <= nowUtc
                        ? r.Grant.ExpiresAtUtc
                        : r.Grant.EndedAtUtc,
                    r.Grant.RevokedByName, r.Grant.RevokeReason)),
        ];
    }
}
