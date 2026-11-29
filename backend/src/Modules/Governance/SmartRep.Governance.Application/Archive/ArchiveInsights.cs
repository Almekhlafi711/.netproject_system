using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Governance.Application.Abstractions;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Governance.Application.Archive;

public sealed record TypeCount(string Type, int Count);

public sealed record DayCount(DateOnly Date, int Count);

public sealed record RecentVersion(Guid RecordId, string Title, int Version, string Reason, string ByName, DateTime AtUtc, bool IsOverride);

/// <summary>مؤشرات لوحة المعلومات: التوزيع حسب النوع، النشاط اليومي، وآخر التغييرات.</summary>
public sealed record ArchiveInsights(IReadOnlyList<TypeCount> ByType, IReadOnlyList<DayCount> Activity, IReadOnlyList<RecentVersion> Recent);

public sealed record GetArchiveInsightsQuery(int Days = 14) : IQuery<ArchiveInsights>;

internal sealed class GetArchiveInsightsHandler(IGovernanceDbContext db, TimeProvider time)
    : IQueryHandler<GetArchiveInsightsQuery, ArchiveInsights>
{
    public async Task<Result<ArchiveInsights>> Handle(GetArchiveInsightsQuery query, CancellationToken cancellationToken)
    {
        var days = Math.Clamp(query.Days, 7, 90);
        var today = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
        var since = today.AddDays(-(days - 1)).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);

        // السجلات تمر بمرشح النطاق، والنسخ تُقرأ عبر الربط معها فتلتزم بنفس النطاق
        var records = db.ArchiveRecords.AsNoTracking();

        var byType = await records
            .GroupBy(r => r.DocumentType)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        var versions = from v in db.ArchiveVersions.AsNoTracking()
                       join r in records on v.RecordId equals r.Id
                       select new { v, r.Title };

        var recentDays = await versions
            .Where(x => x.v.AtUtc >= since)
            .Select(x => x.v.AtUtc)
            .ToListAsync(cancellationToken);

        // سلسلة أيام كاملة (الأيام بلا نشاط = صفر) ليكون الرسم البياني متصلاً
        var perDay = recentDays.GroupBy(d => DateOnly.FromDateTime(d)).ToDictionary(g => g.Key, g => g.Count());
        var activity = Enumerable.Range(0, days)
            .Select(i => today.AddDays(-(days - 1) + i))
            .Select(d => new DayCount(d, perDay.GetValueOrDefault(d)))
            .ToList();

        var recent = await versions
            .OrderByDescending(x => x.v.AtUtc)
            .Take(8)
            .Select(x => new RecentVersion(x.v.RecordId, x.Title, x.v.Version, x.v.Reason, x.v.ByName, x.v.AtUtc, x.v.IsOverride))
            .ToListAsync(cancellationToken);

        return new ArchiveInsights(
            byType.OrderByDescending(t => t.Count).Select(t => new TypeCount(t.Key.ToString(), t.Count)).ToList(),
            activity,
            recent);
    }
}
