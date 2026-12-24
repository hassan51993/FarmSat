using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace FarmSat.Core.Geo;

/// <summary>Reads a field from GeoJSON (Polygon, MultiPolygon, Feature, FeatureCollection) or KML.</summary>
public static partial class FieldParser
{
    public static Field FromFile(string path)
    {
        string text = File.ReadAllText(path);
        string name = Path.GetFileNameWithoutExtension(path);
        string ext = Path.GetExtension(path).ToLowerInvariant();
        return ext == ".kml" ? FromKml(text, name) : FromGeoJson(text, name);
    }

    public static Field FromGeoJson(string json, string name = "field")
    {
        using var doc = JsonDocument.Parse(json);
        return FromGeoJson(doc.RootElement, name);
    }

    public static Field FromGeoJson(JsonElement root, string name = "field")
    {
        string type = root.TryGetProperty("type", out var t) ? t.GetString() ?? "" : "";
        switch (type)
        {
            case "FeatureCollection":
                foreach (var f in root.GetProperty("features").EnumerateArray())
                {
                    if (f.TryGetProperty("geometry", out var g) && g.ValueKind == JsonValueKind.Object)
                    {
                        string gt = g.GetProperty("type").GetString() ?? "";
                        if (gt is "Polygon" or "MultiPolygon") return FromGeoJson(f, name);
                    }
                }
                throw new FormatException("The FeatureCollection has no Polygon feature.");
            case "Feature":
                if (root.TryGetProperty("properties", out var props) && props.ValueKind == JsonValueKind.Object &&
                    props.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String)
                {
                    name = n.GetString() ?? name;
                }
                return FromGeoJson(root.GetProperty("geometry"), name);
            case "Polygon":
                return new Field(ReadRing(root.GetProperty("coordinates")[0]), name);
            case "MultiPolygon":
                return new Field(ReadRing(root.GetProperty("coordinates")[0][0]), name);
            default:
                throw new FormatException($"Unsupported GeoJSON type '{type}'. Use a Polygon.");
        }
    }

    private static List<GeoPoint> ReadRing(JsonElement ring)
    {
        var pts = new List<GeoPoint>();
        foreach (var c in ring.EnumerateArray())
        {
            pts.Add(new GeoPoint(c[0].GetDouble(), c[1].GetDouble()));
        }
        return pts;
    }

    public static Field FromKml(string kml, string name = "field")
    {
        var match = CoordinatesRegex().Match(kml);
        if (!match.Success) throw new FormatException("No <coordinates> found in the KML file.");
        var pts = new List<GeoPoint>();
        foreach (var token in match.Groups[1].Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = token.Split(',');
            if (parts.Length < 2) continue;
            pts.Add(new GeoPoint(
                double.Parse(parts[0], CultureInfo.InvariantCulture),
                double.Parse(parts[1], CultureInfo.InvariantCulture)));
        }
        var nameMatch = NameRegex().Match(kml);
        return new Field(pts, nameMatch.Success ? nameMatch.Groups[1].Value.Trim() : name);
    }

    [GeneratedRegex(@"<coordinates>\s*([^<]+?)\s*</coordinates>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex CoordinatesRegex();

    [GeneratedRegex(@"<name>\s*([^<]+?)\s*</name>", RegexOptions.IgnoreCase)]
    private static partial Regex NameRegex();
}
