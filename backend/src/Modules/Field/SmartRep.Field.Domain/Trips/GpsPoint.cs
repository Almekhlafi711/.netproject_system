using SmartRep.SharedKernel.Contracts;
using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Field.Domain.Trips;

/// <summary>نقطة تتبع: سجل إضافة فقط، لا يُعدَّل ولا يُحذف (يُؤرشف دورياً حسب سياسة الاحتفاظ NFR-11).</summary>
[NotAudited("قراءات تتبع كثيفة للإضافة فقط لا تُعدَّل، تُؤرشف بسياسة الاحتفاظ (NFR-11)")]
public sealed class GpsPoint : Entity
{
    internal GpsPoint(Guid id, Guid tripId, Guid repId, Guid companyId, GpsSample s, bool suspicious)
        : base(id)
    {
        TripId = tripId;
        RepId = repId;
        CompanyId = companyId;
        RecordedAtUtc = s.RecordedAtUtc;
        Latitude = s.Latitude;
        Longitude = s.Longitude;
        AccuracyMeters = s.AccuracyMeters;
        SpeedKmh = s.SpeedKmh;
        IsMocked = s.IsMocked;
        IsSuspicious = suspicious;
    }

    private GpsPoint()
    {
    }

    public Guid TripId { get; private set; }

    public Guid RepId { get; private set; }

    public Guid CompanyId { get; private set; }

    /// <summary>وقت التقاط النقطة على الجهاز (UTC).</summary>
    public DateTime RecordedAtUtc { get; private set; }

    public double Latitude { get; private set; }

    public double Longitude { get; private set; }

    /// <summary>دقة الموقع بالمتر كما يقدّرها الجهاز.</summary>
    public double? AccuracyMeters { get; private set; }

    /// <summary>السرعة لحظة الالتقاط (كم/س).</summary>
    public double? SpeedKmh { get; private set; }

    /// <summary>هل أبلغ الجهاز أن الموقع محاكى (تطبيق تزييف)؟</summary>
    public bool IsMocked { get; private set; }

    /// <summary>نقطة مشبوهة: قفزة مستحيلة عن النقطة السابقة أو موقع محاكى.</summary>
    public bool IsSuspicious { get; private set; }
}
