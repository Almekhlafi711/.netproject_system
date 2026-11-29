using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Events;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Organization.Application.Abstractions;
using SmartRep.Organization.Domain;
using SmartRep.Organization.Domain.Teams;
using SmartRep.SharedKernel.Contracts;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Organization.Application.Teams;

// فرق المبيعات (FR-01): إنشاؤها وتعديلها وإيقافها. توزيع الأعضاء وتكليف المشرفين في شاشة توزيع الفرق (وحدة الهوية).

public sealed record TeamResponse(
    Guid Id, Guid BranchId, string BranchName, Guid? TerritoryId, string? TerritoryName, string Code, string Name,
    Guid? SupervisorUserId, string? SupervisorName, int RepsCount, bool IsActive);

public sealed record CreateTeamCommand(Guid BranchId, Guid? TerritoryId, string Code, string Name) : ICommand<Guid>;

internal sealed class CreateTeamValidator : AbstractValidator<CreateTeamCommand>
{
    public CreateTeamValidator()
    {
        RuleFor(c => c.BranchId).NotEmpty().WithMessage("الفرع مطلوب.");
        RuleFor(c => c.Code).NotEmpty().WithMessage("رمز الفريق مطلوب.")
            .MaximumLength(CodeFormat.MaxLength)
            .Matches("^[A-Za-z0-9-]+$").WithMessage("رمز الفريق يقبل الحروف اللاتينية والأرقام والشرطة فقط.");
        RuleFor(c => c.Name).NotEmpty().WithMessage("اسم الفريق مطلوب.").MaximumLength(150);
    }
}

internal sealed class CreateTeamHandler(IOrganizationDbContext db) : ICommandHandler<CreateTeamCommand, Guid>
{
    public async Task<Result<Guid>> Handle(CreateTeamCommand command, CancellationToken cancellationToken)
    {
        var companyId = await db.Branches
            .Where(b => b.Id == command.BranchId && b.IsActive)
            .Select(b => (Guid?)b.CompanyId)
            .FirstOrDefaultAsync(cancellationToken);
        if (companyId is null)
        {
            return OrganizationErrors.BranchNotFound;
        }

        // المنطقة (إن حُددت) يجب أن تتبع نفس الفرع، وإلا تختلط المسؤوليات بين الفروع
        if (command.TerritoryId is { } territoryId)
        {
            var territory = await db.Territories.AsNoTracking()
                .FirstOrDefaultAsync(t => t.Id == territoryId, cancellationToken);
            if (territory is null)
            {
                return OrganizationErrors.TerritoryNotFound;
            }

            if (territory.BranchId != command.BranchId)
            {
                return OrganizationErrors.TerritoryNotInBranch;
            }
        }

        var code = CodeFormat.Normalize(command.Code);
        if (await db.Teams.IgnoreQueryFilters([QueryFilters.DataScope])
                .AnyAsync(t => t.BranchId == command.BranchId && t.Code == code, cancellationToken))
        {
            return OrganizationErrors.DuplicateCode("فريق", code);
        }

        var team = Team.Create(companyId.Value, command.BranchId, command.TerritoryId, command.Code, command.Name);
        db.Teams.Add(team);
        await db.SaveChangesAsync(cancellationToken);
        return team.Id;
    }
}

public sealed record UpdateTeamCommand(Guid Id, string Name, Guid? TerritoryId) : ICommand;

internal sealed class UpdateTeamValidator : AbstractValidator<UpdateTeamCommand>
{
    public UpdateTeamValidator() => RuleFor(c => c.Name).NotEmpty().WithMessage("اسم الفريق مطلوب.").MaximumLength(150);
}

