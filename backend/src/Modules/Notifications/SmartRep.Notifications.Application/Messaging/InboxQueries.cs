using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Notifications.Application.Abstractions;
using SmartRep.Notifications.Domain;
using SmartRep.Notifications.Domain.Conversations;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Notifications.Application.Messaging;

// ============================================================================
// قراءة صندوق المراسلات: جهات الاتصال، الإعلانات، رسائل محادثة، وعدد غير المقروء.
// ============================================================================

/// <summary>جهات الاتصال: كل مستخدمي الشركة النشطين، مرتبين بآخر محادثة ثم بالاسم.</summary>
public sealed record GetContactsQuery : IQuery<IReadOnlyList<ContactResponse>>;

internal sealed class GetContactsHandler(INotificationsDbContext db, IUserDirectory directory, ICurrentUser currentUser)
    : IQueryHandler<GetContactsQuery, IReadOnlyList<ContactResponse>>
{
    public async Task<Result<IReadOnlyList<ContactResponse>>> Handle(GetContactsQuery query, CancellationToken cancellationToken)
    {
        var me = currentUser.UserId;
        if (currentUser.Scope.CompanyId is not { } companyId)
        {
            return Array.Empty<ContactResponse>();
        }

        var users = await directory.GetCompanyUsersAsync(companyId, cancellationToken);

        // ملخص كل محادثاتي الثنائية في استعلام واحد: الطرف الآخر، آخر رسالة، وعدد غير المقروء
        var summaries = await (
            from mine in db.Participants
            join conversation in db.Conversations on mine.ConversationId equals conversation.Id
            where mine.UserId == me && conversation.Type == ConversationType.Direct
            from other in db.Participants
            where other.ConversationId == conversation.Id && other.UserId != me
            select new
            {
                OtherId = other.UserId,
                conversation.Id,
                conversation.LastMessageAtUtc,
                Last = db.Messages.Where(m => m.ConversationId == conversation.Id)
                    .OrderByDescending(m => m.SentAtUtc)
                    .Select(m => new { m.Body, m.SenderId })
                    .FirstOrDefault(),
                Unread = db.Messages.Count(m => m.ConversationId == conversation.Id
                                                && m.SenderId != me
                                                && (mine.LastReadAtUtc == null || m.SentAtUtc > mine.LastReadAtUtc)),
            }).ToListAsync(cancellationToken);

        var byUser = summaries.ToDictionary(s => s.OtherId);
        var contacts = users
            .Where(u => u.Id != me)
            .Select(u =>
            {
                byUser.TryGetValue(u.Id, out var s);
                return new ContactResponse(
                    u.Id,
                    u.FullName,
                    u.Roles,
                    s?.Id,
                    s?.Unread ?? 0,
                    s?.LastMessageAtUtc,
                    s?.Last is { } last ? Preview(last.Body) : null,
                    s?.Last?.SenderId == me);
            })
            .OrderByDescending(c => c.LastMessageAtUtc ?? DateTime.MinValue)
            .ThenBy(c => c.FullName, StringComparer.CurrentCulture)
            .ToList();

        return contacts;
    }

    internal static string Preview(string body) => body.Length <= 60 ? body : string.Concat(body.AsSpan(0, 60), "…");
}

// ---------------------------------------------------------------------------

public sealed record GetBroadcastsQuery : IQuery<IReadOnlyList<BroadcastResponse>>;

