using System.Net;
using FarmSat.Core.Geo;
using FarmSat.Core.Raster;
using FarmSat.Core.Sources;
using FarmSat.Core.Stac;

namespace FarmSat.Core.Tests;

public static class Samples
{
    /// <summary>A public centre-pivot field near the Cairo–Alexandria desert road, used for tests and the README. Not anyone's private data.</summary>
    public static readonly GeoPoint PivotCenter = new(30.3908, 30.4071);
    public const double PivotRadius = 280;

    public static string Fixture(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));
}

public sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
{
    public List<(HttpRequestMessage Request, string? Body)> Requests { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        string? body = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
        Requests.Add((request, body));
        return respond(request);
    }

    public static HttpResponseMessage Text(string text, HttpStatusCode code = HttpStatusCode.OK) =>
        new(code) { Content = new StringContent(text) };
}

public sealed class FixedSource(params StacItem[] items) : IImageSource
{
    public string Name => "fixed";
    public Task<IReadOnlyList<StacItem>> SearchAsync(Field field, DateOnly from, DateOnly to, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<StacItem>>(items);
}

/// <summary>Builds a synthetic Sentinel-2-like scene (10 m red/NIR, 20 m SCL) around a field, in memory.</summary>
public static class SceneBuilder
{
    public static StacItem Build(RangeReaderFactory readers, Field field, string id, DateTimeOffset when,
        Func<double, double, (double red, double nir)> reflectance, Func<double, double, ushort>? scl = null,
        double metadataOffset = -0.1, double dataOffset = -0.1)
    {
        int zone = Utm.ZoneFor(field.Center.Lon);
        var pts = field.Ring.Select(p => Utm.Forward(p, zone, true)).ToList();
        double minE = Math.Floor(pts.Min(p => p.Easting) / 20) * 20 - 400, maxN = Math.Ceiling(pts.Max(p => p.Northing) / 20) * 20 + 400;
        double maxE = Math.Ceiling(pts.Max(p => p.Easting) / 20) * 20 + 400, minN = Math.Floor(pts.Min(p => p.Northing) / 20) * 20 - 400;
        int w = (int)((maxE - minE) / 10), h = (int)((maxN - minN) / 10);
        var red = new ushort[w * h];
        var nir = new ushort[w * h];
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            var (r, n) = reflectance(minE + (x + 0.5) * 10, maxN - (y + 0.5) * 10);
            red[y * w + x] = (ushort)Math.Round((r - dataOffset) / 0.0001);
            nir[y * w + x] = (ushort)Math.Round((n - dataOffset) / 0.0001);
        }
        int sw = w / 2, sh = h / 2;
        var sclData = new ushort[sw * sh];
        for (int y = 0; y < sh; y++)
        for (int x = 0; x < sw; x++)
            sclData[y * sw + x] = scl?.Invoke(minE + (x + 0.5) * 20, maxN - (y + 0.5) * 20) ?? 4;

        int epsg = Utm.Epsg(zone, true);
        readers.RegisterMemory($"memory://{id}/red", CogWriter.Write(red, w, h, 1, 16, minE, maxN, 10, epsg, 128));
        readers.RegisterMemory($"memory://{id}/nir", CogWriter.Write(nir, w, h, 1, 16, minE, maxN, 10, epsg, 128));
        readers.RegisterMemory($"memory://{id}/scl", CogWriter.Write(sclData, sw, sh, 1, 8, minE, maxN, 20, epsg, 128));
        var b = field.Bounds;
        return new StacItem(id, when, 5, epsg, new GeoBounds(b.MinLon - 0.05, b.MinLat - 0.05, b.MaxLon + 0.05, b.MaxLat + 0.05),
            "test", "05.13", new Dictionary<string, StacAsset>
            {
                ["red"] = new($"memory://{id}/red", 0.0001, metadataOffset),
                ["nir"] = new($"memory://{id}/nir", 0.0001, metadataOffset),
                ["scl"] = new($"memory://{id}/scl"),
            });
    }
}
