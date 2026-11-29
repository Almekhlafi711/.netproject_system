using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Profitability.Application.Engine;
using SmartRep.Profitability.Domain.Costs;
using SmartRep.Profitability.Infrastructure.Persistence;

namespace SmartRep.Profitability.Infrastructure;

/// <summary>
/// الزرع الأولي للربحية: نسخة أولى من كل معامل تكلفة بقيمته الافتراضية (يعدّلها المدير المالي لاحقاً بنسخ جديدة)،
/// ثم الاحتساب الأولي لربحية العمليات السابقة بالمحرك نفسه.
/// </summary>
public sealed class ProfitabilitySeeder(ProfitabilityDbContext db, ProfitBackfill backfill, TimeProvider time)
{
    public async Task SeedParametersAsync(Guid companyId, bool demoHistory, CancellationToken cancellationToken)
    {
        var existing = await db.CostParameters.IgnoreQueryFilters([QueryFilters.DataScope])
            .Where(p => p.CompanyId == companyId).Select(p => p.Key).Distinct().ToListAsync(cancellationToken);
        var today = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime.AddHours(3));
        var start = new DateOnly(today.Year - 1, 1, 1);

        // فصل الهيكل الإداري: قاعدة أُنشئت حين كانت «حصة الإشراف» تجمع المشرف والمدير ودعم المنطقة في رقم واحد.
        // يبقى الماضي على حاله (BR-14): المدير ودعم المنطقة صفر قبل اليوم (فقيمتهما داخل حصة الإشراف القديمة)،
        // ومن اليوم تُفصل الحصص الثلاث بقيمها، فلا تُحمَّل التكلفة مرتين ويبقى مجموعها كما كان.
        if (existing.Contains(CostKeys.SupervisionShare) && !existing.Contains(CostKeys.ManagementShare))
        {
            var current = await db.CostParameters.IgnoreQueryFilters([QueryFilters.DataScope])
                .Where(p => p.CompanyId == companyId && p.Key == CostKeys.SupervisionShare && p.EffectiveTo == null)
                .FirstOrDefaultAsync(cancellationToken);
            var total = current?.Value ?? 0;
            var parts = CostKeys.All.Where(d => d.Key is CostKeys.SupervisionShare or CostKeys.ManagementShare or CostKeys.RegionSupport).ToList();
            var defaultsSum = parts.Sum(d => d.Default);
            foreach (var def in parts.Where(d => d.Key != CostKeys.SupervisionShare))
            {
                var before = CostParameter.Create(companyId, def.Key, 0, start, "النظام", "مشمولة قبل الفصل في حصة الإشراف").Value;
                before.CloseBefore(today);
                db.CostParameters.Add(before);
                db.CostParameters.Add(CostParameter.Create(companyId, def.Key, Math.Round(total * def.Default / defaultsSum, 0), today, "النظام",
                    "فصل الهيكل الإداري: نصيبها من حصة الإشراف السابقة").Value);
                existing.Add(def.Key);
            }

            if (current is not null && current.EffectiveFrom < today)
            {
                current.CloseBefore(today);
                var supervision = parts.Single(d => d.Key == CostKeys.SupervisionShare);
                db.CostParameters.Add(CostParameter.Create(companyId, CostKeys.SupervisionShare, Math.Round(total * supervision.Default / defaultsSum, 0), today, "النظام",
                    "فصل الهيكل الإداري: حصة المشرف المباشر وحده").Value);
            }
        }

        foreach (var def in CostKeys.All.Where(d => !existing.Contains(d.Key)))
        {
            // في البيانات التجريبية: سعر الوقود ارتفع قبل شهر، فتظهر نسختان والقيود القديمة باقية على سعرها (BR-14)
            if (demoHistory && def.Key == CostKeys.FuelPrice)
            {
                var old = CostParameter.Create(companyId, def.Key, 1_100, start, "المدير المالي", "سعر الوقود قبل الزيادة").Value;
                var raisedFrom = today.AddDays(-30);
                old.CloseBefore(raisedFrom);
                db.CostParameters.Add(old);
                db.CostParameters.Add(CostParameter.Create(companyId, def.Key, def.Default, raisedFrom, "المدير المالي", "زيادة سعر الوقود الرسمية").Value);
                continue;
            }

            db.CostParameters.Add(CostParameter.Create(companyId, def.Key, def.Default, start, "النظام (قيمة افتراضية)", null).Value);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>الاحتساب الأولي لما لم يُحتسب من العمليات السابقة (آمن للتكرار).</summary>
    public Task<int> BackfillAsync(Guid companyId, CancellationToken cancellationToken) =>
        backfill.RunAsync(
            companyId,
            async () =>
            {
                await db.SaveChangesAsync(cancellationToken);
                db.ChangeTracker.Clear();
            },
            cancellationToken);
}
