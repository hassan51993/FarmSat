using FarmSat.Core.Geo;
using FarmSat.Core.Raster;
using FarmSat.Core.Stac;

namespace FarmSat.Core.Sources;

/// <summary>
/// Made-up scenes around any field, built in memory. They need no network, so the web demo, the tests and
/// the end-to-end browser test run anywhere. Every result made from them is labelled as demo data.
/// Layout: healthy crop in most of the field, sand around it. There is one image every 10 days: the crop grows
/// over the window, one image is cloudy, and in the newest image a patch in the north-east turns weak.
/// </summary>
/// <remarks>
/// The images sit on a fixed calendar counted back from <paramref name="present"/> (default: today, UTC), so every
/// search window, including the narrow ones a two-date comparison uses, sees the same images.
/// </remarks>
/// With <paramref name="pond"/>, a small pond of open water sits in the south-west of the field (for NDWI).
public sealed class DemoImageSource(RangeReaderFactory readers, DateOnly? present = null, bool pond = false) : IImageSource
{
    private readonly DateOnly _present = present ?? DateOnly.FromDateTime(DateTime.UtcNow);
    /// <summary>The crop grows over this many days before the present.</summary>
    public const int SeasonDays = 180;

    public string Name => "demo";
    public const int StepDays = 10;
    public const int MaxScenes = 18;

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

