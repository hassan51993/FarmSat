using FarmSat.Core;
using FarmSat.Core.Geo;
using FarmSat.Core.Imaging;
using FarmSat.Core.Raster;
using FarmSat.Core.Sources;
using FarmSat.Core.Stac;

namespace FarmSat.Core.Analysis;

/// <summary>Field in, newest usable Sentinel-2 image out, with NDVI, SAVI, health classes and a plain summary.</summary>
public sealed class FieldAnalyzer(IImageSource source, RangeReaderFactory readers)
{
    public async Task<AnalysisResult> AnalyzeAsync(Field field, AnalysisOptions? options = null, CancellationToken ct = default)
    {
        options ??= new AnalysisOptions();
        var to = options.To ?? DateOnly.FromDateTime(DateTime.UtcNow);
        var from = to.AddDays(-options.Days);
        if (options.Target is { } target)
        {
            from = target.AddDays(-options.WindowDays);
            to = target.AddDays(options.WindowDays);
        }
        var grid = OutputGrid.For(field, options.PixelMeters, options.MaxImageSide);
        if (grid.InsideCount == 0) throw new ArgumentException("The field is too small for 10 m pixels.");

        var scenes = await source.SearchAsync(field, from, to, ct).ConfigureAwait(false);
        string sourceName = source is FallbackImageSource fb ? fb.LastUsed ?? source.Name : source.Name;
        var candidates = scenes
            .Where(s => s.CloudCover <= options.MaxSceneCloud && s.Assets.ContainsKey("red") && s.Assets.ContainsKey("nir") && s.Assets.ContainsKey("scl"))
            .OrderBy(s => options.Target is { } t
                ? Math.Abs(DateOnly.FromDateTime(s.Datetime.UtcDateTime).DayNumber - t.DayNumber)
                : -s.Datetime.UtcTicks / TimeSpan.TicksPerDay)
            .ThenByDescending(s => s.Datetime)
            .Take(options.MaxScenesToCheck)
            .ToList();
        if (candidates.Count == 0)
            throw new NoImageFoundException($"No Sentinel-2 image found over the field between {from:yyyy-MM-dd} and {to:yyyy-MM-dd}.");

        var warnings = new List<string>();
        (StacItem item, SceneSample sample)? chosen = null;
        (StacItem item, SceneSample sample)? best = null;
        foreach (var scene in candidates)
        {
            var sample = await SampleSclAsync(scene, grid, ct).ConfigureAwait(false);
            if (sample.Coverage < 0.5) continue;
            if (best is null || Score(sample) > Score(best.Value.sample)) best = (scene, sample);
            if (sample.Coverage >= 0.98 && sample.CloudFraction <= options.MaxFieldCloud)
            {
                chosen = (scene, sample);
                break;
            }
        }
        if (chosen is null)
        {
            if (best is null) throw new NoImageFoundException("The scenes found do not cover the field.");
            chosen = best;
            warnings.Add(options.Target is { } t
                ? $"No image under {Pct.Of(options.MaxFieldCloud)} cloud over the field within {options.WindowDays} days of {t:yyyy-MM-dd}; using the clearest one."
                : $"No image under {Pct.Of(options.MaxFieldCloud)} cloud over the field in the last {options.Days} days; using the clearest one.");
        }

        var (item, scl) = chosen.Value;
        var red = await ReadSampledAsync(item.Asset("red"), item, grid, ct, padding: 64).ConfigureAwait(false);
        var nir = await ReadSampledAsync(item.Asset("nir"), item, grid, ct).ConfigureAwait(false);
        SampledBand? visual = item.Assets.ContainsKey("visual")
            ? await ReadSampledAsync(item.Asset("visual"), item, grid, ct).ConfigureAwait(false)
            : null;

        var (redAsset, nirAsset, offsetFixed) = ResolveOffsets(item, red);
        var result = Compute(field, item, sourceName, grid, scl, red, nir, visual, redAsset, nirAsset, warnings, scenes);
        if (offsetFixed)
            result = result with { Notes = ["Pixel values already had the processing-baseline offset removed; it was not applied twice."] };

        // Moisture (NDMI) needs the 20 m SWIR band. Older or partial items may not have it; then it is left out.
        if (item.Assets.TryGetValue("swir16", out var swirAsset))
        {
            var swir = await ReadSampledAsync(swirAsset, item, grid, ct).ConfigureAwait(false);
            if (offsetFixed) swirAsset = swirAsset with { Offset = 0 };
            var ndmi = ComputeNdmi(grid, scl, nir, swir, nirAsset, swirAsset);
            if (ndmi.Any(v => !float.IsNaN(v)))
                result = result with { Ndmi = Stats(ndmi), NdmiPng = RenderIndex(grid, ndmi, ColorRamp.Moisture) };
        }

        // Open water (NDWI) uses the 10 m green band.
        if (item.Assets.TryGetValue("green", out var greenAsset))
        {
            var green = await ReadSampledAsync(greenAsset, item, grid, ct).ConfigureAwait(false);
            if (offsetFixed) greenAsset = greenAsset with { Offset = 0 };
            var ndwi = ComputeNdwi(grid, scl, green, nir, greenAsset, nirAsset);
            int clear = ndwi.Count(v => !float.IsNaN(v));
            if (clear > 0)
            {
                double water = (double)ndwi.Count(v => v > Indices.WaterThreshold) / clear;
                result = result with { Ndwi = Stats(ndwi), NdwiPng = RenderIndex(grid, ndwi, ColorRamp.Water), WaterShare = Math.Round(water, 4) };
                if (water >= 0.01)
                    result = result with
                    {
                        Summary = result.Summary with
                        {
                            DetailsAr = [.. result.Summary.DetailsAr, $"فيه ميه مكشوفة على حوالي {Pct.Of(water)} من الأرض: ممكن ميه ري واقفة أو بركة."],
                            DetailsEn = [.. result.Summary.DetailsEn, $"Open water covers about {Pct.Of(water)} of the field: standing irrigation water or a pond."],
                        },
                    };
            }
        }
        return result;
    }

