using System.Collections.Concurrent;
using FarmSat.Core.Analysis;
using FarmSat.Core.Geo;
using FarmSat.Core.Raster;

namespace FarmSat.Core.Radar;

public sealed record RadarOptions
{
    public int Days { get; init; } = 90;
    public DateOnly? To { get; init; }
    /// <summary>At most this many passes are read, the newest ones.</summary>
    public int MaxImages { get; init; } = 12;
    public int MaxImageSide { get; init; } = 600;
    public int Parallelism { get; init; } = 3;
}

/// <summary>Field medians of radar backscatter for one pass, in decibels.</summary>
public sealed record RadarPoint(DateOnly Date, string SceneId, double VvDb, double VhDb, double VhMinusVvDb, double ValidFraction);

public sealed record RadarTrend(
    string FieldName,
    double AreaHectares,
    DateOnly From,
    DateOnly To,
    string Source,
    string OrbitState,
    int? RelativeOrbit,
    int PassesFound,
    IReadOnlyList<RadarPoint> Points,
    byte[]? LatestVhPng,
    GeoBounds ImageBounds,
    IReadOnlyList<string> Warnings)
{
    public const string Experimental =
        "Experimental. Radar sees through cloud, but backscatter also changes with soil moisture, rain and the angle of the pass. " +
        "Compare passes of the same orbit only. No thermal-noise removal or terrain correction is applied.";
    public const string ExperimentalAr =
        "تجريبي. الرادار بيشوف من تحت السحاب، بس قراءته بتتغير كمان مع رطوبة التربة والمطر وزاوية مرور القمر. " +
        "بنقارن بس المرات اللي القمر عدّى فيها من نفس المدار.";
}

