using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Notifications;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Identity.Application.Abstractions;
using SmartRep.Identity.Domain;
using SmartRep.Identity.Domain.Users;
using SmartRep.SharedKernel.Contracts;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Identity.Application.Staffing;

// ============================================================================
// توزيع المناديب على الفرق وتكليف المشرفين (FR-01: «إسناد المشرفين»).
// مدير المبيعات يقرر من يعمل تحت إشراف من في فرعه. العضوية تُحفظ هنا (فهي نطاق البيانات في التوكن)،
// وكل تغيير يُسجَّل ويُنشر حدثاً تلحق به الوحدات الأخرى (العملاء والخطط والأهداف والاعتمادات المعلّقة
// والهيكل التنظيمي)، وتُجدَّد جلسة المعني فوراً فيرى المشرف الجديد فريقه دون إعادة دخول.
// ============================================================================

/// <summary>
/// المكان الوحيد الذي يتغير فيه فريق مستخدم (من شاشة التوزيع أو من تعديل المسؤول لنطاق المستخدم)،
/// فلا يتغير فريق دون سجل وحدث، ولا يتأخر نطاق التوكن عن الحقيقة.
/// </summary>
public sealed class StaffingService(IIdentityDbContext db, ICurrentUser actor, TimeProvider time)
{
    /// <summary>يسجّل التغيير ويحدّث الفريق (الحفظ وتجديد البصمة على المستدعي). يعيد false إن لم يتغير شيء.</summary>
    public bool ChangeTeam(AppUser user, Guid? toTeamId, string kind, string? reason)
    {
        if (user.TeamId == toTeamId)
        {
            return false;
        }

        db.TeamChanges.Add(TeamMembershipChange.Record(
            user.CompanyId ?? Guid.Empty, user.BranchId ?? Guid.Empty, user.Id, user.FullName, kind, user.TeamId, toTeamId,
            actor.UserId, actor.FullName ?? actor.UserName ?? "—", reason, time.GetUtcNow().UtcDateTime));
        user.TeamId = toTeamId;
        return true;
    }

    /// <summary>نوع العضوية من أدوار المستخدم: المشرف يقود فريقاً، والمندوب عضو فيه.</summary>
    public static string KindOf(IEnumerable<string> roles) => roles.Contains(Roles.FieldSupervisor) ? StaffingKinds.Supervisor : StaffingKinds.Rep;
}

/// <summary>هل يغطي نطاق المستخدم الحالي هذا الفرع؟ (الإدارة الشركة كلها، ومدير المبيعات فرعه).</summary>
internal static class StaffingScope
{
    public static Result<Guid> Branch(ICurrentUser user, Guid? requested)
    {
        var scope = user.Scope;
        var branchId = requested ?? scope.BranchId;
        if (branchId is null)
        {
            return IdentityErrors.BranchOutOfScope;
        }

        return scope.Level == ScopeLevel.Company || (scope.Level == ScopeLevel.Branch && scope.BranchId == branchId)
            ? branchId.Value
            : IdentityErrors.BranchOutOfScope;
    }
}

public sealed record StaffMember(Guid Id, string Name, int Customers, DateTime? LastLoginAtUtc);

public sealed record StaffTeam(
    Guid Id, string Code, string Name, string? TerritoryName, StaffMember? Supervisor, IReadOnlyList<StaffMember> Reps, int Customers);

public sealed record StaffSupervisor(Guid Id, string Name, Guid? TeamId, string? TeamName);

public sealed record StaffingBoard(
    Guid BranchId, string BranchName, IReadOnlyList<StaffTeam> Teams, IReadOnlyList<StaffMember> UnassignedReps,
    IReadOnlyList<StaffSupervisor> Supervisors, IReadOnlyList<string> Warnings);

public sealed record GetStaffingBoardQuery(Guid? BranchId) : IQuery<StaffingBoard>;

