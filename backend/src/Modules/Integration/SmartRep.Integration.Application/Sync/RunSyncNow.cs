using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Integration.Application.Abstractions;
using SmartRep.Integration.Domain;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Integration.Application.Sync;

/// <summary>ما وُضع في طابور المهام.</summary>
public sealed record SyncQueued(string? Feed, string Message);

/// <summary>تشغيل يدوي فوري لمسار، أو لكل المسارات بالترتيب إن لم يُحدد مسار، لشركة المستخدم.</summary>
public sealed record RunSyncNowCommand(string? Feed) : ICommand<SyncQueued>;

internal sealed class RunSyncNowHandler(IIntegrationDbContext db, SyncOrchestrator orchestrator, ISyncJobScheduler scheduler, ICurrentUser user)
    : ICommandHandler<RunSyncNowCommand, SyncQueued>
{
    public async Task<Result<SyncQueued>> Handle(RunSyncNowCommand command, CancellationToken cancellationToken)
    {
        var companyId = user.Scope.CompanyId ?? Guid.Empty;
        var triggeredBy = user.FullName ?? user.UserName ?? "مستخدم";

        if (command.Feed is { } feed)
        {
            if (orchestrator.Find(feed) is null)
            {
                return IntegrationErrors.FeedNotFound;
            }

            var disabled = await db.SyncStates.AnyAsync(s => s.CompanyId == companyId && s.Feed == feed && !s.IsEnabled, cancellationToken);
            if (disabled)
            {
                return IntegrationErrors.FeedDisabled;
            }
        }

        scheduler.Enqueue(companyId, command.Feed, triggeredBy);
        return new SyncQueued(command.Feed, command.Feed is null
            ? "بدأت مزامنة كل المسارات بالترتيب؛ تابع النتيجة في سجل التشغيلات."
            : "بدأت المزامنة؛ تابع النتيجة في سجل التشغيلات.");
    }
}
