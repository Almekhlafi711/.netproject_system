using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Notifications.Domain.Alerts;
using SmartRep.Notifications.Domain.Conversations;
using SmartRep.Notifications.Domain.Notes;

namespace SmartRep.Notifications.Application.Abstractions;

/// <summary>جداول وحدة المراسلات التي تحتاجها حالات الاستخدام.</summary>
public interface INotificationsDbContext : IUnitOfWork
{
    DbSet<Conversation> Conversations { get; }

    DbSet<ConversationParticipant> Participants { get; }

    DbSet<Message> Messages { get; }

    DbSet<UserNotification> UserNotifications { get; }

    DbSet<PerformanceNote> PerformanceNotes { get; }
}