internal sealed class GetStaffingBoardHandler(
    IIdentityDbContext db, ICurrentUser user, IOrganizationDirectory organization, ICustomerDirectory customers)
    : IQueryHandler<GetStaffingBoardQuery, StaffingBoard>
{
    public async Task<Result<StaffingBoard>> Handle(GetStaffingBoardQuery query, CancellationToken cancellationToken)
    {
        var branch = StaffingScope.Branch(user, query.BranchId);
        if (branch.IsFailure)
        {
            return branch.Error;
        }

        var branchId = branch.Value;
        var branchInfo = await organization.GetBranchAsync(branchId, cancellationToken);
        if (branchInfo is null || branchInfo.CompanyId != user.Scope.CompanyId)
        {
            return IdentityErrors.BranchOutOfScope;
        }

        var teams = (await organization.GetTeamsAsync(branchId, cancellationToken)).Where(t => t.IsActive).ToList();
        var people = await db.Users.AsNoTracking()
            .Where(u => u.CompanyId == user.Scope.CompanyId && u.BranchId == branchId && u.IsActive)
            .Where(u => u.UserRoles.Any(r => r.Role.Name == Roles.SalesRep || r.Role.Name == Roles.FieldSupervisor))
            .OrderBy(u => u.FullName)
            .Select(u => new { u.Id, u.FullName, u.TeamId, u.LastLoginAtUtc, IsSupervisor = u.UserRoles.Any(r => r.Role.Name == Roles.FieldSupervisor) })
            .ToListAsync(cancellationToken);

        var reps = people.Where(p => !p.IsSupervisor).ToList();
        var supervisors = people.Where(p => p.IsSupervisor).ToList();
        var counts = await customers.GetRepCustomerCountsAsync(reps.Select(r => r.Id).ToList(), cancellationToken);
        StaffMember Member(Guid id, string name, DateTime? login) => new(id, name, counts.GetValueOrDefault(id), login);

        var warnings = new List<string>();
        var staffTeams = teams.Select(t =>
        {
            var leads = supervisors.Where(s => s.TeamId == t.Id).ToList();
            if (leads.Count > 1)
            {
                warnings.Add($"للفريق «{t.Name}» أكثر من مشرف ({string.Join("، ", leads.Select(l => l.FullName))}); القرار يُحال لأولهم.");
            }

            var members = reps.Where(r => r.TeamId == t.Id).Select(r => Member(r.Id, r.FullName, r.LastLoginAtUtc)).ToList();
            var lead = leads.FirstOrDefault();
            if (lead is null && members.Count > 0)
            {
                warnings.Add($"الفريق «{t.Name}» بلا مشرف: لا أحد يعتمد طلبات مناديبه في المستوى الأول ولا يتابعهم على الخريطة.");
            }

            return new StaffTeam(
                t.Id, t.Code, t.Name, t.TerritoryName, lead is null ? null : new StaffMember(lead.Id, lead.FullName, 0, lead.LastLoginAtUtc),
                members, members.Sum(m => m.Customers));
        }).ToList();

        var teamIds = teams.Select(t => t.Id).ToHashSet();
        var unassigned = reps.Where(r => r.TeamId is null || !teamIds.Contains(r.TeamId.Value)).Select(r => Member(r.Id, r.FullName, r.LastLoginAtUtc)).ToList();
        if (unassigned.Count > 0)
        {
            warnings.Add($"{unassigned.Count} مندوب بلا فريق: لا يراهم أي مشرف، وتُحال طلباتهم مباشرة لمدير المبيعات.");
        }

        foreach (var idle in supervisors.Where(s => s.TeamId is null || !teamIds.Contains(s.TeamId.Value)))
        {
            warnings.Add($"المشرف «{idle.FullName}» لا يقود أي فريق، فلا يرى بيانات أحد.");
        }

        return new StaffingBoard(
            branchId, branchInfo.Name, staffTeams, unassigned,
            supervisors.Select(s => new StaffSupervisor(s.Id, s.FullName, s.TeamId, teams.FirstOrDefault(t => t.Id == s.TeamId)?.Name)).ToList(),
            warnings);
    }
}

// ---------------------------------------------------------------------------

public sealed record MoveRepCommand(Guid RepId, Guid? TeamId, string? Reason) : ICommand;

internal sealed class MoveRepValidator : AbstractValidator<MoveRepCommand>
{
    public MoveRepValidator()
    {
        RuleFor(c => c.RepId).NotEmpty();
        RuleFor(c => c.Reason).MaximumLength(300);
    }
}

