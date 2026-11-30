using Hangfire;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Identity.Application.Access;

namespace SmartRep.Identity.Infrastructure.Jobs;

/// <summary>
/// مهام وحدة الهوية في Hangfire. تسجيل انتهاء الصلاحيات الإضافية كل ساعة لتبقى حالتها في القاعدة مطابقة للواقع؛
/// أما سقوطها من صلاحيات المستخدم فيحدث في لحظة انتهائها دون انتظار المهمة.
/// </summary>
public sealed class IdentityJobs(ICommandHandler<ExpirePermissionGrantsCommand, int> expireGrants)
{
    [DisableConcurrentExecution(timeoutInSeconds: 600)]
    [AutomaticRetry(Attempts = 0)]
    public Task ExpirePermissionGrantsAsync(CancellationToken cancellationToken) =>
        expireGrants.Handle(new ExpirePermissionGrantsCommand(), cancellationToken);
}
