namespace SmartRep.Field.Domain;

/// <summary>نقطة جغرافية بدقة القياس (بالمتر) كما يرسلها جهاز المندوب.</summary>
public readonly record struct GeoPoint(double Latitude, double Longitude);

/// <summary>
/// حسابات جغرافية في مكان واحد. المسافة تُحسب دائماً من نقاط التتبع المسجلة (BR-12)، لا تُدخل يدوياً.
/// </summary>
public static class Geo
{
    private const double EarthRadiusMeters = 6_371_000;

    /// <summary>المسافة بالمتر بين نقطتين على سطح الأرض (معادلة Haversine).</summary>
    public static double DistanceMeters(GeoPoint a, GeoPoint b)
    {
        static double Rad(double deg) => deg * Math.PI / 180;
        var dLat = Rad(b.Latitude - a.Latitude);
        var dLng = Rad(b.Longitude - a.Longitude);
        var h = Math.Pow(Math.Sin(dLat / 2), 2) + (Math.Cos(Rad(a.Latitude)) * Math.Cos(Rad(b.Latitude)) * Math.Pow(Math.Sin(dLng / 2), 2));
        return 2 * EarthRadiusMeters * Math.Asin(Math.Min(1, Math.Sqrt(h)));
    }

    public static bool IsValid(double latitude, double longitude) =>
        latitude is >= -90 and <= 90 && longitude is >= -180 and <= 180 && !(latitude == 0 && longitude == 0);
}
