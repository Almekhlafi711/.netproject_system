using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Infrastructure.Common.Persistence;
using SmartRep.Notifications.Application.Abstractions;
using SmartRep.Notifications.Domain.Alerts;
using SmartRep.Notifications.Domain.Conversations;
using SmartRep.Notifications.Domain.Notes;

namespace SmartRep.Notifications.Infrastructure.Persistence;

/// <summary>
/// قاعدة بيانات المراسلات والإشعارات (schema: notify).
/// لا مرشح نطاق هنا: الوصول لكل محادثة محكوم بكون المستخدم مشاركاً فيها، وتفحصه حالات الاستخدام.
/// </summary>
public sealed class NotificationsDbContext(DbContextOptions<NotificationsDbContext> options, ICurrentUser currentUser)
    : ModuleDbContext(options, currentUser), INotificationsDbContext
{
    public const string SchemaName = "notify";

    public override string Schema => SchemaName;

    public DbSet<Conversation> Conversations => Set<Conversation>();

    public DbSet<ConversationParticipant> Participants => Set<ConversationParticipant>();

    public DbSet<Message> Messages => Set<Message>();

    public DbSet<UserNotification> UserNotifications => Set<UserNotification>();

    public DbSet<PerformanceNote> PerformanceNotes => Set<PerformanceNote>();
}

internal sealed class ConversationConfiguration : IEntityTypeConfiguration<Conversation>
{
    public void Configure(EntityTypeBuilder<Conversation> builder)
    {
        builder.ToTable("Conversations");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Subject).HasMaxLength(200).IsRequired();
        builder.Property(c => c.Type).HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.Audience).HasConversion<string>().HasMaxLength(20);
        builder.HasIndex(c => new { c.CompanyId, c.LastMessageAtUtc });

        builder.HasMany(c => c.Participants).WithOne().HasForeignKey(p => p.ConversationId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(c => c.Participants).UsePropertyAccessMode(PropertyAccessMode.Field);

        // الرسائل الجديدة تُضاف عبر الجذر (NewMessages) وتُقرأ بالاستعلام المرقّم مباشرة من جدولها
        builder.HasMany(c => c.NewMessages).WithOne().HasForeignKey(m => m.ConversationId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(c => c.NewMessages).HasField("_messages").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class ParticipantConfiguration : IEntityTypeConfiguration<ConversationParticipant>
{
    public void Configure(EntityTypeBuilder<ConversationParticipant> builder)
    {
        builder.ToTable("ConversationParticipants");
        builder.HasKey(p => new { p.ConversationId, p.UserId });

        // «ما محادثاتي؟» أكثر سؤال يتكرر في المراسلات
        builder.HasIndex(p => p.UserId);
    }
}

internal sealed class MessageConfiguration : IEntityTypeConfiguration<Message>
{
    public void Configure(EntityTypeBuilder<Message> builder)
    {
        builder.ToTable("Messages");
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Body).HasMaxLength(Conversation.MaxBodyLength).IsRequired();
        builder.Property(m => m.Priority).HasConversion<string>().HasMaxLength(20);

        // يخدم: آخر رسالة، والترقيم بالمؤشر الزمني، وعدّ غير المقروء
        builder.HasIndex(m => new { m.ConversationId, m.SentAtUtc });
    }
}

internal sealed class UserNotificationConfiguration : IEntityTypeConfiguration<UserNotification>
{
    public void Configure(EntityTypeBuilder<UserNotification> builder)
    {
        builder.ToTable("UserNotifications");
        builder.HasKey(n => n.Id);
        builder.Property(n => n.Kind).HasMaxLength(40).IsRequired();
        builder.Property(n => n.Title).HasMaxLength(200).IsRequired();
        builder.Property(n => n.Body).HasMaxLength(1000).IsRequired();
        builder.Property(n => n.Level).HasMaxLength(10).IsRequired();
        builder.Property(n => n.Screen).HasMaxLength(60);
        builder.Property(n => n.ParamsJson).HasMaxLength(500);

        // «إشعاراتي غير المقروءة، الأحدث أولاً» أكثر استعلام يتكرر (مع كل فتح للجرس)
        builder.HasIndex(n => new { n.UserId, n.ReadAtUtc, n.CreatedAtUtc });
    }
}

internal sealed class PerformanceNoteConfiguration : IEntityTypeConfiguration<PerformanceNote>
{
    public void Configure(EntityTypeBuilder<PerformanceNote> builder)
    {
        builder.ToTable("PerformanceNotes");
        builder.HasKey(n => n.Id);
        builder.Property(n => n.RepName).HasMaxLength(200).IsRequired();
        builder.Property(n => n.AuthorName).HasMaxLength(200).IsRequired();
        builder.Property(n => n.Kind).HasConversion<string>().HasMaxLength(12);
        builder.Property(n => n.Topic).HasConversion<string>().HasMaxLength(16);
        builder.Property(n => n.Body).HasMaxLength(PerformanceNote.MaxBody).IsRequired();
        builder.Property(n => n.Reference).HasMaxLength(200);
        builder.Property(n => n.RepReply).HasMaxLength(PerformanceNote.MaxReply);
        builder.Property(n => n.ResolvedByName).HasMaxLength(200);
        builder.Property(n => n.Outcome).HasMaxLength(PerformanceNote.MaxReply);
        builder.Ignore(n => n.Status);

        // «ملاحظاتي» للمندوب، و«ملاحظات فريقي/فرعي» للمشرف والمدير
        builder.HasIndex(n => new { n.RepId, n.CreatedAtUtc });
        builder.HasIndex(n => new { n.CompanyId, n.BranchId, n.TeamId });
        builder.HasIndex(n => n.AuthorId);
    }
}