internal sealed class GetBroadcastsHandler(INotificationsDbContext db, IUserDirectory directory, ICurrentUser currentUser)
    : IQueryHandler<GetBroadcastsQuery, IReadOnlyList<BroadcastResponse>>
{
    public async Task<Result<IReadOnlyList<BroadcastResponse>>> Handle(GetBroadcastsQuery query, CancellationToken cancellationToken)
    {
        var me = currentUser.UserId;
        var rows = await (
            from mine in db.Participants
            join c in db.Conversations on mine.ConversationId equals c.Id
            where mine.UserId == me && c.Type == ConversationType.Broadcast
            orderby c.LastMessageAtUtc descending
            select new
            {
                c.Id,
                c.Subject,
                c.Audience,
                c.CreatedBy,
                c.LastMessageAtUtc,
                Recipients = db.Participants.Count(p => p.ConversationId == c.Id) - 1,
                Last = db.Messages.Where(m => m.ConversationId == c.Id).OrderByDescending(m => m.SentAtUtc).Select(m => m.Body).FirstOrDefault(),
                Unread = db.Messages.Count(m => m.ConversationId == c.Id && m.SenderId != me
                                                && (mine.LastReadAtUtc == null || m.SentAtUtc > mine.LastReadAtUtc)),
            })
            .Take(100)
            .ToListAsync(cancellationToken);

        var senders = (await directory.GetUsersAsync(rows.Select(r => r.CreatedBy).Distinct().ToList(), cancellationToken))
            .ToDictionary(u => u.Id, u => u.FullName);

        return rows.Select(r => new BroadcastResponse(
            r.Id,
            r.Subject,
            AudienceLabel(r.Audience),
            r.CreatedBy,
            senders.GetValueOrDefault(r.CreatedBy, "—"),
            r.Recipients,
            r.Unread,
            r.LastMessageAtUtc,
            r.Last is null ? null : GetContactsHandler.Preview(r.Last))).ToList();
    }

    internal static string AudienceLabel(BroadcastAudience? audience) => audience switch
    {
        BroadcastAudience.Team => "الفريق",
        BroadcastAudience.Branch => "الفرع",
        BroadcastAudience.Company => "الشركة",
        _ => "مستلمون محددون",
    };
}

// ---------------------------------------------------------------------------

/// <summary>رسائل محادثة، مرقّمة من الأحدث للأقدم بمؤشر زمني (Keyset) يناسب التمرير للأعلى.</summary>
public sealed record GetMessagesQuery(Guid ConversationId, DateTime? BeforeUtc, int Take = 50) : IQuery<MessagesPage>;

internal sealed class GetMessagesHandler(INotificationsDbContext db, IUserDirectory directory, ICurrentUser currentUser)
    : IQueryHandler<GetMessagesQuery, MessagesPage>
{
    public async Task<Result<MessagesPage>> Handle(GetMessagesQuery query, CancellationToken cancellationToken)
    {
        var me = currentUser.UserId;
        var participants = await db.Participants.AsNoTracking()
            .Where(p => p.ConversationId == query.ConversationId)
            .ToListAsync(cancellationToken);

        // من ليس مشاركاً لا يعرف حتى أن المحادثة موجودة
        if (participants.All(p => p.UserId != me))
        {
            return NotificationsErrors.ConversationNotFound;
        }

        var take = Math.Clamp(query.Take, 1, 200);
        var messages = db.Messages.AsNoTracking().Where(m => m.ConversationId == query.ConversationId);
        if (query.BeforeUtc is { } before)
        {
            messages = messages.Where(m => m.SentAtUtc < before);
        }

        var page = await messages.OrderByDescending(m => m.SentAtUtc).Take(take + 1).ToListAsync(cancellationToken);
        var hasMore = page.Count > take;
        page = page.Take(take).OrderBy(m => m.SentAtUtc).ToList();

        var names = (await directory.GetUsersAsync(page.Select(m => m.SenderId).Distinct().ToList(), cancellationToken))
            .ToDictionary(u => u.Id, u => u.FullName);

        // مقروءة إن كان كل المشاركين الآخرين قرؤوا بعد وقت إرسالها
        var others = participants.Where(p => p.UserId != me).ToList();
        var items = page.Select(m => new MessageResponse(
            m.Id,
            m.ConversationId,
            m.SenderId,
            names.GetValueOrDefault(m.SenderId, "—"),
            m.Body,
            m.Priority.ToString(),
            m.SentAtUtc,
            m.SenderId == me,
            others.Count > 0 && others.All(o => o.LastReadAtUtc >= m.SentAtUtc))).ToList();

        return new MessagesPage(query.ConversationId, items, hasMore);
    }
}

// ---------------------------------------------------------------------------

/// <summary>إجمالي الرسائل غير المقروءة (لعدّاد الرأس).</summary>
public sealed record GetUnreadCountQuery : IQuery<int>;

internal sealed class GetUnreadCountHandler(INotificationsDbContext db, ICurrentUser currentUser) : IQueryHandler<GetUnreadCountQuery, int>
{
    public async Task<Result<int>> Handle(GetUnreadCountQuery query, CancellationToken cancellationToken)
    {
        var me = currentUser.UserId;
        var count = await (
            from p in db.Participants
            where p.UserId == me
            from m in db.Messages
            where m.ConversationId == p.ConversationId
                  && m.SenderId != me
                  && (p.LastReadAtUtc == null || m.SentAtUtc > p.LastReadAtUtc)
            select m.Id).CountAsync(cancellationToken);
        return count;
    }
}
