using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Infrastructure.Common.Security;
using SmartRep.Infrastructure.Common.Web;
using SmartRep.Notifications.Application.Alerts;
using SmartRep.Notifications.Application.Messaging;
using SmartRep.Notifications.Application.Notes;
using SmartRep.Notifications.Domain.Conversations;
using SmartRep.Notifications.Domain.Notes;

namespace SmartRep.Notifications.Presentation;

public sealed record SendMessageRequest(Guid? ConversationId, Guid? RecipientId, string Body, MessagePriority Priority = MessagePriority.Normal);

public sealed record NoteReplyRequest(string? Text);

/// <summary>نقاط API المراسلات تحت <c>/api/v1/notify</c>.</summary>
public static class NotificationsEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        // إشعارات الأحداث: لكل مستخدم مصادق (إشعاراته هو فقط)
        var alerts = api.MapGroup("notify/alerts").WithTags("Notifications - Alerts").RequireAuthorization();
        alerts.MapGet("", async (int? limit, IQueryHandler<GetAlertsQuery, AlertFeed> h, CancellationToken ct) => (await h.Handle(new GetAlertsQuery(limit ?? 30), ct)).ToOk())
            .WithSummary("آخر إشعاراتي وعدد غير المقروء (FR-39)");
        alerts.MapPost("{id:guid}/read", async (Guid id, ICommandHandler<MarkAlertReadCommand> h, CancellationToken ct) => (await h.Handle(new MarkAlertReadCommand(id), ct)).ToNoContent())
            .WithSummary("تعليم إشعار مقروءاً");
        alerts.MapPost("read-all", async (ICommandHandler<MarkAlertReadCommand> h, CancellationToken ct) => (await h.Handle(new MarkAlertReadCommand(null), ct)).ToNoContent())
            .WithSummary("تعليم كل إشعاراتي مقروءة");

        // ملاحظات الأداء (FR-39 / UC-29): المندوب يرى ملاحظاته ويرد دون صلاحية خاصة، والمشرف والمدير بصلاحياتهما
        var notes = api.MapGroup("notify/notes").WithTags("Notifications - Performance notes").RequireAuthorization();
        notes.MapGet("mine", async (NoteStatus? status, IQueryHandler<GetNotesQuery, IReadOnlyList<NoteView>> h, CancellationToken ct) =>
                (await h.Handle(new GetNotesQuery(null, status, Mine: true), ct)).ToOk())
            .WithSummary("ملاحظات الأداء المكتوبة لي");
        notes.MapPost("{id:guid}/ack", async (Guid id, NoteReplyRequest r, ICommandHandler<AcknowledgeNoteCommand> h, CancellationToken ct) =>
                (await h.Handle(new AcknowledgeNoteCommand(id, r.Text), ct)).ToNoContent())
            .WithSummary("اطلاع المندوب على الملاحظة ورده");
        notes.MapGet("", async (Guid? repId, NoteStatus? status, IQueryHandler<GetNotesQuery, IReadOnlyList<NoteView>> h, CancellationToken ct) =>
                (await h.Handle(new GetNotesQuery(repId, status, Mine: false), ct)).ToOk())
            .RequirePermission(Permissions.Notifications.NotesRead)
            .WithSummary("ملاحظات الأداء في نطاقي");
        notes.MapGet("summary", async (IQueryHandler<GetNoteSummaryQuery, IReadOnlyList<RepNoteSummary>> h, CancellationToken ct) =>
                (await h.Handle(new GetNoteSummaryQuery(), ct)).ToOk())
            .RequirePermission(Permissions.Notifications.NotesRead)
            .WithSummary("ملخص ملاحظات كل مندوب في نطاقي");
        notes.MapPost("", async (CreateNoteCommand command, ICommandHandler<CreateNoteCommand, Guid> h, CancellationToken ct) =>
                (await h.Handle(command, ct)).ToOk())
            .RequirePermission(Permissions.Notifications.NotesWrite)
            .WithSummary("كتابة ملاحظة أداء لمندوب في نطاقي (يُشعَر فوراً)");
        notes.MapPost("{id:guid}/resolve", async (Guid id, NoteReplyRequest r, ICommandHandler<ResolveNoteCommand> h, CancellationToken ct) =>
                (await h.Handle(new ResolveNoteCommand(id, r.Text), ct)).ToNoContent())
            .RequirePermission(Permissions.Notifications.NotesWrite)
            .WithSummary("إغلاق متابعة الملاحظة بنتيجتها");

        var notify = api.MapGroup("notify").WithTags("Notifications - Messaging").RequirePermission(Permissions.Notifications.Messages);

        notify.MapGet("contacts", async (IQueryHandler<GetContactsQuery, IReadOnlyList<ContactResponse>> handler, CancellationToken ct) =>
                (await handler.Handle(new GetContactsQuery(), ct)).ToOk())
            .WithName("GetContacts")
            .WithSummary("جهات الاتصال مع ملخص المحادثة وعدد غير المقروء");

        notify.MapGet("broadcasts", async (IQueryHandler<GetBroadcastsQuery, IReadOnlyList<BroadcastResponse>> handler, CancellationToken ct) =>
                (await handler.Handle(new GetBroadcastsQuery(), ct)).ToOk())
            .WithName("GetBroadcasts")
            .WithSummary("الإعلانات التي وصلتني أو أرسلتها");

        notify.MapGet("conversations/{id:guid}/messages", async (
                Guid id, DateTime? before, int? take,
                IQueryHandler<GetMessagesQuery, MessagesPage> handler, CancellationToken ct) =>
                (await handler.Handle(new GetMessagesQuery(id, before, take ?? 50), ct)).ToOk())
            .WithName("GetMessages")
            .WithSummary("رسائل محادثة (مرقّمة للأقدم)");

        notify.MapPost("messages", async (SendMessageRequest r, ICommandHandler<SendMessageCommand, MessageResponse> handler, CancellationToken ct) =>
                (await handler.Handle(new SendMessageCommand(r.ConversationId, r.RecipientId, r.Body, r.Priority), ct)).ToOk())
            .WithName("SendMessage")
            .WithSummary("إرسال رسالة لمحادثة أو لشخص (تُنشأ المحادثة تلقائياً)")
            .ProducesValidationProblem();

        notify.MapPost("conversations/{id:guid}/read", async (Guid id, ICommandHandler<MarkConversationReadCommand> handler, CancellationToken ct) =>
                (await handler.Handle(new MarkConversationReadCommand(id), ct)).ToNoContent())
            .WithName("MarkConversationRead")
            .WithSummary("تعليم المحادثة مقروءة");

        notify.MapGet("unread-count", async (IQueryHandler<GetUnreadCountQuery, int> handler, CancellationToken ct) =>
                (await handler.Handle(new GetUnreadCountQuery(), ct)).ToOk())
            .WithName("GetUnreadCount")
            .WithSummary("عدد الرسائل غير المقروءة (لعدّاد الرأس)");

        notify.MapPost("broadcasts", async (CreateBroadcastCommand command, ICommandHandler<CreateBroadcastCommand, Guid> handler, CancellationToken ct) =>
                (await handler.Handle(command, ct)).ToOk())
            .RequirePermission(Permissions.Notifications.Broadcast)
            .WithName("CreateBroadcast")
            .WithSummary("إرسال إعلان لجمهور ضمن نطاقك")
            .ProducesProblem(StatusCodes.Status403Forbidden);
    }
}
