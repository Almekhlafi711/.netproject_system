using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Events;
using SmartRep.Application.Abstractions.Notifications;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Identity.Application.Abstractions;
using SmartRep.Identity.Domain.Salespersons;
using SmartRep.SharedKernel.Contracts;

namespace SmartRep.Identity.Application.Salespersons;

/// <summary>
/// D2: أُغلقت رحلة مندوب نقله الـ ERP أثناءها، فيلحق حسابه الآن بفرعه الجديد. يُستدعى من الـ Outbox بعد حفظ الإغلاق،
/// فالرحلة مغلقة حينها؛ ومتساوي الأثر: حساب في فرعه الصحيح لا يتغير.
/// </summary>
internal sealed class RepBranchCatchUpOnTripClosed(
    IIdentityDbContext db, RepAccountSync accounts, ISecurityStampCache stampCache, ISessionSignal sessions) : IDomainEventHandler<TripClosedEvent>
{
    public async Task Handle(TripClosedEvent domainEvent, CancellationToken cancellationToken)
    {
        var salesperson = await db.Salespersons.FirstOrDefaultAsync(s => s.UserId == domainEvent.RepId, cancellationToken);
        if (salesperson is null || await accounts.ApplyAsync(salesperson, SalespersonChange.None, cancellationToken) is not { } userId)
        {
            return;
        }

        await db.SaveChangesAsync(cancellationToken);
        await stampCache.InvalidateAsync(userId, cancellationToken);
        await sessions.SessionChangedAsync([userId], "access", cancellationToken);
    }
}

/// <summary>D3: عُطّل حساب مندوب أوقفه الـ ERP، فيُنبَّه مشرف فريقه ومدير مبيعات فرعه (بالصلاحية لا باسم الدور).</summary>
internal sealed class SalespersonDeactivatedAlert(IUserDirectory users, INotifier notifier) : IDomainEventHandler<SalespersonDeactivatedEvent>
{
    public async Task Handle(SalespersonDeactivatedEvent domainEvent, CancellationToken cancellationToken)
    {
        var people = await users.GetCompanyUsersAsync(domainEvent.CompanyId, cancellationToken);
        var recipients = people
            .Where(u => (domainEvent.TeamId is { } team && u.TeamId == team && u.Has(Permissions.Field.TrackingRead))
                        || (u.Has(Permissions.Organization.Manage) && u.BranchId == domainEvent.BranchId))
            .Select(u => u.Id)
            .ToList();
        if (recipients.Count == 0)
        {
            return;
        }

        await notifier.NotifyAsync(
            recipients,
            new NotificationMessage(
                "identity.rep-deactivated",
                $"أوقف نظام الـ ERP المندوب {domainEvent.Name} ({domainEvent.Code})",
                "عُطّل حسابه وأُبطلت جلساته. ما أنشأه قبل الإيقاف يُرسل للمحاسبة كالمعتاد، ورحلته المفتوحة يغلقها المشرف.",
                NotificationLevel.Warning,
                "identity.users",
                new Dictionary<string, string> { ["id"] = domainEvent.UserId.ToString() }),
            cancellationToken);
    }
}

/// <summary>D2: سرى نقل الـ ERP لمندوب على حسابه، فيُنبَّه مدير مبيعات الفرعين ليوزّعه على فريق في فرعه الجديد.</summary>
internal sealed class RepBranchMovedAlert(IUserDirectory users, IOrganizationDirectory organization, INotifier notifier)
    : IDomainEventHandler<RepBranchMovedEvent>
{
    public async Task Handle(RepBranchMovedEvent domainEvent, CancellationToken cancellationToken)
    {
        var people = await users.GetCompanyUsersAsync(domainEvent.CompanyId, cancellationToken);
        var recipients = people
            .Where(u => u.Has(Permissions.Organization.Manage) && (u.BranchId == domainEvent.FromBranchId || u.BranchId == domainEvent.ToBranchId))
            .Select(u => u.Id)
            .ToList();
        if (recipients.Count == 0)
        {
            return;
        }

        var to = await organization.GetBranchCodeAsync(domainEvent.ToBranchId, cancellationToken);
        await notifier.NotifyAsync(
            recipients,
            new NotificationMessage(
                "identity.rep-branch-moved",
                $"نقل نظام الـ ERP المندوب {domainEvent.Name} إلى الفرع {to}",
                "خرج من فريقه السابق؛ وزّعه على فريق في فرعه الجديد من شاشة توزيع الفرق.",
                NotificationLevel.Info,
                "staffing.board",
                new Dictionary<string, string> { ["branchId"] = domainEvent.ToBranchId.ToString() }),
            cancellationToken);
    }
}
