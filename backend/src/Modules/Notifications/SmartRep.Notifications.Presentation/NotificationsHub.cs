using System.Collections.Concurrent;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Notifications.Application.Abstractions;

namespace SmartRep.Notifications.Presentation;

/// <summary>
/// مركز الاتصال اللحظي (SignalR) على <c>/hubs/notifications</c>.
///
/// كل مستخدم متصل ينضم تلقائياً إلى مجموعتين:
///  - <c>user:{id}</c>: لتصله رسائله وإشعارات القراءة على كل أجهزته المفتوحة معاً.
///  - <c>company:{id}</c>: لتصله حالة اتصال زملائه (متصل/غير متصل).
/// المصادقة بنفس توكن JWT (يُمرَّر في الرابط لأن WebSocket لا يدعم ترويسة Authorization).
/// </summary>
[Authorize]
public sealed class NotificationsHub(PresenceTracker presence, INotificationsDbContext db) : Hub
{
    public static string UserGroup(Guid userId) => $"user:{userId}";

    private static string CompanyGroup(Guid companyId) => $"company:{companyId}";

    // توكناتنا تحمل المعرّف في "sub" (لا NameIdentifier الذي يبحث عنه SignalR افتراضياً)
    private HubUser Me => new(Context.User?.FindFirst("sub")?.Value, Context.User?.FindFirst(SmartRepClaimTypes.CompanyId)?.Value);

    public override async Task OnConnectedAsync()
    {
        if (Me.UserId is not { } userId)
        {
            Context.Abort();
            return;
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, UserGroup(userId));
        if (Me.CompanyId is { } companyId)
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, CompanyGroup(companyId));

            // أول اتصال للمستخدم (لا تبويب آخر مفتوح له) = أصبح متصلاً
            if (presence.Connect(userId, companyId))
            {
                await Clients.OthersInGroup(CompanyGroup(companyId)).SendAsync("PresenceChanged", userId, true);
            }
        }

        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        if (Me.UserId is { } userId && Me.CompanyId is { } companyId && presence.Disconnect(userId))
        {
            await Clients.OthersInGroup(CompanyGroup(companyId)).SendAsync("PresenceChanged", userId, false);
        }

        await base.OnDisconnectedAsync(exception);
    }

    /// <summary>من المتصل الآن من زملائي في الشركة.</summary>
    public IReadOnlyCollection<Guid> GetOnlineUsers() =>
        Me.CompanyId is { } companyId ? presence.OnlineIn(companyId) : [];

    /// <summary>
    /// «يكتب الآن…»: يُرسل للأطراف الآخرين في المحادثة فقط، بعد التحقق أن المرسل مشارك فيها
    /// (لا يستطيع أحد إرسال إشارات إلى محادثات لا تخصه).
    /// </summary>
    public async Task Typing(Guid conversationId)
    {
        if (Me.UserId is not { } userId)
        {
            return;
        }

        var participants = await db.Participants.AsNoTracking()
            .Where(p => p.ConversationId == conversationId)
            .Select(p => p.UserId)
            .ToListAsync(Context.ConnectionAborted);

        if (!participants.Contains(userId))
        {
            return;
        }

        var others = participants.Where(p => p != userId).Select(UserGroup).ToList();
        await Clients.Groups(others).SendAsync("Typing", conversationId, userId, Context.ConnectionAborted);
    }

    private readonly record struct HubUser(string? RawUserId, string? RawCompanyId)
    {
        public Guid? UserId => Guid.TryParse(RawUserId, out var id) ? id : null;

        public Guid? CompanyId => Guid.TryParse(RawCompanyId, out var id) ? id : null;
    }
}

/// <summary>
/// تتبّع المتصلين في الذاكرة: عدد الاتصالات لكل مستخدم (قد يفتح أكثر من تبويب).
/// مناسب لخادم واحد؛ عند تشغيل عدة نسخ من الخادم يُستبدل بـ Redis backplane.
/// </summary>
public sealed class PresenceTracker
{
    private readonly ConcurrentDictionary<Guid, (Guid CompanyId, int Connections)> _online = new();

    /// <returns>true إن كان هذا أول اتصال للمستخدم.</returns>
    public bool Connect(Guid userId, Guid companyId)
    {
        var entry = _online.AddOrUpdate(userId, (companyId, 1), (_, e) => (e.CompanyId, e.Connections + 1));
        return entry.Connections == 1;
    }

    /// <returns>true إن كان هذا آخر اتصال للمستخدم (أصبح غير متصل).</returns>
    public bool Disconnect(Guid userId)
    {
        while (_online.TryGetValue(userId, out var entry))
        {
            if (entry.Connections <= 1)
            {
                if (_online.TryRemove(new KeyValuePair<Guid, (Guid, int)>(userId, entry)))
                {
                    return true;
                }
            }
            else if (_online.TryUpdate(userId, (entry.CompanyId, entry.Connections - 1), entry))
            {
                return false;
            }
        }

        return false;
    }

    public IReadOnlyCollection<Guid> OnlineIn(Guid companyId) =>
        _online.Where(e => e.Value.CompanyId == companyId).Select(e => e.Key).ToList();
}
