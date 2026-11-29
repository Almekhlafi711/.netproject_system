using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Events;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Notifications;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Notifications.Application.Abstractions;
using SmartRep.Notifications.Domain;
using SmartRep.Notifications.Domain.Notes;
using SmartRep.SharedKernel.Contracts;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Notifications.Application.Notes;

// ============================================================================
// ملاحظات أداء المشرف على المناديب (FR-39 / UC-29). المشرف يكتب لمناديب فريقه، ومدير المبيعات لمناديب فرعه،
// والإدارة للشركة؛ المندوب يرى ملاحظاته فقط ويطّلع ويرد، ثم يغلقها المشرف بنتيجة المتابعة. كل خطوة تُشعر
// الطرف الآخر لحظياً، والنطاق يُفحص هنا صراحة (لا مرشح نطاق في قاعدة المراسلات).
// ============================================================================

public sealed record NoteView(
    Guid Id, Guid RepId, string RepName, Guid? TeamId, Guid AuthorId, string AuthorName, string Kind, string Topic, string Body, string? Reference,
    DateOnly? FollowUpOn, bool Overdue, string Status, DateTime CreatedAtUtc, DateTime? AcknowledgedAtUtc, string? RepReply,
    DateTime? ResolvedAtUtc, string? ResolvedByName, string? Outcome);

/// <summary>ملخص ملاحظات مندوب في النطاق (للوحة أداء الفريق).</summary>
public sealed record RepNoteSummary(
    Guid RepId, string RepName, Guid? TeamId, int Total, int Open, int Praise, int Coaching, int Warnings, int Overdue, DateTime? LastNoteAtUtc);

internal static class NoteScope
{
    /// <summary>ملاحظات يراها المستخدم بنطاقه (الإدارة الشركة، والمدير فرعه، والمشرف فريقه، وغيرهم ما كتبه أو كُتب له).</summary>
    public static IQueryable<PerformanceNote> Visible(IQueryable<PerformanceNote> notes, DataScope scope, Guid me) => scope.Level switch
    {
        ScopeLevel.Company => notes.Where(n => n.CompanyId == scope.CompanyId),
        ScopeLevel.Branch => notes.Where(n => n.BranchId == scope.BranchId),
        ScopeLevel.Team => notes.Where(n => n.TeamId == scope.TeamId || n.AuthorId == me),
        _ => notes.Where(n => n.RepId == me || n.AuthorId == me),
    };

    /// <summary>هل يقع المندوب في نطاق الكاتب؟</summary>
    public static bool Covers(DataScope scope, DirectoryUser rep) => scope.Level switch
    {
        ScopeLevel.Company => true,
        ScopeLevel.Branch => rep.BranchId == scope.BranchId,
        ScopeLevel.Team => rep.TeamId is not null && rep.TeamId == scope.TeamId,
        _ => false,
    };

    public static NoteView View(PerformanceNote n, DateOnly today) => new(
        n.Id, n.RepId, n.RepName, n.TeamId, n.AuthorId, n.AuthorName, n.Kind.ToString(), n.Topic.ToString(), n.Body, n.Reference,
        n.FollowUpOn, n.IsOverdue(today), n.Status.ToString(), n.CreatedAtUtc, n.AcknowledgedAtUtc, n.RepReply, n.ResolvedAtUtc, n.ResolvedByName, n.Outcome);

    public static DateOnly Today(TimeProvider time) => DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime.AddHours(3));
}

// ---------- كتابة ملاحظة ----------

public sealed record CreateNoteCommand(Guid RepId, NoteKind Kind, NoteTopic Topic, string Body, string? Reference, DateOnly? FollowUpOn) : ICommand<Guid>;

