using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Notifications;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Identity.Application.Abstractions;
using SmartRep.Identity.Domain.Users;

namespace SmartRep.Identity.Application.Staffing;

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
