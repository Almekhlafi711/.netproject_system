using FluentValidation;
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
// إرسال الرسائل، تعليم القراءة، وإنشاء الإعلانات.
// ============================================================================

/// <summary>
/// إرسال رسالة: إما إلى محادثة قائمة (ConversationId) أو إلى شخص (RecipientId)،
/// وفي الحالة الثانية تُنشأ المحادثة الثنائية إن لم تكن موجودة، فلا تتكرر محادثتان لنفس الشخصين.
/// </summary>
public sealed record SendMessageCommand(Guid? ConversationId, Guid? RecipientId, string Body, MessagePriority Priority = MessagePriority.Normal)
    : ICommand<MessageResponse>;

internal sealed class SendMessageValidator : AbstractValidator<SendMessageCommand>
{
    public SendMessageValidator()
    {
        RuleFor(c => c.Body).NotEmpty().WithMessage("نص الرسالة مطلوب.").MaximumLength(Conversation.MaxBodyLength);
        RuleFor(c => c).Must(c => c.ConversationId.HasValue ^ c.RecipientId.HasValue)
            .WithMessage("حدد المحادثة أو المستلم (أحدهما فقط).");
        RuleFor(c => c.Priority).IsInEnum();
    }
}

internal sealed class SendMessageHandler(
    INotificationsDbContext db,
    IUserDirectory directory,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IMessagingRealtime realtime) : ICommandHandler<SendMessageCommand, MessageResponse>
{
    public async Task<Result<MessageResponse>> Handle(SendMessageCommand command, CancellationToken cancellationToken)
    {
        var me = currentUser.UserId;
        var now = timeProvider.GetUtcNow().UtcDateTime;
        Conversation? conversation;

        if (command.ConversationId is { } conversationId)
        {
            conversation = await db.Conversations.Include(c => c.Participants)
                .FirstOrDefaultAsync(c => c.Id == conversationId, cancellationToken);
            if (conversation is null || !conversation.IsParticipant(me))
            {
                return NotificationsErrors.ConversationNotFound;
            }
        }
        else
        {
            var recipientId = command.RecipientId!.Value;
            if (recipientId == me)
            {
                return NotificationsErrors.CannotMessageSelf;
            }

            // المستلم يجب أن يكون مستخدماً نشطاً في نفس الشركة
            var found = await directory.GetUsersAsync([recipientId], cancellationToken);
            var recipient = found.Count > 0 ? found[0] : null;
            var companyId = currentUser.Scope.CompanyId;
            if (recipient is not { IsActive: true } || companyId is null)
            {
                return NotificationsErrors.RecipientNotFound;
            }

            var existingId = await (
                from a in db.Participants
                join c in db.Conversations on a.ConversationId equals c.Id
                where a.UserId == me && c.Type == ConversationType.Direct
                      && db.Participants.Any(b => b.ConversationId == c.Id && b.UserId == recipientId)
                select (Guid?)c.Id).FirstOrDefaultAsync(cancellationToken);

            if (existingId is { } id)
            {
                conversation = await db.Conversations.Include(c => c.Participants).FirstAsync(c => c.Id == id, cancellationToken);
            }
            else
            {
                conversation = Conversation.StartDirect(companyId.Value, me, recipientId, now);
                db.Conversations.Add(conversation);
            }
        }

        var posted = conversation.Post(me, command.Body, command.Priority, now);
        if (posted.IsFailure)
        {
            return posted.Error;
        }

        await db.SaveChangesAsync(cancellationToken);

        var message = posted.Value;
        var response = new MessageResponse(
            message.Id, conversation.Id, me, currentUser.FullName ?? string.Empty, message.Body,
            message.Priority.ToString(), message.SentAtUtc, IsMine: true, IsRead: false);

        // دفع لحظي لكل الأطراف (ولتبويبات المرسل الأخرى) بعد نجاح الحفظ
        await realtime.MessagePostedAsync(conversation.Participants.Select(p => p.UserId).ToList(), response, cancellationToken);
        return response;
    }
}

// ---------------------------------------------------------------------------

public sealed record MarkConversationReadCommand(Guid ConversationId) : ICommand;

internal sealed class MarkConversationReadHandler(
    INotificationsDbContext db, ICurrentUser currentUser, TimeProvider timeProvider, IMessagingRealtime realtime)
    : ICommandHandler<MarkConversationReadCommand>
{
    public async Task<Result> Handle(MarkConversationReadCommand command, CancellationToken cancellationToken)
    {
        var me = currentUser.UserId;
        var participants = await db.Participants.AsNoTracking()
            .Where(p => p.ConversationId == command.ConversationId)
            .Select(p => p.UserId)
            .ToListAsync(cancellationToken);
        if (!participants.Contains(me))
        {
            return Result.Failure(NotificationsErrors.ConversationNotFound);
        }

        // تحديث مباشر لسطر المشارك دون تحميل المحادثة كاملة (عملية متكررة جداً)
        var now = timeProvider.GetUtcNow().UtcDateTime;
        await db.Participants
            .Where(p => p.ConversationId == command.ConversationId && p.UserId == me)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.LastReadAtUtc, now), cancellationToken);

        // المرسل يرى علامة ✓✓ تتحول للأزرق لحظياً
        await realtime.ConversationReadAsync(participants.Where(p => p != me).ToList(), command.ConversationId, me, now, cancellationToken);
        return Result.Success();
    }
}