internal sealed class CreateNoteHandler(
    INotificationsDbContext db, IUserDirectory directory, ICurrentUser user, INotifier notifier, TimeProvider time) : ICommandHandler<CreateNoteCommand, Guid>
{
    public async Task<Result<Guid>> Handle(CreateNoteCommand command, CancellationToken cancellationToken)
    {
        var scope = user.Scope;
        if (scope.CompanyId is not { } companyId)
        {
            return NotificationsErrors.NoteRepOutOfScope;
        }

        var rep = (await directory.GetCompanyUsersAsync(companyId, cancellationToken)).FirstOrDefault(u => u.Id == command.RepId && u.IsActive);
        if (rep is null)
        {
            return NotificationsErrors.RecipientNotFound;
        }

        if (!rep.Has(Permissions.Field.Execute))
        {
            return NotificationsErrors.NotARep;
        }

        if (!NoteScope.Covers(scope, rep) || rep.BranchId is not { } branchId)
        {
            return NotificationsErrors.NoteRepOutOfScope;
        }

        var now = time.GetUtcNow().UtcDateTime;
        var author = user.FullName ?? user.UserName ?? "المشرف";
        var created = PerformanceNote.Create(
            companyId, branchId, rep.TeamId, (rep.Id, rep.FullName), (user.UserId, author), command.Kind, command.Topic, command.Body, command.Reference, command.FollowUpOn, now);
        if (created.IsFailure)
        {
            return created.Error;
        }

        db.PerformanceNotes.Add(created.Value);
        await db.SaveChangesAsync(cancellationToken);

        var (title, level) = command.Kind switch
        {
            NoteKind.Praise => ($"إشادة من {author}", NotificationLevel.Success),
            NoteKind.Warning => ($"تنبيه أداء من {author}", NotificationLevel.Warning),
            _ => ($"ملاحظة توجيه من {author}", NotificationLevel.Info),
        };
        await notifier.NotifyAsync(
            [rep.Id],
            new NotificationMessage("performance-note", title, Excerpt(created.Value.Body), level, "my.notes", new Dictionary<string, string> { ["noteId"] = created.Value.Id.ToString() }),
            cancellationToken);
        return created.Value.Id;
    }

    internal static string Excerpt(string text) => text.Length <= 160 ? text : text[..157] + "...";
}

// ---------- اطلاع المندوب ورده ----------

public sealed record AcknowledgeNoteCommand(Guid Id, string? Reply) : ICommand;

internal sealed class AcknowledgeNoteHandler(INotificationsDbContext db, ICurrentUser user, INotifier notifier, TimeProvider time) : ICommandHandler<AcknowledgeNoteCommand>
{
    public async Task<Result> Handle(AcknowledgeNoteCommand command, CancellationToken cancellationToken)
    {
        var note = await db.PerformanceNotes.FirstOrDefaultAsync(n => n.Id == command.Id && (n.RepId == user.UserId || n.AuthorId == user.UserId), cancellationToken);
        if (note is null)
        {
            return Result.Failure(NotificationsErrors.NoteNotFound);
        }

        var acknowledged = note.Acknowledge(user.UserId, command.Reply, time.GetUtcNow().UtcDateTime);
        if (acknowledged.IsFailure)
        {
            return acknowledged;
        }

        await db.SaveChangesAsync(cancellationToken);
        await notifier.NotifyAsync(
            [note.AuthorId],
            new NotificationMessage(
                "performance-note-ack", $"اطلع {note.RepName} على ملاحظتك", note.RepReply is null ? "دون رد" : $"رده: {CreateNoteHandler.Excerpt(note.RepReply)}",
                NotificationLevel.Info, "team.notes", new Dictionary<string, string> { ["noteId"] = note.Id.ToString(), ["repId"] = note.RepId.ToString() }),
            cancellationToken);
        return Result.Success();
    }
}

// ---------- إغلاق المتابعة ----------

public sealed record ResolveNoteCommand(Guid Id, string? Outcome) : ICommand;

internal sealed class ResolveNoteHandler(INotificationsDbContext db, ICurrentUser user, INotifier notifier, TimeProvider time) : ICommandHandler<ResolveNoteCommand>
{
    public async Task<Result> Handle(ResolveNoteCommand command, CancellationToken cancellationToken)
    {
        // يغلقها كاتبها أو من يغطي المندوبَ نطاقُه (مدير المبيعات أو المشرف الجديد بعد نقل المندوب)
        var note = await NoteScope.Visible(db.PerformanceNotes, user.Scope, user.UserId)
            .FirstOrDefaultAsync(n => n.Id == command.Id && n.RepId != user.UserId, cancellationToken);
        if (note is null)
        {
            return Result.Failure(NotificationsErrors.NoteNotFound);
        }

        var resolved = note.Resolve(user.UserId, user.FullName ?? user.UserName ?? "المشرف", command.Outcome, time.GetUtcNow().UtcDateTime);
        if (resolved.IsFailure)
        {
            return resolved;
        }

        await db.SaveChangesAsync(cancellationToken);
        await notifier.NotifyAsync(
            [note.RepId],
            new NotificationMessage(
                "performance-note-resolved", "أُغلقت متابعة ملاحظة أداء", note.Outcome is null ? $"أغلقها {note.ResolvedByName}" : $"النتيجة: {CreateNoteHandler.Excerpt(note.Outcome)}",
                NotificationLevel.Success, "my.notes", new Dictionary<string, string> { ["noteId"] = note.Id.ToString() }),
            cancellationToken);
        return Result.Success();
    }
}