internal sealed class UpdateTeamHandler(IOrganizationDbContext db) : ICommandHandler<UpdateTeamCommand>
{
    public async Task<Result> Handle(UpdateTeamCommand command, CancellationToken cancellationToken)
    {
        var team = await db.Teams.FirstOrDefaultAsync(t => t.Id == command.Id, cancellationToken);
        if (team is null)
        {
            return Result.Failure(OrganizationErrors.TeamNotFound);
        }

        if (command.TerritoryId is { } territoryId
            && !await db.Territories.AnyAsync(t => t.Id == territoryId && t.BranchId == team.BranchId && t.IsActive, cancellationToken))
        {
            return Result.Failure(OrganizationErrors.TerritoryNotInBranch);
        }

        team.Update(command.Name, command.TerritoryId);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

public sealed record DeactivateTeamCommand(Guid Id) : ICommand;

/// <summary>إيقاف فريق فارغ فقط: الفريق نطاق بيانات، وإيقافه وفيه أعضاء يتركهم بلا مشرف ولا نطاق.</summary>
internal sealed class DeactivateTeamHandler(IOrganizationDbContext db, IUserDirectory users, ICurrentUser user) : ICommandHandler<DeactivateTeamCommand>
{
    public async Task<Result> Handle(DeactivateTeamCommand command, CancellationToken cancellationToken)
    {
        var team = await db.Teams.FirstOrDefaultAsync(t => t.Id == command.Id, cancellationToken);
        if (team is null)
        {
            return Result.Failure(OrganizationErrors.TeamNotFound);
        }

        if (!team.IsActive)
        {
            return Result.Failure(OrganizationErrors.AlreadyInactive);
        }

        var members = (await users.GetCompanyUsersAsync(user.Scope.CompanyId!.Value, cancellationToken)).Count(u => u.TeamId == team.Id);
        if (members > 0)
        {
            return Result.Failure(OrganizationErrors.TeamHasMembers(members));
        }

        team.Deactivate();
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

/// <summary>
/// انعكاس تكليف المشرف (حدث من وحدة الهوية): يحدّث «مشرف الفريق» في الهيكل. متساوي الأثر:
/// الإعفاء لا يمسح إلا إن كان المُعفى هو المسجل، فلا يهم ترتيب وصول حدثي الإعفاء والتكليف.
/// </summary>
internal sealed class TeamSupervisorProjection(IOrganizationDbContext db) : IDomainEventHandler<TeamMembershipChangedEvent>
{
    public async Task Handle(TeamMembershipChangedEvent e, CancellationToken cancellationToken)
    {
        if (e.Kind != StaffingKinds.Supervisor)
        {
            return;
        }

        var ids = new[] { e.FromTeamId, e.ToTeamId }.Where(t => t is not null).Select(t => t!.Value).ToList();
        var teams = await db.Teams.IgnoreQueryFilters([QueryFilters.DataScope]).Where(t => ids.Contains(t.Id)).ToListAsync(cancellationToken);
        foreach (var team in teams)
        {
            if (team.Id == e.ToTeamId)
            {
                team.SyncSupervisor(e.UserId);
            }
            else if (team.SupervisorUserId == e.UserId)
            {
                team.SyncSupervisor(null);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}

public sealed record GetTeamsQuery(PageRequest Page, Guid? BranchId) : IQuery<PagedResult<TeamResponse>>;

internal sealed class GetTeamsHandler(IOrganizationDbContext db, IUserDirectory users, ICurrentUser user)
    : IQueryHandler<GetTeamsQuery, PagedResult<TeamResponse>>
{
    public async Task<Result<PagedResult<TeamResponse>>> Handle(GetTeamsQuery query, CancellationToken cancellationToken)
    {
        var rows = from t in db.Teams.AsNoTracking()
                   join b in db.Branches.AsNoTracking() on t.BranchId equals b.Id
                   join te in db.Territories.AsNoTracking() on t.TerritoryId equals te.Id into territory
                   from te in territory.DefaultIfEmpty()
                   select new { t, BranchName = b.Name, TerritoryName = te == null ? null : te.Name };

        if (query.BranchId is { } branchId)
        {
            rows = rows.Where(r => r.t.BranchId == branchId);
        }

        if (!string.IsNullOrWhiteSpace(query.Page.Search))
        {
            var term = query.Page.Search.Trim();
            rows = rows.Where(r => r.t.Name.Contains(term) || r.t.Code.Contains(term));
        }

        var total = await rows.CountAsync(cancellationToken);
        var page = await rows
            .OrderBy(r => r.t.Code)
            .Skip(query.Page.Skip)
            .Take(query.Page.SafePageSize)
            .ToListAsync(cancellationToken);

        // المشرف وعدد المناديب من دليل المستخدمين (مصدر العضوية)، لا من نسخة محلية قد تتأخر
        var people = user.Scope.CompanyId is { } companyId ? await users.GetCompanyUsersAsync(companyId, cancellationToken) : [];
        var items = page.Select(r =>
        {
            var lead = people.FirstOrDefault(p => p.TeamId == r.t.Id && p.Roles.Contains(Roles.FieldSupervisor));
            return new TeamResponse(
                r.t.Id, r.t.BranchId, r.BranchName, r.t.TerritoryId, r.TerritoryName, r.t.Code, r.t.Name,
                lead?.Id, lead?.FullName, people.Count(p => p.TeamId == r.t.Id && p.Roles.Contains(Roles.SalesRep)), r.t.IsActive);
        }).ToList();

        return new PagedResult<TeamResponse>(items, query.Page.SafePage, query.Page.SafePageSize, total);
    }
}
