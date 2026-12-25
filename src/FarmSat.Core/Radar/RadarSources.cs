using System.Globalization;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using FarmSat.Core.Geo;
using FarmSat.Core.Raster;

namespace FarmSat.Core.Radar;

/// <summary>One Sentinel-1 GRD scene: its pass, and the files FarmSat reads (VV, VH and their calibration tables).</summary>
public sealed record RadarItem(string Id, DateTimeOffset Datetime, string OrbitState, int? RelativeOrbit, string Platform,
    string Vv, string Vh, string CalibrationVv, string CalibrationVh);

public interface IRadarSource
{
    string Name { get; }
    Task<IReadOnlyList<RadarItem>> SearchAsync(Field field, DateOnly from, DateOnly to, CancellationToken ct = default);
    /// <summary>The address to read a file at (for Planetary Computer, with its short-lived read token).</summary>
    Task<string> SignAsync(string href, CancellationToken ct = default);
    Task<string> ReadTextAsync(string signedHref, CancellationToken ct = default);
}

/// <summary>
/// Sentinel-1 GRD from Microsoft Planetary Computer. Searching is open; reading needs a short-lived token that
/// Planetary Computer hands out with no account and no key. Experimental: the service may change.
/// </summary>
public sealed class PlanetaryComputerRadarSource(HttpClient http) : IRadarSource
{
    public const string StacUrl = "https://planetarycomputer.microsoft.com/api/stac/v1";
    public const string TokenUrl = "https://planetarycomputer.microsoft.com/api/sas/v1/token/sentinel-1-grd";
    private string? _token;
    private DateTimeOffset _expires;
    private readonly SemaphoreSlim _lock = new(1, 1);

    public string Name => "planetary-computer";

    public async Task<IReadOnlyList<RadarItem>> SearchAsync(Field field, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        var c = field.Bounds;
        var list = new List<RadarItem>();
        object? body = new
        {
            collections = new[] { "sentinel-1-grd" },
            intersects = new { type = "Point", coordinates = new[] { c.CenterLon, c.CenterLat } },
            datetime = $"{from:yyyy-MM-dd}T00:00:00Z/{to:yyyy-MM-dd}T23:59:59Z",
            limit = 100,
        };
        using var resp = await http.PostAsJsonAsync($"{StacUrl}/search", body, ct).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
        foreach (var f in doc.RootElement.GetProperty("features").EnumerateArray())
        {
            var p = f.GetProperty("properties");
            var a = f.GetProperty("assets");
            string Href(string key) => a.TryGetProperty(key, out var x) ? x.GetProperty("href").GetString() ?? "" : "";
            if (Href("vv") == "" || Href("vh") == "" || Href("schema-calibration-vv") == "" || Href("schema-calibration-vh") == "") continue;
            if (p.TryGetProperty("sar:instrument_mode", out var mode) && mode.GetString() != "IW") continue;
            list.Add(new RadarItem(
                f.GetProperty("id").GetString()!,
                DateTimeOffset.Parse(p.GetProperty("datetime").GetString()!, CultureInfo.InvariantCulture),
                p.TryGetProperty("sat:orbit_state", out var o) ? o.GetString() ?? "" : "",
                p.TryGetProperty("sat:relative_orbit", out var r) && r.ValueKind == JsonValueKind.Number ? r.GetInt32() : null,
                p.TryGetProperty("platform", out var pl) ? pl.GetString() ?? "" : "",
                Href("vv"), Href("vh"), Href("schema-calibration-vv"), Href("schema-calibration-vh")));
        }
        return list;
    }

    public async Task<string> SignAsync(string href, CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_token is null || DateTimeOffset.UtcNow > _expires.AddMinutes(-5))
            {
                using var doc = JsonDocument.Parse(await http.GetStringAsync(TokenUrl, ct).ConfigureAwait(false));
                _token = doc.RootElement.GetProperty("token").GetString();
                _expires = doc.RootElement.TryGetProperty("msft:expiry", out var e)
                    ? DateTimeOffset.Parse(e.GetString()!, CultureInfo.InvariantCulture)
                    : DateTimeOffset.UtcNow.AddMinutes(30);
            }
        }
        finally { _lock.Release(); }
        return href + (href.Contains('?') ? "&" : "?") + _token;
    }

    public Task<string> ReadTextAsync(string signedHref, CancellationToken ct = default) => http.GetStringAsync(signedHref, ct);
}

