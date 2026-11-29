using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using SmartRep.Field.Application.Abstractions;
using SmartRep.Field.Presentation;

namespace SmartRep.Field.Infrastructure.Realtime;

/// <summary>
/// الدفع اللحظي عبر SignalR لمجموعات الشركة والفرع والفريق معاً: كل مستوى إشراف متصل يستقبل الحدث مرة واحدة.
/// الأخطاء تُسجَّل ولا تُفشل العملية الأصلية.
/// </summary>
internal sealed partial class SignalRFieldRealtime(IHubContext<TrackingHub> hub, ILogger<SignalRFieldRealtime> logger) : IFieldRealtime
{
    public Task PositionAsync(TeamAddress address, LivePosition position, CancellationToken cancellationToken) =>
        SendAsync(address, "Position", position, cancellationToken);

    public Task ActivityAsync(TeamAddress address, FieldActivity activity, CancellationToken cancellationToken) =>
        SendAsync(address, "Activity", activity, cancellationToken);

    public Task AlertAsync(TeamAddress address, AlertResponse alert, CancellationToken cancellationToken) =>
        SendAsync(address, "Alert", alert, cancellationToken);

    private async Task SendAsync(TeamAddress address, string method, object payload, CancellationToken cancellationToken)
    {
        List<string> groups = [TrackingHub.CompanyGroup(address.CompanyId), TrackingHub.BranchGroup(address.BranchId)];
        if (address.TeamId is { } team)
        {
            groups.Add(TrackingHub.TeamGroup(team));
        }

        try
        {
            await hub.Clients.Groups(groups).SendAsync(method, payload, cancellationToken);
        }
#pragma warning disable CA1031 // الدفع اللحظي تحسين لا يجوز أن يُفشل حفظ البيانات
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogPushFailed(logger, method, ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Tracking push {Method} failed")]
    private static partial void LogPushFailed(ILogger logger, string method, Exception exception);
}
