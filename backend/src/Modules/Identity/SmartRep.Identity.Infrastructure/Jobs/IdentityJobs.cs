using Hangfire;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Identity.Application.Access;
using SmartRep.Identity.Application.Auth;

namespace SmartRep.Identity.Infrastructure.Jobs;

/// <summary>
/// مهام وحدة الهوية في Hangfire. تسجيل انتهاء الصلاحيات الإضافية كل ساعة لتبقى حالتها في القاعدة مطابقة للواقع؛
/// أما سقوطها من صلاحيات المستخدم فيحدث في لحظة انتهائها دون انتظار المهمة.
/// </summary>
public sealed class IdentityJobs(
    ICommandHandler<ExpirePermissionGrantsCommand, int> expireGrants,
    ICommandHandler<CleanupRefreshTokensCommand, int> cleanupTokens)
{
    [DisableConcurrentExecution(timeoutInSeconds: 600)]
    [AutomaticRetry(Attempts = 0)]
    public Task ExpirePermissionGrantsAsync(CancellationToken cancellationToken) =>
        expireGrants.Handle(new ExpirePermissionGrantsCommand(), cancellationToken);

    /// <summary>حذف توكنات التجديد المنتهية أو المبطلة منذ أكثر من 30 يوماً (D4).</summary>
    [DisableConcurrentExecution(timeoutInSeconds: 600)]
    [AutomaticRetry(Attempts = 0)]
    public Task CleanupRefreshTokensAsync(CancellationToken cancellationToken) =>
        cleanupTokens.Handle(new CleanupRefreshTokensCommand(), cancellationToken);
}