/// <summary>
/// Sentinel-1 radar over a field, for weeks when cloud hides the Sentinel-2 images. Reads only the tiles that cover the
/// field from VV and VH GRD files, geolocates them with the ground control points and calibrates them to sigma-nought.
/// VH (cross-polarised) backscatter rises as a canopy grows, so its median is the main line of the trend.
/// </summary>
public sealed class RadarAnalyzer(IRadarSource source, RangeReaderFactory readers)
{
    public async Task<RadarTrend> TrendAsync(Field field, RadarOptions? options = null, CancellationToken ct = default)
    {
        options ??= new RadarOptions();
        var to = options.To ?? DateOnly.FromDateTime(DateTime.UtcNow);
        var from = to.AddDays(-options.Days);
        var grid = OutputGrid.For(field, 10, options.MaxImageSide);
        if (grid.InsideCount == 0) throw new ArgumentException("The field is too small for 10 m pixels.");

        var all = await source.SearchAsync(field, from, to, ct).ConfigureAwait(false);
        if (all.Count == 0) throw new NoImageFoundException($"No Sentinel-1 pass found over the field between {from:yyyy-MM-dd} and {to:yyyy-MM-dd}.");

        // Backscatter depends on the viewing angle, so keep the passes of one orbit: the one seen most often.
        var orbit = all.GroupBy(i => (i.OrbitState, i.RelativeOrbit)).OrderByDescending(g => g.Count()).ThenByDescending(g => g.Max(i => i.Datetime)).First();
        var passes = orbit.GroupBy(i => DateOnly.FromDateTime(i.Datetime.UtcDateTime)).Select(g => g.First())
            .OrderByDescending(i => i.Datetime).Take(options.MaxImages).OrderBy(i => i.Datetime).ToList();
        var warnings = new List<string>();
        if (orbit.Count() < all.Count)
            warnings.Add($"{all.Count} passes found; the {orbit.Count()} of the {orbit.Key.OrbitState} orbit {orbit.Key.RelativeOrbit} are compared.");

        var results = new ConcurrentDictionary<int, (RadarPoint Point, float[] Vh)>();
        var failures = new ConcurrentBag<string>();
        await Parallel.ForEachAsync(Enumerable.Range(0, passes.Count),
            new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, options.Parallelism), CancellationToken = ct },
            async (k, token) =>
            {
                try
                {
                    var r = await ReadPassAsync(passes[k], grid, field, token).ConfigureAwait(false);
                    if (r is { } ok) results[k] = ok;
                }
                catch (Exception e) when (e is HttpRequestException or InvalidDataException or NotSupportedException or IOException)
                {
                    failures.Add($"{passes[k].Id}: {e.Message}");
                }
            }).ConfigureAwait(false);

        if (!failures.IsEmpty) warnings.Add($"{failures.Count} passes could not be read (first: {failures.First()}).");
        var ordered = results.OrderBy(kv => kv.Key).Select(kv => kv.Value).ToList();
        byte[]? png = ordered.Count == 0 ? null : FieldAnalyzer.RenderIndex(grid, ordered[^1].Vh, Ramp);
        return new RadarTrend(field.Name, field.AreaHectares(), from, to, source.Name, orbit.Key.OrbitState, orbit.Key.RelativeOrbit,
            all.Count, ordered.Select(o => o.Point).ToList(), png, grid.ImageBounds, warnings);
    }

    /// <summary>VH backscatter: dark (bare, smooth) to bright green (dense canopy).</summary>
    public static readonly Ramp Ramp = new(
    [
        (-26.0, 30, 30, 30),
        (-20.0, 120, 110, 90),
        (-16.0, 160, 190, 110),
        (-12.0, 40, 150, 70),
    ]);

    private async Task<(RadarPoint, float[])?> ReadPassAsync(RadarItem item, OutputGrid grid, Field field, CancellationToken ct)
    {
        var vvTask = Band(item.Vv, item.CalibrationVv, grid, field, ct);
        var vhTask = Band(item.Vh, item.CalibrationVh, grid, field, ct);
        var vv = await vvTask.ConfigureAwait(false);
        var vh = await vhTask.ConfigureAwait(false);
        if (vv is null || vh is null) return null;

        var diff = new float[vv.Length];
        int valid = 0;
        for (int i = 0; i < diff.Length; i++)
        {
            diff[i] = float.IsNaN(vv[i]) || float.IsNaN(vh[i]) ? float.NaN : vh[i] - vv[i];
            if (!float.IsNaN(diff[i])) valid++;
        }
        if (valid < grid.InsideCount / 2) return null;
        var point = new RadarPoint(DateOnly.FromDateTime(item.Datetime.UtcDateTime), item.Id,
            FieldAnalyzer.Stats(vv).Median, FieldAnalyzer.Stats(vh).Median, FieldAnalyzer.Stats(diff).Median,
            Math.Round((double)valid / grid.InsideCount, 3));
        return (point, vh);
    }

    private async Task<float[]?> Band(string href, string calibrationHref, OutputGrid grid, Field field, CancellationToken ct)
    {
        var cog = await CogReader.OpenAsync(readers.Create(await source.SignAsync(href, ct).ConfigureAwait(false)), ct).ConfigureAwait(false);
        var model = GcpModel.Fit(cog.Tiepoints, field.Bounds.CenterLon, field.Bounds.CenterLat);

        var where = new (double P, double L)[grid.Width * grid.Height];
        double p0 = double.MaxValue, p1 = double.MinValue, l0 = double.MaxValue, l1 = double.MinValue;
        for (int i = 0; i < where.Length; i++)
        {
            if (!grid.Inside[i]) continue;
            var g = grid.Point(i);
            where[i] = model.ToImage(g.Lon, g.Lat);
            p0 = Math.Min(p0, where[i].P); p1 = Math.Max(p1, where[i].P);
            l0 = Math.Min(l0, where[i].L); l1 = Math.Max(l1, where[i].L);
        }
        int x0 = (int)Math.Floor(p0) - 1, y0 = (int)Math.Floor(l0) - 1;
        int w = (int)Math.Ceiling(p1) + 2 - x0, h = (int)Math.Ceiling(l1) + 2 - y0;
        if (x0 + w <= 0 || y0 + h <= 0 || x0 >= cog.Width || y0 >= cog.Height) return null; // the field is outside this scene
        var window = await cog.ReadWindowAsync(x0, y0, w, h, ct).ConfigureAwait(false);
        var lut = CalibrationLut.Parse(await source.ReadTextAsync(await source.SignAsync(calibrationHref, ct).ConfigureAwait(false), ct).ConfigureAwait(false));

        var db = new float[where.Length];
        Array.Fill(db, float.NaN);
        for (int i = 0; i < where.Length; i++)
        {
            if (!grid.Inside[i]) continue;
            int px = (int)Math.Floor(where[i].P), ln = (int)Math.Floor(where[i].L);
            if (px < 0 || ln < 0 || px >= cog.Width || ln >= cog.Height) continue;
            double v = lut.ToDb(window.At(px, ln), ln, px); // At takes image coordinates
            if (!double.IsNaN(v)) db[i] = (float)v;
        }
        return db;
    }
}
