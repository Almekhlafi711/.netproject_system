using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Integration.Application.Abstractions;
using SmartRep.Integration.Domain;
using SmartRep.Integration.Domain.Sync;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Integration.Application.Sync;

/// <summary>
/// تفعيل مسار أو إيقافه (مثلاً أثناء صيانة نظام الشركة، أو قبل ربط نظام جديد). الإيقاف لا يحذف شيئاً: النسخة المحلية
/// تبقى ونقطة المزامنة كما هي، والتفعيل يكمل من حيث توقف.
/// </summary>
public sealed record SetSyncFeedEnabledCommand(string Feed, bool IsEnabled) : ICommand;

internal sealed class SetSyncFeedEnabledHandler(IIntegrationDbContext db, SyncOrchestrator orchestrator, ICurrentUser user)
    : ICommandHandler<SetSyncFeedEnabledCommand>
{
    public async Task<Result> Handle(SetSyncFeedEnabledCommand command, CancellationToken cancellationToken)
    {
        var feed = orchestrator.Find(command.Feed);
        if (feed is null)
        {
            return Result.Failure(IntegrationErrors.FeedNotFound);
        }

        var companyId = user.Scope.CompanyId ?? Guid.Empty;
        var state = await db.SyncStates.FirstOrDefaultAsync(s => s.CompanyId == companyId && s.Feed == feed.Name, cancellationToken);
        if (state is null)
        {
            state = SyncState.Create(companyId, feed.Name, feed.SourceSystem);
            db.SyncStates.Add(state);
        }

        state.SetEnabled(command.IsEnabled);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
