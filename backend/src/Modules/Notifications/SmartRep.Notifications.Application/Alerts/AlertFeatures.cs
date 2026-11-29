using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Notifications.Application.Abstractions;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Notifications.Application.Alerts;

// ============================================================================
// إشعارات الأحداث في الجرس (FR-39): آخر إشعارات المستخدم وعدد غير المقروء، وتعليمها مقروءة.
// كل مستخدم يرى إشعاراته فقط (الاستعلام مقيد بمعرّفه).
// ============================================================================

public sealed record AlertItem(
    Guid Id, string Kind, string Title, string Body, string Level, string? Screen, IReadOnlyDictionary<string, string>? Params, DateTime CreatedAtUtc, bool IsRead);

public sealed record AlertFeed(int Unread, IReadOnlyList<AlertItem> Items);

public sealed record GetAlertsQuery(int Limit) : IQuery<AlertFeed>;

internal sealed class GetAlertsHandler(INotificationsDbContext db, ICurrentUser user) : IQueryHandler<GetAlertsQuery, AlertFeed>
{
    public async Task<Result<AlertFeed>> Handle(GetAlertsQuery query, CancellationToken cancellationToken)
    {
        var me = user.UserId;
        var unread = await db.UserNotifications.CountAsync(n => n.UserId == me && n.ReadAtUtc == null, cancellationToken);
        var rows = await db.UserNotifications.AsNoTracking()
            .Where(n => n.UserId == me)
            .OrderByDescending(n => n.CreatedAtUtc)
            .Take(Math.Clamp(query.Limit, 1, 100))
            .ToListAsync(cancellationToken);
        return new AlertFeed(unread, rows.Select(n => new AlertItem(
            n.Id, n.Kind, n.Title, n.Body, n.Level, n.Screen,
            n.ParamsJson is null ? null : JsonSerializer.Deserialize<Dictionary<string, string>>(n.ParamsJson),
            n.CreatedAtUtc, n.ReadAtUtc is not null)).ToList());
    }
}

public sealed record MarkAlertReadCommand(Guid? Id) : ICommand;

internal sealed class MarkAlertReadHandler(INotificationsDbContext db, ICurrentUser user, TimeProvider time) : ICommandHandler<MarkAlertReadCommand>
{
    public async Task<Result> Handle(MarkAlertReadCommand command, CancellationToken cancellationToken)
    {
        var me = user.UserId;
        var now = time.GetUtcNow().UtcDateTime;
        var unread = await db.UserNotifications
            .Where(n => n.UserId == me && n.ReadAtUtc == null && (command.Id == null || n.Id == command.Id))
            .Take(500)
            .ToListAsync(cancellationToken);
        foreach (var n in unread)
        {
            n.MarkRead(now);
        }

        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
