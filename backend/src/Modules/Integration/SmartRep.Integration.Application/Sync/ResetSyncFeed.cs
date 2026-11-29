using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Integration.Application.Abstractions;
using SmartRep.Integration.Domain;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Integration.Application.Sync;

/// <summary>
/// إعادة مسار إلى البداية: التشغيل التالي يجلب كل السجلات لا ما تغيّر فقط. يُستخدم بعد تصحيح بيانات في نظام الشركة
/// أو ربط نظام جديد. آمن لأن التطبيق آمن للتكرار: ما لم يتغير يُحسب «دون تغيير» ولا يُكتب.
/// </summary>
public sealed record ResetSyncFeedCommand(string Feed) : ICommand;

internal sealed class ResetSyncFeedHandler(IIntegrationDbContext db, SyncOrchestrator orchestrator, ICurrentUser user)
    : ICommandHandler<ResetSyncFeedCommand>
{
    public async Task<Result> Handle(ResetSyncFeedCommand command, CancellationToken cancellationToken)
    {
        if (orchestrator.Find(command.Feed) is null)
        {
            return Result.Failure(IntegrationErrors.FeedNotFound);
        }

        var companyId = user.Scope.CompanyId ?? Guid.Empty;
        var state = await db.SyncStates.FirstOrDefaultAsync(s => s.CompanyId == companyId && s.Feed == command.Feed, cancellationToken);
        if (state is not null)
        {
            state.ResetWatermark();
            await db.SaveChangesAsync(cancellationToken);
        }

        return Result.Success();
    }
}