/// <summary>نقل مندوب إلى فريق (أو إخراجه من فريقه): عملاؤه وخططه المفتوحة وطلباته المعلّقة تنتقل معه للمشرف الجديد.</summary>
internal sealed class MoveRepHandler(
    IIdentityDbContext db, ICurrentUser user, IOrganizationDirectory organization, StaffingService staffing, StaffingEffects effects)
    : ICommandHandler<MoveRepCommand>
{
    public async Task<Result> Handle(MoveRepCommand command, CancellationToken cancellationToken)
    {
        var rep = await db.Users.Include(u => u.UserRoles).ThenInclude(r => r.Role)
            .FirstOrDefaultAsync(u => u.Id == command.RepId && u.CompanyId == user.Scope.CompanyId, cancellationToken);
        if (rep is null || !rep.IsActive || rep.BranchId is null || !rep.UserRoles.Any(r => r.Role.Name == Roles.SalesRep))
        {
            return Result.Failure(IdentityErrors.NotARep);
        }

        var branch = StaffingScope.Branch(user, rep.BranchId);
        if (branch.IsFailure)
        {
            return Result.Failure(branch.Error);
        }

        var oldTeam = rep.TeamId;
        if (command.TeamId is { } teamId)
        {
            var team = await organization.GetTeamAsync(teamId, cancellationToken);
            if (team is null || !team.IsActive)
            {
                return Result.Failure(IdentityErrors.TeamNotFound);
            }

            if (team.BranchId != rep.BranchId)
            {
                return Result.Failure(IdentityErrors.TeamInOtherBranch);
            }
        }

        if (!staffing.ChangeTeam(rep, command.TeamId, StaffingKinds.Rep, command.Reason))
        {
            return Result.Success();
        }

        await db.SaveChangesAsync(cancellationToken);
        await effects.AfterChangeAsync(rep, oldTeam, command.TeamId, cancellationToken);
        return Result.Success();
    }
}

// ---------------------------------------------------------------------------

public sealed record SetTeamSupervisorCommand(Guid TeamId, Guid? SupervisorId, string? Reason) : ICommand;

/// <summary>
/// تكليف مشرف بقيادة فريق: المشرف يقود فريقاً واحداً (نطاقه)، فإن كان يقود غيره يُنقل منه ويبقى ذاك الفريق بلا مشرف
/// حتى يُكلَّف غيره، والمشرف السابق لهذا الفريق يخرج منه. null = إعفاء الفريق من مشرفه.
/// </summary>
internal sealed class SetTeamSupervisorHandler(
    IIdentityDbContext db, ICurrentUser user, IOrganizationDirectory organization, StaffingService staffing, StaffingEffects effects)
    : ICommandHandler<SetTeamSupervisorCommand>
{
    public async Task<Result> Handle(SetTeamSupervisorCommand command, CancellationToken cancellationToken)
    {
        var team = await organization.GetTeamAsync(command.TeamId, cancellationToken);
        if (team is null || !team.IsActive || team.CompanyId != user.Scope.CompanyId)
        {
            return Result.Failure(IdentityErrors.TeamNotFound);
        }

        var branch = StaffingScope.Branch(user, team.BranchId);
        if (branch.IsFailure)
        {
            return Result.Failure(branch.Error);
        }

        var supervisors = await db.Users.Include(u => u.UserRoles).ThenInclude(r => r.Role)
            .Where(u => u.CompanyId == user.Scope.CompanyId && u.UserRoles.Any(r => r.Role.Name == Roles.FieldSupervisor))
            .Where(u => u.TeamId == command.TeamId || u.Id == command.SupervisorId)
            .ToListAsync(cancellationToken);

        AppUser? incoming = null;
        if (command.SupervisorId is { } supervisorId)
        {
            incoming = supervisors.FirstOrDefault(s => s.Id == supervisorId);
            if (incoming is null || !incoming.IsActive)
            {
                return Result.Failure(IdentityErrors.NotASupervisor);
            }

            if (incoming.BranchId != team.BranchId)
            {
                return Result.Failure(IdentityErrors.TeamInOtherBranch);
            }
        }

        var changed = new List<(AppUser User, Guid? From, Guid? To)>();
        foreach (var outgoing in supervisors.Where(s => s.TeamId == command.TeamId && s.Id != command.SupervisorId))
        {
            var from = outgoing.TeamId;
            if (staffing.ChangeTeam(outgoing, null, StaffingKinds.Supervisor, command.Reason ?? "تكليف مشرف آخر بقيادة الفريق"))
            {
                changed.Add((outgoing, from, null));
            }
        }

        if (incoming is not null)
        {
            var from = incoming.TeamId;
            if (staffing.ChangeTeam(incoming, command.TeamId, StaffingKinds.Supervisor, command.Reason))
            {
                changed.Add((incoming, from, command.TeamId));
            }
        }

        if (changed.Count == 0)
        {
            return Result.Success();
        }

        await db.SaveChangesAsync(cancellationToken);
        foreach (var (person, from, to) in changed)
        {
            await effects.AfterChangeAsync(person, from, to, cancellationToken);
        }

        return Result.Success();
    }
}

