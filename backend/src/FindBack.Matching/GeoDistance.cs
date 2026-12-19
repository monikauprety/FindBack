namespace FindBack.Matching;

/// <summary>Great-circle distance using the haversine formula (Sinnott, 1984).</summary>
public static class GeoDistance
{
    public const double EarthRadiusKm = 6371.0088;

    public static double HaversineKm(double lat1, double lon1, double lat2, double lon2)
    {
        static double Rad(double deg) => deg * Math.PI / 180.0;
        var dLat = Rad(lat2 - lat1);
        var dLon = Rad(lon2 - lon1);
        var h = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                Math.Cos(Rad(lat1)) * Math.Cos(Rad(lat2)) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        // Clamp to guard against floating-point drift slightly above 1 for antipodal points.
        h = Math.Min(1.0, Math.Max(0.0, h));
        return 2 * EarthRadiusKm * Math.Asin(Math.Sqrt(h));
    }

    public static bool IsValidCoordinate(double? lat, double? lon) =>
        lat is >= -90 and <= 90 && lon is >= -180 and <= 180;
}
