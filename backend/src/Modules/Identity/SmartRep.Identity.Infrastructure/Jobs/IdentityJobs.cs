using Hangfire;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Identity.Application.Access;
using SmartRep.Identity.Application.Auth;

namespace SmartRep.Identity.Infrastructure.Jobs;

/// <summary>
/// مهام وحدة الهوية في Hangfire. تسجيل انتهاء الصلاحيات الإضافية كل ساعة لتبقى حالتها في القاعدة مطابقة للواقع؛
/// أما سقوطها من صلاحيات المستخدم فيحدث في لحظة انتهائها دون انتظار المهمة. وحذف محاولات الدخول الأقدم من مدة
/// الاحتفاظ ليلاً (F1.5).
/// </summary>
public sealed class IdentityJobs(
    ICommandHandler<ExpirePermissionGrantsCommand, int> expireGrants,
    ICommandHandler<PurgeSignInEventsCommand, int> purgeSignInEvents)
{
    [DisableConcurrentExecution(timeoutInSeconds: 600)]
    [AutomaticRetry(Attempts = 0)]
    public Task ExpirePermissionGrantsAsync(CancellationToken cancellationToken) =>
        expireGrants.Handle(new ExpirePermissionGrantsCommand(), cancellationToken);

    [DisableConcurrentExecution(timeoutInSeconds: 600)]
    [AutomaticRetry(Attempts = 0)]
    public Task PurgeSignInEventsAsync(CancellationToken cancellationToken) =>
        purgeSignInEvents.Handle(new PurgeSignInEventsCommand(), cancellationToken);
}