/// <summary>
/// ما يلي تغيير الفريق مباشرة: بصمة أمان جديدة (التوكن القديم بنطاقه القديم يُرفض)، وإشارة لحظية لمتصفح المعني
/// ليجدد جلسته فيرى فريقه الجديد فوراً، وإشعار المعنيين بالقرار.
/// </summary>
public sealed class StaffingEffects(
    IIdentityDbContext db, ISecurityStampCache stampCache, ISessionSignal sessions, INotifier notifier, IOrganizationDirectory organization)
{
    public async Task AfterChangeAsync(AppUser person, Guid? fromTeam, Guid? toTeam, CancellationToken cancellationToken)
    {
        person.SecurityStamp = Guid.NewGuid().ToString("N");
        await db.SaveChangesAsync(cancellationToken);
        await stampCache.InvalidateAsync(person.Id, cancellationToken);
        await sessions.SessionChangedAsync([person.Id], "team", cancellationToken);

        var ids = new[] { fromTeam, toTeam }.Where(t => t is not null).Select(t => t!.Value).ToList();
        var names = ids.Count == 0 ? new Dictionary<Guid, string>() : await organization.GetNamesAsync(ids, cancellationToken);
        string Name(Guid? id) => id is { } v ? names.GetValueOrDefault(v, "فريق") : "بلا فريق";

        // المشرفون المعنيون: قائد الفريق القديم والجديد (يرون التغيير في فرقهم)
        var leads = await db.Users.AsNoTracking()
            .Where(u => u.Id != person.Id && u.TeamId != null && ids.Contains(u.TeamId.Value) && u.UserRoles.Any(r => r.Role.Name == Roles.FieldSupervisor))
            .Select(u => u.Id)
            .ToListAsync(cancellationToken);
        await notifier.NotifyAsync(
            [person.Id, .. leads],
            new NotificationMessage(
                "staffing.changed",
                toTeam is null ? $"خروج {person.FullName} من {Name(fromTeam)}" : $"{person.FullName} ← {Name(toTeam)}",
                fromTeam is null ? $"انضم إلى {Name(toTeam)}." : $"من {Name(fromTeam)} إلى {Name(toTeam)}. العملاء والخطط المفتوحة والطلبات المعلّقة تنتقل مع العضوية.",
                NotificationLevel.Info,
                "org.staffing"),
            cancellationToken);
    }
}

// ---------------------------------------------------------------------------

public sealed record StaffingChangeView(
    Guid Id, string UserName, string Kind, string? FromTeam, string? ToTeam, string ChangedByName, string? Reason, DateTime AtUtc);

public sealed record GetStaffingHistoryQuery(Guid? BranchId) : IQuery<IReadOnlyList<StaffingChangeView>>;

internal sealed class GetStaffingHistoryHandler(IIdentityDbContext db, ICurrentUser user, IOrganizationDirectory organization)
    : IQueryHandler<GetStaffingHistoryQuery, IReadOnlyList<StaffingChangeView>>
{
    public async Task<Result<IReadOnlyList<StaffingChangeView>>> Handle(GetStaffingHistoryQuery query, CancellationToken cancellationToken)
    {
        var branch = StaffingScope.Branch(user, query.BranchId);
        if (branch.IsFailure)
        {
            return branch.Error;
        }

        var rows = await db.TeamChanges.AsNoTracking()
            .Where(c => c.CompanyId == user.Scope.CompanyId && c.BranchId == branch.Value)
            .OrderByDescending(c => c.AtUtc)
            .Take(100)
            .ToListAsync(cancellationToken);
        var ids = rows.SelectMany(r => new[] { r.FromTeamId, r.ToTeamId }).Where(t => t is not null).Select(t => t!.Value).Distinct().ToList();
        var names = await organization.GetNamesAsync(ids, cancellationToken);
        string? Name(Guid? id) => id is { } v ? names.GetValueOrDefault(v) : null;
        return rows.Select(r => new StaffingChangeView(r.Id, r.UserName, r.Kind, Name(r.FromTeamId), Name(r.ToTeamId), r.ChangedByName, r.Reason, r.AtUtc)).ToList();
    }
}
