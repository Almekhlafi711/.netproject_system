using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Identity.Application.Abstractions;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Identity.Application.Auth;

/// <summary>
/// D4 (الوحدة 2): حذف توكنات التجديد المنتهية أو المبطلة منذ أكثر من <see cref="RetentionDays"/> يوماً، فلا يكبر الجدول بلا
/// حد. لا أثر على الأمان: التوكن المنتهي أو المبطل لا يُقبل أصلاً، وكشف إعادة الاستخدام يعمل على العائلات الحية (عمر
/// التجديد أيام)، وأحداث الدخول تبقى في سجل التدقيق.
/// </summary>
public sealed record CleanupRefreshTokensCommand : ICommand<int>
{
    public const int RetentionDays = 30;
}

internal sealed class CleanupRefreshTokensHandler(IIdentityDbContext db, TimeProvider timeProvider) : ICommandHandler<CleanupRefreshTokensCommand, int>
{
    public async Task<Result<int>> Handle(CleanupRefreshTokensCommand command, CancellationToken cancellationToken)
    {
        var cutoff = timeProvider.GetUtcNow().UtcDateTime.AddDays(-CleanupRefreshTokensCommand.RetentionDays);
        return await db.RefreshTokens
            .Where(t => t.ExpiresAtUtc < cutoff || t.RevokedAtUtc < cutoff)
            .ExecuteDeleteAsync(cancellationToken);
    }
}
