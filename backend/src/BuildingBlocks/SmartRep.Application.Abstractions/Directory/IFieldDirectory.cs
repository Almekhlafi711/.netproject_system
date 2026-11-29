using SmartRep.SharedKernel.Contracts;

namespace SmartRep.Application.Abstractions.Directory;

/// <summary>الزيارة المفتوحة للمندوب الآن (إن وُجدت) ورحلتها.</summary>
public sealed record OpenVisit(Guid VisitId, Guid TripId, Guid CustomerId, string CustomerName, DateTime CheckInAtUtc, bool WithinGeofence);

/// <summary>
/// دليل الميدان: عقد بين الوحدات. وحدة المبيعات تتحقق أن البيع والتحصيل والمرتجع تتم داخل رحلة مفتوحة
/// وزيارة مفتوحة للعميل نفسه (BR-10، شرط UC-10) دون قراءة جداول field. تنفّذه وحدة الميدان.
/// </summary>
public interface IFieldDirectory
{
    /// <summary>هل للمندوب رحلة مفتوحة الآن؟</summary>
    Task<bool> HasOpenTripAsync(Guid repId, CancellationToken cancellationToken);

    /// <summary>زيارة المندوب المفتوحة الآن (زيارة واحدة مفتوحة على الأكثر لكل رحلة).</summary>
    Task<OpenVisit?> GetOpenVisitAsync(Guid repId, CancellationToken cancellationToken);

    /// <summary>حقائق الرحلات المقفلة لشركة بزياراتها (بلا مرشح نطاق: للاحتساب الأولي للربحية في الخلفية).</summary>
    Task<IReadOnlyList<TripClosedEvent>> GetClosedTripFactsAsync(Guid companyId, CancellationToken cancellationToken);
}
