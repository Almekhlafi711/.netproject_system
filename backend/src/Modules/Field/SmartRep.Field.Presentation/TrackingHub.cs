using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using SmartRep.Application.Abstractions.Security;

namespace SmartRep.Field.Presentation;

/// <summary>
/// مركز التتبع اللحظي على <c>/hubs/tracking</c> لخريطة الفريق (FR-22).
/// يتصل به من يملك صلاحية متابعة الفريق فقط، وينضم لمجموعة واحدة حسب نطاقه:
/// الشركة (الإدارة)، أو الفرع (مدير المبيعات)، أو الفريق (المشرف). فلا يصل أحداً موقع مندوب خارج نطاقه.
/// </summary>
[Authorize]
public sealed class TrackingHub : Hub
{
    public static string CompanyGroup(Guid id) => $"field:company:{id}";

    public static string BranchGroup(Guid id) => $"field:branch:{id}";

    public static string TeamGroup(Guid id) => $"field:team:{id}";

    public override async Task OnConnectedAsync()
    {
        var user = Context.User;
        var canTrack = user?.FindAll(SmartRepClaimTypes.Permission).Any(c => c.Value == Permissions.Field.TrackingRead) == true;
        var level = Enum.TryParse<ScopeLevel>(user?.FindFirst(SmartRepClaimTypes.ScopeLevel)?.Value, out var l) ? l : ScopeLevel.None;
        var group = level switch
        {
            ScopeLevel.Company => Id(SmartRepClaimTypes.CompanyId) is { } c ? CompanyGroup(c) : null,
            ScopeLevel.Branch => Id(SmartRepClaimTypes.BranchId) is { } b ? BranchGroup(b) : null,
            ScopeLevel.Team => Id(SmartRepClaimTypes.TeamId) is { } t ? TeamGroup(t) : null,
            _ => null,
        };

        if (!canTrack || group is null)
        {
            Context.Abort();
            return;
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, group);
        await base.OnConnectedAsync();

        Guid? Id(string claim) => Guid.TryParse(user?.FindFirst(claim)?.Value, out var g) ? g : null;
    }
}
