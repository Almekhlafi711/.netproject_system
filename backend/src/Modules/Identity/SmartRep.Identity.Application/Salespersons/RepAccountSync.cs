using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Identity.Application.Abstractions;
using SmartRep.Identity.Application.Staffing;
using SmartRep.Identity.Domain.Salespersons;
using SmartRep.SharedKernel.Contracts;

namespace SmartRep.Identity.Application.Salespersons;

/// <summary>
/// أثر الـ ERP على حساب المندوب المربوط (الوحدة 2):
///  - D3: أوقفه الـ ERP ← يُعطَّل الحساب فوراً وتُبطل توكناته ويُنبَّه مشرفه ومدير فرعه.
///  - D2: نقله الـ ERP إلى فرع آخر ← يلحق الحساب بالفرع ويخرج من فريقه القديم؛ وإن كانت رحلته مفتوحة يسري ذلك عند
///    إغلاقها (يُعاد التطبيق من حدث إغلاق الرحلة). المستندات المنشأة قبل النقل تبقى بفرعها لأنها تحفظ فرعها عند إنشائها.
///  - الاسم يتبع الـ ERP.
/// إعادة تفعيل المندوب في الـ ERP لا تفعّل الحساب تلقائياً: يعيده مسؤول النظام عمداً.
/// يعدّل الكيانات المتتبَّعة ولا يحفظ؛ المستدعي يحفظ ثم يجدد جلسة الحساب المعاد.
/// </summary>
public sealed class RepAccountSync(IIdentityDbContext db, StaffingService staffing, IFieldDirectory field, TimeProvider time)
{
    public const string ErpActor = "مزامنة الـ ERP";

    /// <returns>معرّف الحساب الذي تغيّر نطاقه أو حالته (تُبطل جلساته بعد الحفظ)، أو null.</returns>
    public async Task<Guid?> ApplyAsync(Salesperson salesperson, SalespersonChange change, CancellationToken cancellationToken)
    {
        if (salesperson.UserId is not { } userId)
        {
            return null;
        }

        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null)
        {
            return null;
        }

        user.FullName = salesperson.Name;

        if (change.Deactivated && user.IsActive)
        {
            var now = time.GetUtcNow().UtcDateTime;
            user.IsActive = false;
            var tokens = await db.RefreshTokens.Where(t => t.UserId == userId && t.RevokedAtUtc == null).ToListAsync(cancellationToken);
            foreach (var token in tokens)
            {
                token.Revoke(now, "erp-deactivated");
            }

            salesperson.RecordAccountDisabled(user.Id, user.TeamId);
            user.SecurityStamp = Guid.NewGuid().ToString("N");
            return user.Id;
        }

        if (!user.IsActive || !salesperson.IsActive || user.BranchId == salesperson.BranchId
            || await field.HasOpenTripAsync(user.Id, cancellationToken))
        {
            return null;
        }

        var fromBranch = user.BranchId ?? Guid.Empty;
        staffing.ChangeTeamBySystem(user, null, StaffingKinds.Rep, ErpActor, "نقل الـ ERP للمندوب إلى فرع آخر");
        user.BranchId = salesperson.BranchId;
        salesperson.RecordAccountMoved(user.Id, fromBranch);
        user.SecurityStamp = Guid.NewGuid().ToString("N");
        return user.Id;
    }
}
