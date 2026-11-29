using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using SmartRep.Infrastructure.Common.Persistence.Outbox;
using SmartRep.SharedKernel.Domain;

namespace SmartRep.Infrastructure.Common.Persistence.Interceptors;

/// <summary>
/// يجمع أحداث النطاق التي رفعتها الكيانات أثناء الطلب، ويحوّلها إلى رسائل Outbox
/// تُحفظ في نفس المعاملة. بعدها تعالجها <see cref="Outbox.OutboxProcessor{TContext}"/> في الخلفية.
/// </summary>
public sealed class InsertOutboxMessagesInterceptor : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        InsertOutboxMessages(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        InsertOutboxMessages(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private static void InsertOutboxMessages(DbContext? context)
    {
        if (context is not IModuleDbContext moduleContext)
        {
            return;
        }

        var messages = context.ChangeTracker.Entries<Entity>()
            .Select(e => e.Entity)
            .SelectMany(entity =>
            {
                var events = entity.DomainEvents.ToList();
                entity.ClearDomainEvents();
                return events;
            })
            .Select(domainEvent => new OutboxMessage
            {
                Id = domainEvent.EventId,
                OccurredOnUtc = domainEvent.OccurredOnUtc,
                Type = domainEvent.GetType().AssemblyQualifiedName!,

                // نُسلسل بالنوع الفعلي للحدث (لا بالواجهة) حتى لا تضيع خصائصه
                Content = JsonSerializer.Serialize(domainEvent, domainEvent.GetType()),
            })
            .ToList();

        moduleContext.OutboxMessages.AddRange(messages);
    }
}