// ---------------------------------------------------------------------------

/// <summary>
/// إعلان لجمهور. النطاق يحدد من يمكن مخاطبته (FR-39: «إشعارات حسب الحدث والنطاق»):
/// المشرف ← فريقه، مدير المبيعات ← فرعه، المدير العام/المالي ← الشركة.
/// إن لم تُحدد أسماء، يُرسل لكل الجمهور المختار.
/// </summary>
public sealed record CreateBroadcastCommand(
    string Subject,
    string Body,
    MessagePriority Priority,
    BroadcastAudience Audience,
    IReadOnlyList<Guid>? RecipientIds) : ICommand<Guid>;

internal sealed class CreateBroadcastValidator : AbstractValidator<CreateBroadcastCommand>
{
    public CreateBroadcastValidator()
    {
        RuleFor(c => c.Subject).NotEmpty().WithMessage("عنوان الإعلان مطلوب.").MaximumLength(200);
        RuleFor(c => c.Body).NotEmpty().WithMessage("نص الإعلان مطلوب.").MaximumLength(Conversation.MaxBodyLength);
        RuleFor(c => c.Audience).IsInEnum();
        RuleFor(c => c.Priority).IsInEnum();
        RuleFor(c => c.RecipientIds).NotEmpty().When(c => c.Audience == BroadcastAudience.Selected)
            .WithMessage("اختر المستلمين.");
    }
}

internal sealed class CreateBroadcastHandler(
    INotificationsDbContext db,
    IUserDirectory directory,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IMessagingRealtime realtime) : ICommandHandler<CreateBroadcastCommand, Guid>
{
    public async Task<Result<Guid>> Handle(CreateBroadcastCommand command, CancellationToken cancellationToken)
    {
        var scope = currentUser.Scope;
        if (scope.CompanyId is not { } companyId)
        {
            return NotificationsErrors.RecipientsOutOfScope;
        }

        var companyUsers = await directory.GetCompanyUsersAsync(companyId, cancellationToken);

        // من يقع ضمن نطاق المرسل أصلاً؟
        var inScope = companyUsers.Where(u => scope.Level switch
        {
            ScopeLevel.Company => true,
            ScopeLevel.Branch => u.BranchId == scope.BranchId,
            ScopeLevel.Team => u.TeamId == scope.TeamId,
            _ => false,
        }).ToList();

        // الجمهور المطلوب يجب ألا يتجاوز نطاق المرسل
        var audienceAllowed = command.Audience switch
        {
            BroadcastAudience.Company => scope.Level == ScopeLevel.Company,
            BroadcastAudience.Branch => scope.Level is ScopeLevel.Company or ScopeLevel.Branch,
            BroadcastAudience.Team => scope.Level is ScopeLevel.Company or ScopeLevel.Branch or ScopeLevel.Team,
            _ => true,
        };
        if (!audienceAllowed)
        {
            return NotificationsErrors.RecipientsOutOfScope;
        }

        List<Guid> recipients;
        if (command.RecipientIds is { Count: > 0 } selected)
        {
            var allowed = inScope.Select(u => u.Id).ToHashSet();
            if (selected.Any(id => !allowed.Contains(id)))
            {
                return NotificationsErrors.RecipientsOutOfScope;
            }

            recipients = selected.Distinct().ToList();
        }
        else
        {
            recipients = command.Audience switch
            {
                BroadcastAudience.Team => inScope.Where(u => scope.TeamId is null || u.TeamId == scope.TeamId).Select(u => u.Id).ToList(),
                BroadcastAudience.Branch => inScope.Where(u => scope.BranchId is null || u.BranchId == scope.BranchId).Select(u => u.Id).ToList(),
                _ => inScope.Select(u => u.Id).ToList(),
            };
        }

        recipients.Remove(currentUser.UserId);
        if (recipients.Count == 0)
        {
            return NotificationsErrors.NoRecipients;
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var conversation = Conversation.StartBroadcast(companyId, currentUser.UserId, command.Subject, command.Audience, recipients, now);
        var posted = conversation.Post(currentUser.UserId, command.Body, command.Priority, now);
        if (posted.IsFailure)
        {
            return posted.Error;
        }

        db.Conversations.Add(conversation);
        await db.SaveChangesAsync(cancellationToken);

        var message = posted.Value;
        await realtime.MessagePostedAsync(
            recipients,
            new MessageResponse(message.Id, conversation.Id, currentUser.UserId, currentUser.FullName ?? string.Empty, message.Body,
                message.Priority.ToString(), message.SentAtUtc, IsMine: false, IsRead: false),
            cancellationToken);
        return conversation.Id;
    }
}
