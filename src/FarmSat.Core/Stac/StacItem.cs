using System.Globalization;
using System.Text.Json;
using FarmSat.Core.Geo;

namespace FarmSat.Core.Stac;

public sealed record StacAsset(string Href, double Scale = 1, double Offset = 0, int Nodata = 0);

/// <summary>The parts of a Sentinel-2 L2A STAC item that FarmSat needs.</summary>
public sealed record StacItem(
    string Id,
    DateTimeOffset Datetime,
    double CloudCover,
    int Epsg,
    GeoBounds Bounds,
    string? Platform,
    string? ProcessingBaseline,
    IReadOnlyDictionary<string, StacAsset> Assets)
{
    public StacAsset Asset(string key) =>
        Assets.TryGetValue(key, out var a) ? a : throw new KeyNotFoundException($"Scene {Id} has no '{key}' asset.");
}

public static class StacItemParser
{
    /// <summary>Earth Search v1 asset keys, with older v0 names as fallback.</summary>
    private static readonly Dictionary<string, string[]> AssetAliases = new()
    {
        ["red"] = ["red", "B04"],
        ["green"] = ["green", "B03"],
        ["blue"] = ["blue", "B02"],
        ["nir"] = ["nir", "B08"],
        ["scl"] = ["scl", "SCL"],
        ["visual"] = ["visual", "TCI"],
        ["swir16"] = ["swir16", "B11"],
    };

    public static IReadOnlyList<StacItem> ParseFeatureCollection(JsonElement root)
    {
        var list = new List<StacItem>();
        if (root.TryGetProperty("features", out var features))
        {
            foreach (var f in features.EnumerateArray())
            {
                var item = TryParse(f);
                if (item is not null) list.Add(item);
            }
        }
        return list;
    }

    public static StacItem? TryParse(JsonElement item)
    {
        try { return Parse(item); }
        catch (Exception e) when (e is KeyNotFoundException or InvalidOperationException or FormatException) { return null; }
    }

    public static StacItem Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return Parse(doc.RootElement);
    }

    public static StacItem Parse(JsonElement item)
    {
        string id = item.GetProperty("id").GetString() ?? throw new FormatException("STAC item without id.");
        var props = item.GetProperty("properties");
        var datetime = DateTimeOffset.Parse(props.GetProperty("datetime").GetString()!, CultureInfo.InvariantCulture);
        double cloud = props.TryGetProperty("eo:cloud_cover", out var cc) && cc.ValueKind == JsonValueKind.Number ? cc.GetDouble() : 100;
        int epsg = props.TryGetProperty("proj:epsg", out var pe) && pe.ValueKind == JsonValueKind.Number ? pe.GetInt32()
            : props.TryGetProperty("proj:code", out var pc) && pc.GetString() is { } code && code.StartsWith("EPSG:") ? int.Parse(code[5..], CultureInfo.InvariantCulture)
            : throw new FormatException($"Scene {id} has no projection.");
        string? platform = props.TryGetProperty("platform", out var pl) ? pl.GetString() : null;
        string? baseline = props.TryGetProperty("s2:processing_baseline", out var pb) ? pb.GetString() : null;

        var bbox = item.GetProperty("bbox");
        var bounds = new GeoBounds(bbox[0].GetDouble(), bbox[1].GetDouble(), bbox[2].GetDouble(), bbox[3].GetDouble());

        var assetsJson = item.GetProperty("assets");
        var assets = new Dictionary<string, StacAsset>();
        foreach (var (key, aliases) in AssetAliases)
        {
            foreach (var alias in aliases)
            {
                if (!assetsJson.TryGetProperty(alias, out var a)) continue;
                string href = a.GetProperty("href").GetString()!;
                double scale = 1, offset = 0; int nodata = 0;
                if (a.TryGetProperty("raster:bands", out var rb) && rb.ValueKind == JsonValueKind.Array && rb.GetArrayLength() > 0)
                {
                    var b0 = rb[0];
                    if (b0.TryGetProperty("scale", out var s)) scale = s.GetDouble();
                    if (b0.TryGetProperty("offset", out var o)) offset = o.GetDouble();
                    if (b0.TryGetProperty("nodata", out var nd) && nd.ValueKind == JsonValueKind.Number) nodata = (int)nd.GetDouble();
                }
                else if (key is "red" or "green" or "blue" or "nir" or "swir16")
                {
                    // No metadata: Sentinel-2 L2A DN to reflectance, with the -1000 offset from baseline 04.00 on.
                    scale = 0.0001;
                    offset = string.CompareOrdinal(baseline ?? "00.00", "04.00") >= 0 ? -0.1 : 0;
                }
                assets[key] = new StacAsset(href, scale, offset, nodata);
                break;
            }
        }
        return new StacItem(id, datetime, cloud, epsg, bounds, platform, baseline, assets);
    }
}
