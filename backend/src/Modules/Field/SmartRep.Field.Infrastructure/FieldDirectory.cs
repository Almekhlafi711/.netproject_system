using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Field.Domain.Trips;
using SmartRep.Field.Domain.Visits;
using SmartRep.Field.Infrastructure.Persistence;
using SmartRep.SharedKernel.Contracts;

namespace SmartRep.Field.Infrastructure;

/// <summary>تنفيذ عقد <see cref="IFieldDirectory"/>: حالة رحلة المندوب وزيارته المفتوحة للوحدات الأخرى (BR-10).</summary>
internal sealed class FieldDirectory(FieldDbContext db) : IFieldDirectory
{
    public Task<bool> HasOpenTripAsync(Guid repId, CancellationToken cancellationToken) =>
        db.Trips.IgnoreQueryFilters([QueryFilters.DataScope]).AnyAsync(t => t.RepId == repId && t.Status == TripStatus.Open, cancellationToken);

    public Task<OpenVisit?> GetOpenVisitAsync(Guid repId, CancellationToken cancellationToken) =>
        db.Visits.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking()
            .Where(v => v.RepId == repId && v.Status == VisitStatus.Open)
            .OrderByDescending(v => v.CheckInAtUtc)
            .Select(v => new OpenVisit(v.Id, v.TripId, v.CustomerId, v.CustomerName, v.CheckInAtUtc, v.WithinGeofence))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<TripClosedEvent>> GetClosedTripFactsAsync(Guid companyId, CancellationToken cancellationToken)
    {
        var trips = await db.Trips.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking()
            .Where(t => t.CompanyId == companyId && t.Status == TripStatus.Closed)
            .OrderBy(t => t.Date)
            .ToListAsync(cancellationToken);
        var tripIds = trips.Select(t => t.Id).ToList();
        var visits = (await db.Visits.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking()
                .Where(v => tripIds.Contains(v.TripId))
                .Select(v => new { v.TripId, Fact = new VisitFact(v.Id, v.CustomerId, v.CustomerName, v.DurationMinutes ?? 0) })
                .ToListAsync(cancellationToken))
            .ToLookup(v => v.TripId, v => v.Fact);
        return trips.Select(t => t.ClosedFact(visits[t.Id].ToList())).ToList();
    }
}
