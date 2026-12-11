using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Notifications;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Inventory.Domain.Variances;

namespace SmartRep.Inventory.Application.Variances;

/// <summary>إشعارات فرق الاستلام: طلب الإفادة للمرسل، و«لم يرد» لمديره (القرار 2).</summary>
public sealed class VarianceNotices(INotifier notifier, IUserDirectory users)
{
    private const string Screen = "inventory.variances";

    public Task StatementRequestedAsync(TransferVariance variance, CancellationToken cancellationToken) =>
        notifier.NotifyAsync(
            [variance.StatementPartyId],
            new NotificationMessage(
                "inventory.variance.statement", $"مطلوب ردك على فرق استلام {variance.TransferNumber}",
                $"{variance.ReceiverName} أبلغ عن فرق في الاستلام. أكد أو اعترض قبل {variance.StatementDueAtUtc:yyyy-MM-dd HH:mm} (UTC)، وإلا يُحال للاعتماد «لم يرد».",
                NotificationLevel.Warning, Screen, new Dictionary<string, string> { ["id"] = variance.Id.ToString() }),
            cancellationToken);

    /// <summary>
    /// مدير المطلوب رده: مشرف فريقه إن كان مندوباً، وإلا مديرو المبيعات في فرع الحالة. الإشعار للعلم، ولا يجعله طرفاً.
    /// </summary>
    public async Task NoResponseAsync(TransferVariance variance, CancellationToken cancellationToken)
    {
        var party = (await users.GetUsersAsync([variance.StatementPartyId], cancellationToken)) is [var found] ? found : null;
        var company = await users.GetCompanyUsersAsync(variance.CompanyId, cancellationToken);
        var managers = party is not null && party.Roles.Contains(Roles.SalesRep) && party.TeamId is not null
            ? company.Where(u => u.Roles.Contains(Roles.FieldSupervisor) && u.TeamId == party.TeamId)
            : company.Where(u => u.Roles.Contains(Roles.SalesManager) && u.BranchId == variance.BranchId);
        var targets = managers.Where(u => u.IsActive && u.Id != variance.StatementPartyId).Select(u => u.Id).ToList();
        await notifier.NotifyAsync(
            targets,
            new NotificationMessage(
                "inventory.variance.no-response", $"لم يرد {variance.StatementPartyName} على فرق استلام {variance.TransferNumber}",
                "انقضت مهلة الرد فأُحيل الفرق للاعتماد بوصف «لم يرد». عدم الرد لا يُعد موافقة ولا إقراراً بالمسؤولية.",
                NotificationLevel.Warning, Screen, new Dictionary<string, string> { ["id"] = variance.Id.ToString() }),
            cancellationToken);
    }
}
