namespace FarmSat.Core.Geo;

/// <summary>A farm field: one outer ring in WGS84 (holes are ignored in the MVP).</summary>
public sealed class Field
{
    public IReadOnlyList<GeoPoint> Ring { get; }
    public GeoBounds Bounds { get; }
    public string Name { get; }

    public Field(IReadOnlyList<GeoPoint> ring, string name = "field")
    {
        if (ring.Count < 3) throw new ArgumentException("A field needs at least 3 points.", nameof(ring));
        var pts = ring.ToList();
        if (pts[0] == pts[^1]) pts.RemoveAt(pts.Count - 1);
        if (pts.Count < 3) throw new ArgumentException("A field needs at least 3 distinct points.", nameof(ring));
        foreach (var p in pts)
        {
            if (p.Lat is < -90 or > 90 || p.Lon is < -180 or > 180)
                throw new ArgumentException($"Point {p} is not a valid longitude/latitude. GeoJSON order is [lon, lat].");
        }
        Ring = pts;
        Name = name;
        Bounds = new GeoBounds(pts.Min(p => p.Lon), pts.Min(p => p.Lat), pts.Max(p => p.Lon), pts.Max(p => p.Lat));
    }

    public GeoPoint Center => new(Bounds.CenterLon, Bounds.CenterLat);

    /// <summary>Ray casting point-in-polygon test.</summary>
    public bool Contains(double lon, double lat)
    {
        bool inside = false;
        int n = Ring.Count;
        for (int i = 0, j = n - 1; i < n; j = i++)
        {
            var a = Ring[i];
            var b = Ring[j];
            if ((a.Lat > lat) != (b.Lat > lat) &&
                lon < (b.Lon - a.Lon) * (lat - a.Lat) / (b.Lat - a.Lat) + a.Lon)
            {
                inside = !inside;
            }
        }
        return inside;
    }

    /// <summary>Area in hectares, measured in the field's own UTM zone.</summary>
    public double AreaHectares()
    {
        int zone = Utm.ZoneFor(Center.Lon);
        bool north = Center.Lat >= 0;
        var pts = Ring.Select(p => Utm.Forward(p, zone, north)).ToList();
        double sum = 0;
        for (int i = 0; i < pts.Count; i++)
        {
            var (x1, y1) = pts[i];
            var (x2, y2) = pts[(i + 1) % pts.Count];
            sum += x1 * y2 - x2 * y1;
        }
        return Math.Abs(sum) / 2 / 10_000;
    }

    /// <summary>A circle (64 points) around a centre, for "point + radius" input.</summary>
    public static Field Circle(GeoPoint center, double radiusMeters, string name = "field", int segments = 64)
    {
        if (radiusMeters is <= 0 or > 20_000) throw new ArgumentOutOfRangeException(nameof(radiusMeters), "Radius must be between 0 and 20,000 m.");
        int zone = Utm.ZoneFor(center.Lon);
        bool north = center.Lat >= 0;
        var (cx, cy) = Utm.Forward(center, zone, north);
        var ring = new List<GeoPoint>(segments);
        for (int i = 0; i < segments; i++)
        {
            double a = 2 * Math.PI * i / segments;
            ring.Add(Utm.Inverse(cx + radiusMeters * Math.Cos(a), cy + radiusMeters * Math.Sin(a), zone, north));
        }
        return new Field(ring, name);
    }

    public object ToGeoJsonGeometry() => new
    {
        type = "Polygon",
        coordinates = new[] { Ring.Append(Ring[0]).Select(p => new[] { p.Lon, p.Lat }).ToArray() },
    };
}