    private static double Score(SceneSample s) => s.Coverage - 2 * s.CloudFraction;

    private AnalysisResult Compute(Field field, StacItem item, string sourceName, OutputGrid grid, SceneSample scl,
        SampledBand red, SampledBand nir, SampledBand? visual, StacAsset redAsset, StacAsset nirAsset,
        List<string> warnings, IReadOnlyList<StacItem> scenes)
    {
        var (ndvi, savi, inside, valid) = ComputeIndices(grid, scl, red, nir, redAsset, nirAsset);
        double validFraction = inside == 0 ? 0 : (double)valid / inside;
        if (valid == 0) throw new NoImageFoundException("The chosen image has no clear pixels over the field.");
        if (validFraction < 0.5) warnings.Add($"Only {Pct.Of(validFraction)} of the field is clear in this image, so the numbers are rough.");

        var ndviStats = Stats(ndvi);
        var saviStats = Stats(savi);
        var classes = HealthClasses.All.Select(c =>
        {
            int count = ndvi.Count(v => !float.IsNaN(v) && v >= c.MinNdvi && v < c.MaxNdvi);
            return new ClassShare(c.Key, c.LabelAr, c.LabelEn, (double)count / valid, c.Color);
        }).ToList();

        var summary = HealthSummaryBuilder.Build(ndvi, grid, classes, validFraction);

        return new AnalysisResult(
            field.Name,
            field.AreaHectares(),
            new SceneInfo(item.Id, item.Datetime, item.Platform, item.CloudCover, sourceName),
            scl.CloudFraction,
            validFraction,
            ndviStats,
            saviStats,
            classes,
            summary,
            grid.ImageBounds,
            grid.Width,
            grid.Height,
            RenderTrueColor(grid, visual, red, nir),
            RenderIndex(grid, ndvi),
            RenderIndex(grid, savi),
            ndvi,
            warnings,
            scenes);
    }

    private static (StacAsset Red, StacAsset Nir, bool Fixed) ResolveOffsets(StacItem item, SampledBand red)
    {
        var (redAsset, nirAsset) = (item.Asset("red"), item.Asset("nir"));
        if (redAsset.Offset != 0 && red.ShareBelow(1000) >= 0.01)
        {
            // The metadata says "subtract 0.1", but many red values are already under DN 1000, which would make
            // reflectance negative. That means this file has the offset removed already, so do not apply it again.
            return (redAsset with { Offset = 0 }, nirAsset with { Offset = 0 }, true);
        }
        return (redAsset, nirAsset, false);
    }

