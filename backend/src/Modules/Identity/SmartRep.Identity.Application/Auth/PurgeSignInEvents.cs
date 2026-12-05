using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Auditing;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Policies;
using SmartRep.Identity.Application.Abstractions;
using SmartRep.Identity.Domain.SignIns;
using SmartRep.SharedKernel.Policies;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Identity.Application.Auth;

/// <summary>حذف محاولات الدخول الأقدم من مدة الاحتفاظ (سياسة، الافتراضي 12 شهراً). يعيد عدد المحذوف.</summary>
public sealed record PurgeSignInEventsCommand : ICommand<int>;

internal sealed class PurgeSignInEventsHandler(IIdentityDbContext db, IAuditTrail audit, IPolicyProvider policies, TimeProvider timeProvider)
    : ICommandHandler<PurgeSignInEventsCommand, int>
{
    /// <summary>دفعات صغيرة: تقصير مدة الاحتفاظ دفعة واحدة لا يقفل الجدول على محاولات الدخول الجارية.</summary>
    private const int BatchSize = 5_000;

    public async Task<Result<int>> Handle(PurgeSignInEventsCommand command, CancellationToken cancellationToken)
    {
        var months = await policies.GetIntAsync(PolicyKeys.SignInEventsRetentionMonths, 12, cancellationToken);
        var cutoff = timeProvider.GetUtcNow().UtcDateTime.AddMonths(-months);

        // حذف مباشر في القاعدة دون تحميل: نسخة كل محاولة باقية في سجل التدقيق (Ledger) منذ كتابتها. والحذف نفسه لا يمر
        // بالمعترض، فتكتب كل دفعة سطرها (العدد والحد) في معاملتها (F3.12)
        int deleted = 0, batch;
        do
        {
            batch = (await db.InTransactionAsync(() => DeleteBatchAsync(cutoff, months, cancellationToken), cancellationToken)).Value;
            deleted += batch;
        }
        while (batch == BatchSize);

        return deleted;
    }

    private async Task<Result<int>> DeleteBatchAsync(DateTime cutoff, int months, CancellationToken cancellationToken)
    {
        var count = await db.SignInEvents.Where(e => e.CreatedAtUtc < cutoff).Take(BatchSize).ExecuteDeleteAsync(cancellationToken);
        if (count > 0)
        {
            db.AuditEntries.Add(audit.Bulk("identity", nameof(SignInEvent), AuditActions.BulkDelete, new Dictionary<string, object?>
            {
                ["Deleted"] = count,
                ["OlderThanUtc"] = cutoff,
                ["RetentionMonths"] = months,
            }));
            await db.SaveChangesAsync(cancellationToken);
        }

        return count;
    }
}