        // 0 = sand, 1 = crop, 2 = crop that turns weak in the newest image.
        var kind = new byte[w * h];
        var ripple = new float[w * h];
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            double e = minE + (x + 0.5) * 10, n = maxN - (y + 0.5) * 10;
            var p = Utm.Inverse(e, n, zone, north);
            int i = y * w + x;
            if (!field.Contains(p.Lon, p.Lat)) continue;
            kind[i] = (byte)(e > cE + halfW * 0.25 && n > cN + halfH * 0.25 ? 2 : 1);
            double pe = e - (cE - halfW * 0.45), pn = n - (cN - halfH * 0.45);
            if (pond && pe * pe + pn * pn < Math.Pow(halfW * 0.2, 2)) kind[i] = 3;
            ripple[i] = (float)(0.03 * Math.Sin(e / 60) * Math.Cos(n / 60));
        }

        var dates = new List<DateOnly>();
        for (var d = _present; d >= from && dates.Count < MaxScenes; d = d.AddDays(-StepDays))
            if (d <= to) dates.Add(d);
        dates.Reverse();

        int epsg = Utm.Epsg(zone, north);
        var sw84 = Utm.Inverse(minE, minN, zone, north);
        var ne84 = Utm.Inverse(maxE, maxN, zone, north);
        var bounds = new GeoBounds(Math.Min(sw84.Lon, ne84.Lon) - 0.01, sw84.Lat - 0.01, Math.Max(sw84.Lon, ne84.Lon) + 0.01, ne84.Lat + 0.01);
        static ushort Dn(double reflectance) => (ushort)Math.Round((reflectance + 0.1) / 0.0001);
        static double Logistic(double x) => 1 / (1 + Math.Exp(-8 * (x - 0.45)));
        var seasonStart = _present.AddDays(-SeasonDays);

        var items = new List<StacItem>();
        for (int k = 0; k < dates.Count; k++)
        {
            ct.ThrowIfCancellationRequested();
            var date = dates[k];
            bool newest = date == _present;
            bool cloudy = date == _present.AddDays(-2 * StepDays);
            double g = Logistic(Math.Clamp((date.DayNumber - seasonStart.DayNumber) / (double)SeasonDays, 0, 1)) / Logistic(1);

            var red = new ushort[w * h];
            var nir = new ushort[w * h];
            var green = new ushort[w * h];
            var swir = new ushort[w / 2 * (h / 2)];
            var rgb = newest ? new ushort[w * h * 3] : null;
            for (int i = 0; i < w * h; i++)
            {
                double rr, nn, gg;
                if (kind[i] == 0) { rr = 0.30; nn = 0.36; gg = 0.24; }                         // sand
                else if (kind[i] == 3) { rr = 0.03; nn = 0.02; gg = 0.06; }                    // open water
                else if (kind[i] == 2 && newest) { rr = 0.15; nn = 0.23; gg = 0.12; }          // the weak patch
                else { rr = 0.10 - 0.05 * g; nn = 0.20 + 0.16 * g + ripple[i] * g; gg = 0.09 - 0.02 * g; } // growing crop
                red[i] = Dn(rr);
                nir[i] = Dn(nn);
                green[i] = Dn(gg);
                // SWIR (20 m, every other pixel): wet canopy is dark in SWIR, dry sand and the weak patch are bright.
                int x = i % w, y = i / w;
                if (x % 2 == 0 && y % 2 == 0 && x / 2 < w / 2 && y / 2 < h / 2)
                {
                    double ss = kind[i] == 0 ? 0.45 : kind[i] == 3 ? 0.01 : kind[i] == 2 && newest ? 0.32 : 0.30 - 0.15 * g;
                    swir[y / 2 * (w / 2) + x / 2] = Dn(ss);
                }
                if (rgb is null) continue;
                rgb[i * 3] = (ushort)Math.Clamp(rr * 700, 0, 255);
                rgb[i * 3 + 1] = (ushort)Math.Clamp((nn - rr) * 500 + rr * 500, 0, 255);
                rgb[i * 3 + 2] = (ushort)Math.Clamp(rr * 450, 0, 255);
            }

            int sw = w / 2, sh = h / 2;
            var scl = new ushort[sw * sh];
            Array.Fill(scl, (ushort)(cloudy ? 9 : 4)); // 9 = cloud, 4 = vegetation

            string id = $"DEMO_{zone}{(north ? 'N' : 'S')}_{date:yyyyMMdd}";
            // The rasters are drawn for this field, so their key names the field's grid too:
            // several fields searched at once must not read each other's pictures.
            string key = $"{id}_{minE:0}_{maxN:0}_{w}x{h}";
            readers.RegisterMemory($"memory://{key}/red", CogWriter.Write(red, w, h, 1, 16, minE, maxN, 10, epsg));
            readers.RegisterMemory($"memory://{key}/nir", CogWriter.Write(nir, w, h, 1, 16, minE, maxN, 10, epsg));
            readers.RegisterMemory($"memory://{key}/green", CogWriter.Write(green, w, h, 1, 16, minE, maxN, 10, epsg));
            readers.RegisterMemory($"memory://{key}/scl", CogWriter.Write(scl, sw, sh, 1, 8, minE, maxN, 20, epsg));
            readers.RegisterMemory($"memory://{key}/swir16", CogWriter.Write(swir, sw, sh, 1, 16, minE, maxN, 20, epsg));
            var assets = new Dictionary<string, StacAsset>
            {
                ["red"] = new($"memory://{key}/red", 0.0001, -0.1),
                ["nir"] = new($"memory://{key}/nir", 0.0001, -0.1),
                ["green"] = new($"memory://{key}/green", 0.0001, -0.1),
                ["scl"] = new($"memory://{key}/scl"),
                ["swir16"] = new($"memory://{key}/swir16", 0.0001, -0.1),
            };
            if (rgb is not null)
            {
                readers.RegisterMemory($"memory://{key}/visual", CogWriter.Write(rgb, w, h, 3, 8, minE, maxN, 10, epsg));
                assets["visual"] = new($"memory://{key}/visual");
            }
            items.Add(new StacItem(id, new DateTimeOffset(date.ToDateTime(new TimeOnly(8, 30)), TimeSpan.Zero), cloudy ? 80 : 0, epsg,
                bounds, "demo", "demo", assets));
        }
        items.Reverse(); // newest first, like the real sources
        return Task.FromResult<IReadOnlyList<StacItem>>(items);
    }
}