    private static (float[] Ndvi, float[] Savi, int Inside, int Valid) ComputeIndices(OutputGrid grid, SceneSample scl,
        SampledBand red, SampledBand nir, StacAsset redAsset, StacAsset nirAsset)
    {
        int n = grid.Width * grid.Height;
        var ndvi = new float[n];
        var savi = new float[n];
        Array.Fill(ndvi, float.NaN);
        Array.Fill(savi, float.NaN);
        int inside = 0, valid = 0;
        for (int i = 0; i < n; i++)
        {
            if (!grid.Inside[i]) continue;
            inside++;
            ushort r = red.Values[i], nr = nir.Values[i], c = scl.Values[i];
            if (r == redAsset.Nodata || nr == nirAsset.Nodata || Indices.IsSclInvalid(c)) continue;
            double rr = r * redAsset.Scale + redAsset.Offset;
            double nn = nr * nirAsset.Scale + nirAsset.Offset;
            double v = Indices.Ndvi(rr, nn);
            if (double.IsNaN(v)) continue;
            ndvi[i] = (float)Math.Clamp(v, -1, 1);
            savi[i] = (float)Math.Clamp(Indices.Savi(rr, nn), -1.5, 1.5);
            valid++;
        }
        return (ndvi, savi, inside, valid);
    }

    private static float[] ComputeNdwi(OutputGrid grid, SceneSample scl, SampledBand green, SampledBand nir, StacAsset greenAsset, StacAsset nirAsset)
    {
        var ndwi = new float[grid.Width * grid.Height];
        Array.Fill(ndwi, float.NaN);
        for (int i = 0; i < ndwi.Length; i++)
        {
            if (!grid.Inside[i]) continue;
            ushort gv = green.Values[i], n = nir.Values[i];
            if (gv == greenAsset.Nodata || n == nirAsset.Nodata || Indices.IsSclInvalid(scl.Values[i])) continue;
            double v = Indices.Ndwi(gv * greenAsset.Scale + greenAsset.Offset, n * nirAsset.Scale + nirAsset.Offset);
            if (!double.IsNaN(v)) ndwi[i] = (float)Math.Clamp(v, -1, 1);
        }
        return ndwi;
    }

    private static float[] ComputeNdmi(OutputGrid grid, SceneSample scl, SampledBand nir, SampledBand swir, StacAsset nirAsset, StacAsset swirAsset)
    {
        var ndmi = new float[grid.Width * grid.Height];
        Array.Fill(ndmi, float.NaN);
        for (int i = 0; i < ndmi.Length; i++)
        {
            if (!grid.Inside[i]) continue;
            ushort n = nir.Values[i], s = swir.Values[i];
            if (n == nirAsset.Nodata || s == swirAsset.Nodata || Indices.IsSclInvalid(scl.Values[i])) continue;
            double v = Indices.Ndmi(n * nirAsset.Scale + nirAsset.Offset, s * swirAsset.Scale + swirAsset.Offset);
            if (!double.IsNaN(v)) ndmi[i] = (float)Math.Clamp(v, -1, 1);
        }
        return ndmi;
    }

