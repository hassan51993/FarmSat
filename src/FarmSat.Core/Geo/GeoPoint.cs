namespace FarmSat.Core.Geo;

/// <summary>A WGS84 point. Longitude first, like GeoJSON.</summary>
public readonly record struct GeoPoint(double Lon, double Lat)
{
    public override string ToString() => FormattableString.Invariant($"({Lon:F6}, {Lat:F6})");
}

public readonly record struct GeoBounds(double MinLon, double MinLat, double MaxLon, double MaxLat)
{
    public double CenterLon => (MinLon + MaxLon) / 2;
    public double CenterLat => (MinLat + MaxLat) / 2;
    public bool Intersects(GeoBounds o) => MinLon <= o.MaxLon && MaxLon >= o.MinLon && MinLat <= o.MaxLat && MaxLat >= o.MinLat;
    public bool Contains(GeoBounds o) => MinLon <= o.MinLon && MaxLon >= o.MaxLon && MinLat <= o.MinLat && MaxLat >= o.MaxLat;
}
