using FarmSat.Core.Geo;
using FarmSat.Core.Raster;
using FarmSat.Core.Stac;

namespace FarmSat.Core.Sources;

/// <summary>
/// A made-up scene around any field, built in memory. It needs no network, so the web demo, the tests and
/// the end-to-end browser test run anywhere. It is clearly labelled as demo data in every result.
/// Layout: healthy crop in most of the field, a weak patch in the north-east, sand around it.
/// </summary>
public sealed class DemoImageSource(RangeReaderFactory readers) : IImageSource
{
    public string Name => "demo";

    public Task<IReadOnlyList<StacItem>> SearchAsync(Field field, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        var center = field.Center;
        int zone = Utm.ZoneFor(center.Lon);
        bool north = center.Lat >= 0;
        var pts = field.Ring.Select(p => Utm.Forward(p, zone, north)).ToList();
        double minE = Math.Floor((pts.Min(p => p.Easting) - 500) / 20) * 20, maxE = Math.Ceiling((pts.Max(p => p.Easting) + 500) / 20) * 20;
        double minN = Math.Floor((pts.Min(p => p.Northing) - 500) / 20) * 20, maxN = Math.Ceiling((pts.Max(p => p.Northing) + 500) / 20) * 20;
        int w = (int)((maxE - minE) / 10), h = (int)((maxN - minN) / 10);
        var (cE, cN) = Utm.Forward(center, zone, north);
        double halfW = (pts.Max(p => p.Easting) - pts.Min(p => p.Easting)) / 2;
        double halfH = (pts.Max(p => p.Northing) - pts.Min(p => p.Northing)) / 2;

        var red = new ushort[w * h];
        var nir = new ushort[w * h];
        var rgb = new ushort[w * h * 3];
        static ushort Dn(double reflectance) => (ushort)Math.Round((reflectance + 0.1) / 0.0001);

        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            double e = minE + (x + 0.5) * 10, n = maxN - (y + 0.5) * 10;
            var p = Utm.Inverse(e, n, zone, north);
            double rr, nn;
            if (!field.Contains(p.Lon, p.Lat)) { rr = 0.30; nn = 0.36; }                                   // sand
            else if (e > cE + halfW * 0.25 && n > cN + halfH * 0.25) { rr = 0.15; nn = 0.23; }             // weak patch, NE
            else { double ripple = 0.03 * Math.Sin(e / 60) * Math.Cos(n / 60); rr = 0.05; nn = 0.36 + ripple; } // healthy
            int i = y * w + x;
            red[i] = Dn(rr);
            nir[i] = Dn(nn);
            rgb[i * 3] = (ushort)Math.Clamp(rr * 700, 0, 255);
            rgb[i * 3 + 1] = (ushort)Math.Clamp((nn - rr) * 500 + rr * 500, 0, 255);
            rgb[i * 3 + 2] = (ushort)Math.Clamp(rr * 450, 0, 255);
        }

        int sw = w / 2, sh = h / 2;
        var scl = new ushort[sw * sh];
        for (int i = 0; i < scl.Length; i++) scl[i] = 4; // vegetation class; no cloud in the demo
        int epsg = Utm.Epsg(zone, north);
        string id = $"DEMO_{zone}{(north ? 'N' : 'S')}_{to:yyyyMMdd}";
        readers.RegisterMemory($"memory://{id}/red", CogWriter.Write(red, w, h, 1, 16, minE, maxN, 10, epsg));
        readers.RegisterMemory($"memory://{id}/nir", CogWriter.Write(nir, w, h, 1, 16, minE, maxN, 10, epsg));
        readers.RegisterMemory($"memory://{id}/visual", CogWriter.Write(rgb, w, h, 3, 8, minE, maxN, 10, epsg));
        readers.RegisterMemory($"memory://{id}/scl", CogWriter.Write(scl, sw, sh, 1, 8, minE, maxN, 20, epsg));

        var sw84 = Utm.Inverse(minE, minN, zone, north);
        var ne84 = Utm.Inverse(maxE, maxN, zone, north);
        var item = new StacItem(id, new DateTimeOffset(to.ToDateTime(new TimeOnly(8, 30)), TimeSpan.Zero), 0, epsg,
            new GeoBounds(Math.Min(sw84.Lon, ne84.Lon) - 0.01, sw84.Lat - 0.01, Math.Max(sw84.Lon, ne84.Lon) + 0.01, ne84.Lat + 0.01),
            "demo", "demo",
            new Dictionary<string, StacAsset>
            {
                ["red"] = new($"memory://{id}/red", 0.0001, -0.1),
                ["nir"] = new($"memory://{id}/nir", 0.0001, -0.1),
                ["visual"] = new($"memory://{id}/visual"),
                ["scl"] = new($"memory://{id}/scl"),
            });
        return Task.FromResult<IReadOnlyList<StacItem>>([item]);
    }
}