    /// <summary>
    /// Crop health over time: every clear image of the field in the window, oldest first, with simple alerts
    /// when the newest image looks worse than the ones before it.
    /// </summary>
    public async Task<TrendResult> TrendAsync(Field field, TrendOptions? options = null, CancellationToken ct = default)
    {
        options ??= new TrendOptions();
        var to = options.To ?? DateOnly.FromDateTime(DateTime.UtcNow);
        var from = to.AddDays(-options.Days);
        var grid = OutputGrid.For(field, options.PixelMeters, options.MaxImageSide);
        if (grid.InsideCount == 0) throw new ArgumentException("The field is too small for 10 m pixels.");

        var scenes = await source.SearchAsync(field, from, to, options.MaxScenesToRead * 3, ct).ConfigureAwait(false);
        string sourceName = source is FallbackImageSource fb ? fb.LastUsed ?? source.Name : source.Name;

        // One scene per day: neighbouring tiles of the same pass are the same image.
        var byDate = scenes
            .Where(s => s.CloudCover <= options.MaxSceneCloud && s.Assets.ContainsKey("red") && s.Assets.ContainsKey("nir") && s.Assets.ContainsKey("scl"))
            .GroupBy(s => DateOnly.FromDateTime(s.Datetime.UtcDateTime))
            .Select(g => g.ToList())
            .OrderBy(g => g[0].Datetime)
            .ToList();
        if (byDate.Count == 0)
            throw new NoImageFoundException($"No Sentinel-2 image found over the field between {from:yyyy-MM-dd} and {to:yyyy-MM-dd}.");

        var warnings = new List<string>();
        var picked = Spread(byDate, options.MaxScenesToRead);
        if (picked.Count < byDate.Count)
            warnings.Add($"{byDate.Count} image dates found; {picked.Count} spread over the window were read.");

        var points = new TrendPoint?[picked.Count];
        int cloudy = 0, offsetFixes = 0;
        await Parallel.ForEachAsync(Enumerable.Range(0, picked.Count),
            new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, options.Parallelism), CancellationToken = ct },
            async (k, token) =>
            {
                // Of the tiles for this date, use the one that covers most of the field.
                (StacItem item, SceneSample scl)? bestTile = null;
                foreach (var tile in picked[k])
                {
                    var sample = await SampleSclAsync(tile, grid, token).ConfigureAwait(false);
                    if (bestTile is null || sample.Coverage > bestTile.Value.scl.Coverage) bestTile = (tile, sample);
                    if (sample.Coverage >= 0.98) break;
                }
                var (item, scl) = bestTile!.Value;
                if (scl.Coverage < 0.5) return;
                if (scl.CloudFraction > options.MaxFieldCloud) { Interlocked.Increment(ref cloudy); return; }

                var red = await ReadSampledAsync(item.Asset("red"), item, grid, token, padding: 64).ConfigureAwait(false);
                var nir = await ReadSampledAsync(item.Asset("nir"), item, grid, token).ConfigureAwait(false);
                var (redAsset, nirAsset, fixedOffset) = ResolveOffsets(item, red);
                if (fixedOffset) Interlocked.Increment(ref offsetFixes);
                var (ndvi, savi, inside, valid) = ComputeIndices(grid, scl, red, nir, redAsset, nirAsset);
                if (valid == 0 || (double)valid / inside < 0.5) { Interlocked.Increment(ref cloudy); return; }

                var n = Stats(ndvi);
                int low = ndvi.Count(v => !float.IsNaN(v) && v < 0.30);
                IndexStats? m = null;
                if (options.IncludeMoisture && item.Assets.TryGetValue("swir16", out var swirAsset))
                {
                    var swir = await ReadSampledAsync(swirAsset, item, grid, token).ConfigureAwait(false);
                    if (fixedOffset) swirAsset = swirAsset with { Offset = 0 };
                    var ndmi = ComputeNdmi(grid, scl, nir, swir, nirAsset, swirAsset);
                    if (ndmi.Any(v => !float.IsNaN(v))) m = Stats(ndmi);
                }
                double? water = null;
                if (options.IncludeWater && item.Assets.TryGetValue("green", out var greenAsset))
                {
                    var green = await ReadSampledAsync(greenAsset, item, grid, token).ConfigureAwait(false);
                    if (fixedOffset) greenAsset = greenAsset with { Offset = 0 };
                    var ndwi = ComputeNdwi(grid, scl, green, nir, greenAsset, nirAsset);
                    int clearW = ndwi.Count(v => !float.IsNaN(v));
                    if (clearW > 0) water = Math.Round((double)ndwi.Count(v => v > Indices.WaterThreshold) / clearW, 4);
                }
                points[k] = new TrendPoint(
                    DateOnly.FromDateTime(item.Datetime.UtcDateTime), item.Id,
                    n.Median, n.Mean, n.P10, n.P90, Stats(savi).Median,
                    Math.Round((double)low / valid, 3), Math.Round((double)valid / inside, 3), Math.Round(scl.CloudFraction, 3),
                    m?.Median, m?.P10, m?.P90, water);
            }).ConfigureAwait(false);

        var series = points.OfType<TrendPoint>().OrderBy(p => p.Date).ToList();
        var notes = new List<string>();
        if (offsetFixes > 0) notes.Add($"{offsetFixes} images already had the processing-baseline offset removed; it was not applied twice.");
        if (series.Count == 0) warnings.Add("Every image in the window was too cloudy over the field.");
        else if (series.Count < 3) warnings.Add("Fewer than three clear images, so the trend is rough.");

        return new TrendResult(field.Name, field.AreaHectares(), from, to, sourceName, series, byDate.Count, cloudy,
            TrendAlerts.Detect(series, to, options.Alerts), warnings, notes);
    }

    /// <summary>Keeps at most <paramref name="max"/> items spread evenly, always keeping the newest.</summary>
    private static List<T> Spread<T>(List<T> items, int max)
    {
        if (items.Count <= max || max < 2) return items.Count <= max ? items : [items[^1]];
        var keep = new List<T>(max);
        for (int i = 0; i < max; i++) keep.Add(items[(int)Math.Round(i * (items.Count - 1) / (double)(max - 1))]);
        return keep.Distinct().ToList();
    }

    internal static IndexStats Stats(float[] values)
    {
        var v = values.Where(x => !float.IsNaN(x)).Select(x => (double)x).OrderBy(x => x).ToArray();
        double Q(double p) => v[(int)Math.Clamp(Math.Round(p * (v.Length - 1)), 0, v.Length - 1)];
        return new IndexStats(Math.Round(v.Average(), 3), Math.Round(Q(0.5), 3), Math.Round(v[0], 3), Math.Round(v[^1], 3), Math.Round(Q(0.1), 3), Math.Round(Q(0.9), 3));
    }

    internal static byte[] RenderIndex(OutputGrid grid, float[] index, Ramp? ramp = null)
    {
        ramp ??= ColorRamp.Vegetation;
        var rgba = new byte[grid.Width * grid.Height * 4];
        for (int i = 0; i < index.Length; i++)
        {
            if (!grid.Inside[i]) continue;
            if (float.IsNaN(index[i]))
            {
                rgba[i * 4] = 160; rgba[i * 4 + 1] = 160; rgba[i * 4 + 2] = 160; rgba[i * 4 + 3] = 140; // cloud / no data
                continue;
            }
            var (r, g, b) = ramp.For(index[i]);
            rgba[i * 4] = r; rgba[i * 4 + 1] = g; rgba[i * 4 + 2] = b; rgba[i * 4 + 3] = 255;
        }
        return PngWriter.WriteRgba(rgba, grid.Width, grid.Height);
    }

    private static byte[] RenderTrueColor(OutputGrid grid, SampledBand? visual, SampledBand red, SampledBand nir)
    {
        var rgba = new byte[grid.Width * grid.Height * 4];
        for (int i = 0; i < grid.Width * grid.Height; i++)
        {
            if (!grid.Inside[i]) continue;
            if (visual is not null)
            {
                rgba[i * 4] = (byte)visual.Values[i * 3];
                rgba[i * 4 + 1] = (byte)visual.Values[i * 3 + 1];
                rgba[i * 4 + 2] = (byte)visual.Values[i * 3 + 2];
            }
            else
            {
                // No true colour asset: grey from NIR.
                byte g = (byte)Math.Clamp(nir.Values[i] / 16, 0, 255);
                rgba[i * 4] = g; rgba[i * 4 + 1] = g; rgba[i * 4 + 2] = g;
            }
            rgba[i * 4 + 3] = 255;
        }
        return PngWriter.WriteRgba(rgba, grid.Width, grid.Height);
    }

    private async Task<SceneSample> SampleSclAsync(StacItem scene, OutputGrid grid, CancellationToken ct)
    {
        var band = await ReadSampledAsync(scene.Asset("scl"), scene, grid, ct).ConfigureAwait(false);
        int inside = 0, covered = 0, cloud = 0;
        for (int i = 0; i < band.Values.Length; i++)
        {
            if (!grid.Inside[i]) continue;
            inside++;
            ushort v = band.Values[i];
            if (v == 0) continue;
            covered++;
            if (Indices.IsSclInvalid(v)) cloud++;
        }
        return new SceneSample(band.Values, inside == 0 ? 0 : (double)covered / inside, covered == 0 ? 1 : (double)cloud / covered);
    }

    /// <summary>Reads the window of an asset under the field and samples it onto the output grid (nearest neighbour).</summary>
    private async Task<SampledBand> ReadSampledAsync(StacAsset asset, StacItem scene, OutputGrid grid, CancellationToken ct, int padding = 0)
    {
        var cog = await CogReader.OpenAsync(readers.Create(asset.Href), ct).ConfigureAwait(false);
        int epsg = cog.Epsg ?? scene.Epsg;
        if (!Utm.TryParseEpsg(epsg, out int zone, out bool north))
            throw new NotSupportedException($"Projection EPSG:{epsg} is not supported (UTM only).");

        int n = grid.Width * grid.Height;
        var cols = new int[n];
        var rows = new int[n];
        int minC = int.MaxValue, minR = int.MaxValue, maxC = int.MinValue, maxR = int.MinValue;
        for (int i = 0; i < n; i++)
        {
            if (!grid.Inside[i]) continue;
            var (e, nn) = Utm.Forward(grid.Point(i), zone, north);
            var (c, r) = cog.ToPixel(e, nn);
            cols[i] = (int)Math.Floor(c);
            rows[i] = (int)Math.Floor(r);
            minC = Math.Min(minC, cols[i]); maxC = Math.Max(maxC, cols[i]);
            minR = Math.Min(minR, rows[i]); maxR = Math.Max(maxR, rows[i]);
        }

        int spp = cog.SamplesPerPixel;
        var values = new ushort[n * spp];
        int x0 = Math.Max(0, minC - padding), y0 = Math.Max(0, minR - padding);
        int x1 = Math.Min(cog.Width - 1, maxC + padding), y1 = Math.Min(cog.Height - 1, maxR + padding);
        if (x1 < x0 || y1 < y0) return new SampledBand(values, spp, []); // field is outside this image

        var window = await cog.ReadWindowAsync(x0, y0, x1 - x0 + 1, y1 - y0 + 1, ct).ConfigureAwait(false);
        for (int i = 0; i < n; i++)
        {
            if (!grid.Inside[i]) continue;
            for (int b = 0; b < spp; b++) values[i * spp + b] = window.At(cols[i], rows[i], b);
        }
        return new SampledBand(values, spp, window.Data);
    }

    private sealed record SampledBand(ushort[] Values, int Samples, ushort[] Window)
    {
        /// <summary>Share of non-zero values in the whole read window (field plus padding) below a threshold.</summary>
        public double ShareBelow(ushort threshold)
        {
            int nonZero = 0, below = 0;
            foreach (var v in Window) { if (v == 0) continue; nonZero++; if (v < threshold) below++; }
            return nonZero == 0 ? 0 : (double)below / nonZero;
        }
    }

    private sealed record SceneSample(ushort[] Values, double Coverage, double CloudFraction);
}

