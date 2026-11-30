using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Identity.Application.Abstractions;
using SmartRep.Identity.Domain.Access;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Identity.Application.Access;

/// <summary>
/// المهمة الدورية: تسجّل المنح السارية التي تجاوزت مدتها «منتهية». ليست شرطاً لدقة الصلاحيات (الحساب يُسقطها
/// في لحظتها، والتوكن لا يتجاوز أقرب نهاية مدة)، بل لتبقى حالتها في القاعدة وسجل التدقيق مطابقة للواقع.
/// </summary>
public sealed record ExpirePermissionGrantsCommand : ICommand<int>;

internal sealed class ExpirePermissionGrantsHandler(IIdentityDbContext db, TimeProvider timeProvider)
    : ICommandHandler<ExpirePermissionGrantsCommand, int>
{
    private const int BatchSize = 500;

    public async Task<Result<int>> Handle(ExpirePermissionGrantsCommand command, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var total = 0;
        while (true)
        {
            var due = await db.PermissionGrants
                .Where(g => g.Status == PermissionGrantStatus.Active && g.ExpiresAtUtc != null && g.ExpiresAtUtc <= now)
                .OrderBy(g => g.ExpiresAtUtc)
                .Take(BatchSize)
                .ToListAsync(cancellationToken);
            if (due.Count == 0)
            {
                return total;
            }

            total += due.Count(g => g.Expire(now));
            await db.SaveChangesAsync(cancellationToken);
        }
    }
}
