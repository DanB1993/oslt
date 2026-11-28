namespace OSLT.Core.Models;

/// <summary>
/// Geographic bounding box for querying live traffic around a position.
/// </summary>
public readonly record struct BoundingBox(
    double MinLatitude,
    double MaxLatitude,
    double MinLongitude,
    double MaxLongitude)
{
    /// <summary>
    /// Creates a bounding box centered on the given coordinates with a radius in nautical miles.
    /// </summary>
    public static BoundingBox FromCenterAndRadiusNm(double centerLat, double centerLon, double radiusNm)
    {
        // 1 degree of latitude is approximately 60 nautical miles.
        double latDelta = radiusNm / 60.0;
        double cosLat = Math.Cos(centerLat * Math.PI / 180.0);
        double lonDelta = cosLat > 0.01 ? latDelta / cosLat : 180.0;

        return new BoundingBox(
            Math.Clamp(centerLat - latDelta, -90.0, 90.0),
            Math.Clamp(centerLat + latDelta, -90.0, 90.0),
            Math.Clamp(centerLon - lonDelta, -180.0, 180.0),
            Math.Clamp(centerLon + lonDelta, -180.0, 180.0));
    }
}
