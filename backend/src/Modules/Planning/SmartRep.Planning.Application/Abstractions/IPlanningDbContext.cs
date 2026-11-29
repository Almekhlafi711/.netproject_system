using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Planning.Domain.RoutePlans;
using SmartRep.Planning.Domain.Targets;

namespace SmartRep.Planning.Application.Abstractions;

/// <summary>جداول وحدة التخطيط. كل الاستعلامات تمر بمرشح نطاق البيانات (المندوب يرى خططه فقط...).</summary>
public interface IPlanningDbContext : IUnitOfWork
{
    DbSet<RoutePlan> RoutePlans { get; }

    DbSet<RoutePlanStop> RoutePlanStops { get; }

    DbSet<SalesTarget> SalesTargets { get; }
}