// ---------- القوائم ----------

public sealed record GetNotesQuery(Guid? RepId, NoteStatus? Status, bool Mine) : IQuery<IReadOnlyList<NoteView>>;

internal sealed class GetNotesHandler(INotificationsDbContext db, ICurrentUser user, TimeProvider time) : IQueryHandler<GetNotesQuery, IReadOnlyList<NoteView>>
{
    public async Task<Result<IReadOnlyList<NoteView>>> Handle(GetNotesQuery query, CancellationToken cancellationToken)
    {
        var notes = query.Mine
            ? db.PerformanceNotes.AsNoTracking().Where(n => n.RepId == user.UserId)
            : NoteScope.Visible(db.PerformanceNotes.AsNoTracking(), user.Scope, user.UserId);
        if (query.RepId is { } rep)
        {
            notes = notes.Where(n => n.RepId == rep);
        }

        notes = query.Status switch
        {
            NoteStatus.Open => notes.Where(n => n.AcknowledgedAtUtc == null && n.ResolvedAtUtc == null),
            NoteStatus.Acknowledged => notes.Where(n => n.AcknowledgedAtUtc != null && n.ResolvedAtUtc == null),
            NoteStatus.Resolved => notes.Where(n => n.ResolvedAtUtc != null),
            _ => notes,
        };

        var today = NoteScope.Today(time);
        var rows = await notes.OrderByDescending(n => n.CreatedAtUtc).Take(300).ToListAsync(cancellationToken);
        return rows.Select(n => NoteScope.View(n, today)).ToList();
    }
}

public sealed record GetNoteSummaryQuery : IQuery<IReadOnlyList<RepNoteSummary>>;

/// <summary>مناديب النطاق كلهم (حتى من لا ملاحظات له) مع ملخص ملاحظاتهم.</summary>
internal sealed class GetNoteSummaryHandler(INotificationsDbContext db, IUserDirectory directory, ICurrentUser user, TimeProvider time)
    : IQueryHandler<GetNoteSummaryQuery, IReadOnlyList<RepNoteSummary>>
{
    public async Task<Result<IReadOnlyList<RepNoteSummary>>> Handle(GetNoteSummaryQuery query, CancellationToken cancellationToken)
    {
        var scope = user.Scope;
        if (scope.CompanyId is not { } companyId)
        {
            return Array.Empty<RepNoteSummary>();
        }

        var reps = (await directory.GetCompanyUsersAsync(companyId, cancellationToken))
            .Where(u => u.IsActive && u.Has(Permissions.Field.Execute) && NoteScope.Covers(scope, u))
            .OrderBy(u => u.FullName)
            .ToList();
        var ids = reps.Select(r => r.Id).ToList();
        var today = NoteScope.Today(time);
        var notes = await db.PerformanceNotes.AsNoTracking().Where(n => n.CompanyId == companyId && ids.Contains(n.RepId)).ToListAsync(cancellationToken);
        return reps.Select(r =>
        {
            var mine = notes.Where(n => n.RepId == r.Id).ToList();
            return new RepNoteSummary(
                r.Id, r.FullName, r.TeamId, mine.Count, mine.Count(n => n.Status == NoteStatus.Open),
                mine.Count(n => n.Kind == NoteKind.Praise), mine.Count(n => n.Kind == NoteKind.Coaching), mine.Count(n => n.Kind == NoteKind.Warning),
                mine.Count(n => n.IsOverdue(today)), mine.Count == 0 ? null : mine.Max(n => n.CreatedAtUtc));
        }).ToList();
    }
}

// ---------- نقل المندوب ----------

/// <summary>نُقل مندوب لفريق آخر: سجل ملاحظاته ينتقل معه فيتابعه مشرفه الجديد.</summary>
internal sealed class NoteTeamFollower(INotificationsDbContext db) : IDomainEventHandler<TeamMembershipChangedEvent>
{
    public async Task Handle(TeamMembershipChangedEvent e, CancellationToken cancellationToken)
    {
        if (e.Kind != StaffingKinds.Rep)
        {
            return;
        }

        var notes = await db.PerformanceNotes.Where(n => n.CompanyId == e.CompanyId && n.RepId == e.UserId && n.TeamId != e.ToTeamId).ToListAsync(cancellationToken);
        if (notes.Count == 0)
        {
            return;
        }

        notes.ForEach(n => n.MoveToTeam(e.ToTeamId));
        await db.SaveChangesAsync(cancellationToken);
    }
}