/// <summary>
/// The output image grid: square pixels in Web Mercator (what Leaflet draws), about 10 m on the ground,
/// covering the field's bounding box. Pixels outside the field stay transparent.
/// </summary>
public sealed class OutputGrid
{
    public int Width { get; }
    public int Height { get; }
    public bool[] Inside { get; }
    public int InsideCount { get; }
    public GeoBounds ImageBounds { get; }
    public double MinLon { get; }
    public double DeltaLon { get; }
    public double TopMercY { get; }
    public double DeltaMercY { get; }

    private OutputGrid(Field field, double pixelMeters, int maxSide)
    {
        var b = field.Bounds;
        double latC = b.CenterLat * Math.PI / 180;
        double dLon = pixelMeters / (111_320 * Math.Cos(latC));
        double top = MercY(b.MaxLat), bottom = MercY(b.MinLat);
        double dY = dLon * Math.PI / 180;
        int w = (int)Math.Ceiling((b.MaxLon - b.MinLon) / dLon);
        int h = (int)Math.Ceiling((top - bottom) / dY);
        double factor = Math.Max(1, Math.Max(w, h) / (double)maxSide);
        if (factor > 1)
        {
            dLon *= factor; dY *= factor;
            w = (int)Math.Ceiling((b.MaxLon - b.MinLon) / dLon);
            h = (int)Math.Ceiling((top - bottom) / dY);
        }
        Width = Math.Max(1, w);
        Height = Math.Max(1, h);
        MinLon = b.MinLon;
        DeltaLon = dLon;
        TopMercY = top;
        DeltaMercY = dY;
        Inside = new bool[Width * Height];
        int count = 0;
        for (int j = 0; j < Height; j++)
        for (int i = 0; i < Width; i++)
        {
            var p = Point(j * Width + i);
            if (field.Contains(p.Lon, p.Lat)) { Inside[j * Width + i] = true; count++; }
        }
        InsideCount = count;
        ImageBounds = new GeoBounds(MinLon, InvMercY(TopMercY - Height * DeltaMercY), MinLon + Width * DeltaLon, b.MaxLat);
    }

    public static OutputGrid For(Field field, double pixelMeters = 10, int maxSide = 2000) => new(field, pixelMeters, maxSide);

    /// <summary>Centre of output pixel i.</summary>
    public GeoPoint Point(int i)
    {
        int x = i % Width, y = i / Width;
        return new GeoPoint(MinLon + (x + 0.5) * DeltaLon, InvMercY(TopMercY - (y + 0.5) * DeltaMercY));
    }

    public static double MercY(double latDeg) => Math.Log(Math.Tan(Math.PI / 4 + latDeg * Math.PI / 360));

    public static double InvMercY(double y) => Math.Atan(Math.Sinh(y)) * 180 / Math.PI;
}
