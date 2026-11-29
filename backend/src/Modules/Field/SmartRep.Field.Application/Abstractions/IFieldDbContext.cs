using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Field.Domain.Alerts;
using SmartRep.Field.Domain.Finance;
using SmartRep.Field.Domain.Trips;
using SmartRep.Field.Domain.Visits;

namespace SmartRep.Field.Application.Abstractions;

/// <summary>جداول وحدة الميدان. كل الاستعلامات تمر بمرشح النطاق (المندوب يرى رحلاته فقط).</summary>
public interface IFieldDbContext : IUnitOfWork
{
    DbSet<Trip> Trips { get; }

    DbSet<GpsPoint> GpsPoints { get; }

    DbSet<Visit> Visits { get; }

    DbSet<FieldAlert> Alerts { get; }

    DbSet<Expense> Expenses { get; }

    DbSet<DailyClosing> Closings { get; }

    DbSet<Custody> Custodies { get; }
}

/// <summary>أرقام مستندات الميدان الرسمية (مثل CUS-HQ-2026-000012 للعهد).</summary>
public interface IFieldNumbers
{
    Task<string> NextAsync(string documentType, Guid branchId, CancellationToken cancellationToken);
}

/// <summary>عنوان الفريق الذي تُدفع إليه الأحداث اللحظية (كل مستوى إشراف يستقبل ما يخصه).</summary>
public sealed record TeamAddress(Guid CompanyId, Guid BranchId, Guid? TeamId);

/// <summary>موقع مندوب لحظي على خريطة الفريق.</summary>
public sealed record LivePosition(
    Guid RepId, string RepName, Guid? TeamId, Guid TripId, double Latitude, double Longitude, double? SpeedKmh, DateTime AtUtc, double DistanceKm, string State);

/// <summary>حدث ميداني يظهر في شريط النشاط: بدء رحلة، وصول، انصراف، إقفال.</summary>
public sealed record FieldActivity(Guid RepId, string RepName, string Kind, string? CustomerName, bool? WithinGeofence, DateTime AtUtc);

public sealed record AlertResponse(
    Guid Id, string Type, string Severity, string Message, Guid RepId, string RepName, Guid? TripId, Guid? CustomerId,
    double? Latitude, double? Longitude, DateTime OccurredAtUtc, bool Acknowledged, string? AcknowledgedByName);

/// <summary>
/// الدفع اللحظي لخريطة الفريق (FR-22). طبقة التطبيق لا تعرف SignalR؛ التنفيذ في البنية التحتية.
/// فشل الدفع لا يُفشل العملية: النقطة أو الزيارة محفوظة، والخريطة تُحدَّث عند الطلب التالي.
/// </summary>
public interface IFieldRealtime
{
    Task PositionAsync(TeamAddress address, LivePosition position, CancellationToken cancellationToken);

    Task ActivityAsync(TeamAddress address, FieldActivity activity, CancellationToken cancellationToken);

    Task AlertAsync(TeamAddress address, AlertResponse alert, CancellationToken cancellationToken);
}
