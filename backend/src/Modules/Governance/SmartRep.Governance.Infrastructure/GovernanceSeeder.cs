using Microsoft.EntityFrameworkCore;
using SmartRep.Governance.Domain.Policies;
using SmartRep.Governance.Infrastructure.Persistence;
using SmartRep.SharedKernel.Policies;

namespace SmartRep.Governance.Infrastructure;

/// <summary>
/// يزرع السياسات الافتراضية الناقصة فقط، فلا تُمسح قيمة عدّلها المسؤول عند إعادة التشغيل.
/// وأي سياسة جديدة تُضاف إلى <see cref="PolicyKeys.Defaults"/> تظهر تلقائياً في أول تشغيل بعدها.
/// </summary>
public sealed class GovernanceSeeder(GovernanceDbContext db)
{
    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        var existingKeys = await db.SystemPolicies.IgnoreQueryFilters()
            .Select(p => p.Key)
            .ToListAsync(cancellationToken);

        var missing = PolicyKeys.Defaults.Where(d => !existingKeys.Contains(d.Key)).Select(SystemPolicy.Create);
        db.SystemPolicies.AddRange(missing);
        await db.SaveChangesAsync(cancellationToken);
    }
}