/// <summary>
/// Made-up Sentinel-1 scenes for tests and offline use: one pass every 6 days, in radar geometry with ground control
/// points, ZSTD tiles and a calibration table, like the real files. The crop's VH backscatter rises as it grows.
/// </summary>
public sealed class DemoRadarSource(RangeReaderFactory readers, DateOnly? present = null) : IRadarSource
{
    private readonly DateOnly _present = present ?? DateOnly.FromDateTime(DateTime.UtcNow);
    public const int StepDays = 6;
    public const double CalibrationA = 500;

    public string Name => "demo";

    public Task<IReadOnlyList<RadarItem>> SearchAsync(Field field, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        var b = field.Bounds;
        // A small scene around the field: 10 m pixels, line along north to south, pixel along west to east.
        double margin = 0.01;
        double west = b.MinLon - margin, north = b.MaxLat + margin;
        double dLon = 10 / (111_320 * Math.Cos(b.CenterLat * Math.PI / 180)), dLat = 10 / 110_574.0;
        int w = (int)Math.Ceiling((b.MaxLon + margin - west) / dLon), h = (int)Math.Ceiling((north - (b.MinLat - margin)) / dLat);
        var gcps = new List<double>();
        for (int j = 0; j <= 6; j++)
        for (int i = 0; i <= 6; i++)
        {
            double px = i * w / 6.0, ln = j * h / 6.0;
            gcps.AddRange([px, ln, 0, west + px * dLon, north - ln * dLat, 0]);
        }
        string key = $"S1DEMO_{west:0.0000}_{north:0.0000}_{w}x{h}";
        string cal = Calibration(w, h);
        readers.RegisterMemory($"memory://{key}/calibration.xml", Encoding.UTF8.GetBytes(cal));

        var items = new List<RadarItem>();
        var seasonStart = _present.AddDays(-180);
        for (var d = _present; d >= from; d = d.AddDays(-StepDays))
        {
            if (d > to) continue;
            double g = Math.Clamp((d.DayNumber - seasonStart.DayNumber) / 180.0, 0, 1);
            var vv = new ushort[w * h];
            var vh = new ushort[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                double lon = west + (x + 0.5) * dLon, lat = north - (y + 0.5) * dLat;
                bool crop = field.Contains(lon, lat);
                // Sand: low and steady. Crop: VH climbs from about -24 dB to -15 dB as the canopy grows.
                double vvDb = crop ? -14 + 4 * g : -16, vhDb = crop ? -24 + 9 * g : -25;
                vv[y * w + x] = Dn(vvDb);
                vh[y * w + x] = Dn(vhDb);
            }
            string id = $"S1DEMO_IW_GRDH_{d:yyyyMMdd}";
            readers.RegisterMemory($"memory://{key}/{id}/vv.tiff", CogWriter.Write(vv, w, h, 1, 16, 0, 0, 1, 4326, 256, zstd: true, gcps: [.. gcps]));
            readers.RegisterMemory($"memory://{key}/{id}/vh.tiff", CogWriter.Write(vh, w, h, 1, 16, 0, 0, 1, 4326, 256, zstd: true, gcps: [.. gcps]));
            items.Add(new RadarItem(id, new DateTimeOffset(d.ToDateTime(new TimeOnly(16, 0)), TimeSpan.Zero), "ascending", 160, "sentinel-1-demo",
                $"memory://{key}/{id}/vv.tiff", $"memory://{key}/{id}/vh.tiff", $"memory://{key}/calibration.xml", $"memory://{key}/calibration.xml"));
        }
        items.Reverse();
        return Task.FromResult<IReadOnlyList<RadarItem>>(items);
    }

    private static ushort Dn(double db) => (ushort)Math.Clamp(Math.Round(CalibrationA * Math.Sqrt(Math.Pow(10, db / 10))), 1, 65535);

    private static string Calibration(int w, int h)
    {
        var sb = new StringBuilder("<?xml version=\"1.0\"?><calibration><calibrationVectorList>");
        foreach (int line in new[] { 0, h })
        {
            var pixels = Enumerable.Range(0, 5).Select(i => i * w / 4).ToArray();
            sb.Append($"<calibrationVector><line>{line}</line><pixel count=\"5\">{string.Join(' ', pixels)}</pixel>");
            sb.Append($"<sigmaNought count=\"5\">{string.Join(' ', pixels.Select(_ => CalibrationA.ToString(CultureInfo.InvariantCulture)))}</sigmaNought></calibrationVector>");
        }
        return sb.Append("</calibrationVectorList></calibration>").ToString();
    }

    public Task<string> SignAsync(string href, CancellationToken ct = default) => Task.FromResult(href);

    public async Task<string> ReadTextAsync(string signedHref, CancellationToken ct = default)
    {
        var bytes = await readers.Create(signedHref).ReadAsync(0, 10_000_000, ct).ConfigureAwait(false);
        return Encoding.UTF8.GetString(bytes);
    }
}
