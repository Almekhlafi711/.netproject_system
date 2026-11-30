using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Events;
using SmartRep.Application.Abstractions.Notifications;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Organization.Domain.Branches;

namespace SmartRep.Organization.Application.Branches;

/// <summary>
/// القرار D4: أوقف الـ ERP فرعاً نشطاً، فيُنبَّه من يدير هيكل الفرع (مدير مبيعاته) ومن يدير المستخدمين (مسؤول النظام)،
/// بالصلاحية لا باسم الدور. يُستدعى من الـ Outbox بعد حفظ المزامنة.
/// </summary>
internal sealed class BranchDeactivatedAlert(IUserDirectory users, INotifier notifier) : IDomainEventHandler<BranchDeactivatedEvent>
{
    public async Task Handle(BranchDeactivatedEvent domainEvent, CancellationToken cancellationToken)
    {
        var people = await users.GetCompanyUsersAsync(domainEvent.CompanyId, cancellationToken);
        var recipients = people
            .Where(u => u.Has(Permissions.Identity.UsersManage)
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
                "org.branch-deactivated",
                $"أوقف نظام الـ ERP الفرع {domainEvent.Name} ({domainEvent.Code})",
                "لا عمليات جديدة في هذا الفرع. ما أُنشئ قبل الإيقاف يُستكمل ويُرسل للمحاسبة، والرحلة المفتوحة تُغلق. " +
                "انقل مناطقه وفرقه ومناديبه إلى فرع نشط.",
                NotificationLevel.Warning,
                "org.branches",
                new Dictionary<string, string> { ["id"] = domainEvent.BranchId.ToString() }),
            cancellationToken);
    }
}
