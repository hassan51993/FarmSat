using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using FarmSat.Core.Analysis;
using FarmSat.Core.Raster;

namespace FarmSat.Core.Reports;

/// <summary>Writes the result to a folder: PNG images, an NDVI GeoTIFF, report.json, report.md and report.html.</summary>
public static class ReportWriter
{
    public const string Attribution = "Contains modified Copernicus Sentinel data";
    public const string Disclaimer = "Work in progress, not for production use. NDVI and SAVI are indicators, not a diagnosis.";

    public static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static bool IsDemo(AnalysisResult r) => r.Scene.Source == "demo";

    public static string AttributionFor(AnalysisResult r) => IsDemo(r)
        ? "Demo data: a made-up scene, not a real satellite image."
        : $"{Attribution} {r.Scene.Datetime.Year}";

    public static object ToJsonModel(AnalysisResult r, Crops.CropPlan? crop = null)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var assessment = crop is null ? null : Crops.CropAssessor.Assess(crop, r, today);
        return ToJsonModel(r, assessment, today);
    }

    private static object ToJsonModel(AnalysisResult r, Crops.CropAssessment? crop, DateOnly today) => new
    {
        tool = "FarmSat",
        version = typeof(ReportWriter).Assembly.GetName().Version?.ToString(3),
        disclaimer = Disclaimer,
        attribution = AttributionFor(r),
        field = new { name = r.FieldName, areaHectares = Math.Round(r.AreaHectares, 2) },
        scene = new { id = r.Scene.Id, datetime = r.Scene.Datetime, platform = r.Scene.Platform, sceneCloudCover = Math.Round(r.Scene.SceneCloudCover, 1), source = r.Scene.Source },
        fieldCloudFraction = Math.Round(r.FieldCloudFraction, 3),
        validFraction = Math.Round(r.ValidFraction, 3),
        ndvi = r.Ndvi,
        savi = r.Savi,
        ndmi = r.Ndmi,
        ndwi = r.Ndwi,
        waterShare = r.WaterShare,
        classes = r.Classes.Select(c => new { c.Key, c.LabelAr, c.LabelEn, share = Math.Round(c.Share, 3), c.Color }),
        summary = r.Summary,
        plain = PlainVerdictBuilder.Build(r, today, crop),
        crop,
        zones = ZonesJson(ManagementZones.Build(r)),
        imageBounds = new { west = r.ImageBounds.MinLon, south = r.ImageBounds.MinLat, east = r.ImageBounds.MaxLon, north = r.ImageBounds.MaxLat },
        image = new { width = r.ImageWidth, height = r.ImageHeight },
        warnings = r.Warnings,
        notes = r.Notes ?? [],
        legend = ColorRamp.LegendStops.Select(s => new { value = s.Value, color = s.Hex }),
        moistureLegend = ColorRamp.Moisture.LegendStops.Select(s => new { value = s.Value, color = s.Hex }),
        waterLegend = ColorRamp.Water.LegendStops.Select(s => new { value = s.Value, color = s.Hex }),
    };

    public static object ZonesJson(ZonesResult z) => new
    {
        uniform = z.Uniform,
        lowThreshold = z.LowThreshold,
        highThreshold = z.HighThreshold,
        zones = z.Zones,
        linesAr = z.LinesAr,
        linesEn = z.LinesEn,
    };

    public static string AttributionFor(TrendResult t) => t.Source == "demo"
        ? "Demo data: made-up scenes, not real satellite images."
        : t.From.Year == t.To.Year ? $"{Attribution} {t.To.Year}" : $"{Attribution} {t.From.Year}-{t.To.Year}";

    public static object ToJsonModel(TrendResult t, Crops.CropPlan? crop = null) => new
    {
        tool = "FarmSat",
        version = typeof(ReportWriter).Assembly.GetName().Version?.ToString(3),
        disclaimer = Disclaimer,
        attribution = AttributionFor(t),
        field = new { name = t.FieldName, areaHectares = Math.Round(t.AreaHectares, 2) },
        from = t.From,
        to = t.To,
        source = t.Source,
        scenesFound = t.ScenesFound,
        scenesSkippedForCloud = t.ScenesSkippedForCloud,
        points = t.Points,
        // With a crop: the NDVI range of a healthy field of that crop at each date, to draw next to the field's own line.
        expected = crop is null ? null : Crops.CropCatalog.Curve(crop, t.From, t.To)
            .Select(d => new { date = d.Date, low = d.NdviLow, high = d.NdviHigh, stage = d.Stage, phaseAr = d.Phase?.NameAr, phaseEn = d.Phase?.NameEn }),
        alerts = t.Alerts,
        warnings = t.Warnings,
        notes = t.Notes ?? [],
    };

    /// <summary>One row per clear image, for a spreadsheet.</summary>
    public static string TrendCsv(TrendResult t)
    {
        var sb = new StringBuilder("date,scene_id,ndvi_median,ndvi_mean,ndvi_p10,ndvi_p90,savi_median,low_share,valid_fraction,field_cloud_fraction,ndmi_median,water_share\n");
        foreach (var p in t.Points)
            sb.AppendLine(string.Join(',', p.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), p.SceneId,
                F(p.NdviMedian), F(p.NdviMean), F(p.NdviP10), F(p.NdviP90), F(p.SaviMedian), F(p.LowShare), F(p.ValidFraction), F(p.FieldCloudFraction),
                p.NdmiMedian is { } m ? F(m) : "", p.WaterShare is { } w ? F(w) : ""));
        return sb.ToString();
        static string F(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
    }

    public static void WriteTrend(TrendResult t, string folder, Crops.CropPlan? crop = null)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "trend.json"), JsonSerializer.Serialize(ToJsonModel(t, crop), Json));
        File.WriteAllText(Path.Combine(folder, "trend.csv"), TrendCsv(t));
    }

    public static object ToJsonModel(CompareResult c) => new
    {
        tool = "FarmSat",
        disclaimer = Disclaimer,
        before = new { date = c.Before.Scene.Datetime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), scene = c.Before.Scene.Id, ndviMean = Math.Round(c.Before.Ndvi.Mean, 3) },
        after = new { date = c.After.Scene.Datetime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), scene = c.After.Scene.Id, ndviMean = Math.Round(c.After.Ndvi.Mean, 3) },
        change = c.Change,
        headlineAr = c.HeadlineAr,
        headlineEn = c.HeadlineEn,
        changeLegend = Compare.ChangeRamp.LegendStops.Select(s => new { value = s.Value, color = s.Hex }),
        warnings = c.Warnings,
        attribution = AttributionFor(c.After),
    };

    public static string AttributionFor(Radar.RadarTrend t) => t.Source == "demo"
        ? "Demo data: made-up radar passes, not real satellite images"
        : $"{Attribution} {t.To.Year}, via Microsoft Planetary Computer";

    public static object ToJsonModel(Radar.RadarTrend t) => new
    {
        tool = "FarmSat",
        experimental = Radar.RadarTrend.Experimental,
        experimentalAr = Radar.RadarTrend.ExperimentalAr,
        field = new { name = t.FieldName, areaHectares = Math.Round(t.AreaHectares, 2) },
        from = t.From.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        to = t.To.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        source = t.Source,
        orbitState = t.OrbitState,
        relativeOrbit = t.RelativeOrbit,
        passesFound = t.PassesFound,
        points = t.Points,
        imageBounds = new { west = t.ImageBounds.MinLon, south = t.ImageBounds.MinLat, east = t.ImageBounds.MaxLon, north = t.ImageBounds.MaxLat },
        legend = Radar.RadarAnalyzer.Ramp.LegendStops.Select(s => new { value = s.Value, color = s.Hex }),
        warnings = t.Warnings,
        attribution = AttributionFor(t),
    };

    public static void WriteRadar(Radar.RadarTrend t, string folder)
    {
        Directory.CreateDirectory(folder);
        var sb = new StringBuilder("date,scene_id,vv_db,vh_db,vh_minus_vv_db,valid_fraction\n");
        foreach (var p in t.Points)
            sb.AppendLine(string.Join(',', p.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), p.SceneId, F(p.VvDb), F(p.VhDb), F(p.VhMinusVvDb), F(p.ValidFraction)));
        File.WriteAllText(Path.Combine(folder, "radar.csv"), sb.ToString());
        File.WriteAllText(Path.Combine(folder, "radar.json"), JsonSerializer.Serialize(ToJsonModel(t), Json));
        if (t.LatestVhPng is not null) File.WriteAllBytes(Path.Combine(folder, "radar-vh.png"), t.LatestVhPng);
    }

    public static string FieldsCsv(MultiFieldResult m)
    {
        var sb = new System.Text.StringBuilder("rank,name,area_ha,status,image_date,cloud_over_field,ndvi_mean,ndvi_median,ndmi_mean,weak_share,bare_share,water_share,error\n");
        static string Q(string s) => s.Contains(',') || s.Contains('"') ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
        string F(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
        foreach (var f in m.Fields)
        {
            var r = f.Result;
            sb.Append(CultureInfo.InvariantCulture, $"{f.Rank},{Q(f.Field.Name)},{F(f.Field.AreaHectares())},");
            sb.Append(r is null
                ? $",,,,,,,,,{Q(f.Error ?? "")}\n"
                : $"{r.Summary.Status},{r.Scene.Datetime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)},{F(r.FieldCloudFraction)},{F(r.Ndvi.Mean)},{F(r.Ndvi.Median)},{(r.Ndmi is { } n ? F(n.Mean) : "")},{F(r.Classes.First(c => c.Key == "weak").Share)},{F(r.Classes.First(c => c.Key == "bare").Share)},{(r.WaterShare is { } ws ? F(ws) : "")},\n");
        }
        return sb.ToString();
    }

    public static void WriteFields(MultiFieldResult m, string folder)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "fields.csv"), FieldsCsv(m));
        File.WriteAllText(Path.Combine(folder, "fields.json"), JsonSerializer.Serialize(new
        {
            tool = "FarmSat",
            disclaimer = Disclaimer,
            headlineAr = m.HeadlineAr,
            headlineEn = m.HeadlineEn,
            totalAreaHectares = m.TotalAreaHectares,
            needAttention = m.NeedAttention,
            fields = m.Fields.Select(f => new { rank = f.Rank, name = f.Field.Name, error = f.Error, report = f.Result is { } r ? ToJsonModel(r) : null }),
        }, Json));
        foreach (var f in m.Fields.Where(f => f.Result is not null))
            WriteFolder(f.Result!, Path.Combine(folder, $"{f.Rank:00}-{SafeName(f.Field.Name)}"));
    }

    private static string SafeName(string name)
    {
        var chars = name.Select(ch => char.IsLetterOrDigit(ch) || ch is '-' or '_' ? ch : '-').ToArray();
        string s = new string(chars).Trim('-');
        return s.Length == 0 ? "field" : s.Length > 40 ? s[..40] : s;
    }

    public static void WriteCompare(CompareResult c, string folder)
    {
        WriteFolder(c.Before, Path.Combine(folder, "before"));
        WriteFolder(c.After, Path.Combine(folder, "after"));
        File.WriteAllBytes(Path.Combine(folder, "change.png"), c.ChangePng);
        File.WriteAllText(Path.Combine(folder, "compare.json"), JsonSerializer.Serialize(ToJsonModel(c), Json));
    }

    public static void WriteFolder(AnalysisResult r, string folder, Crops.CropPlan? crop = null)
    {
        Directory.CreateDirectory(folder);
        foreach (var (name, bytes) in Files(r, crop))
            File.WriteAllBytes(Path.Combine(folder, name), bytes);
    }

    /// <summary>Every output file of one analysis: pictures, GeoTIFFs for GIS tools, the report and a one-row CSV.</summary>
    public static IEnumerable<(string Name, byte[] Bytes)> Files(AnalysisResult r, Crops.CropPlan? crop = null)
    {
        yield return ("truecolor.png", r.TrueColorPng);
        yield return ("ndvi.png", r.NdviPng);
        yield return ("savi.png", r.SaviPng);
        if (r.NdmiPng is not null) yield return ("ndmi.png", r.NdmiPng);
        if (r.NdwiPng is not null) yield return ("ndwi.png", r.NdwiPng);
        var zones = ManagementZones.Build(r);
        yield return ("zones.png", zones.Png);
        yield return ("ndvi.tif", NdviGeoTiff(r));
        yield return ("zones.tif", ZonesGeoTiff(r, zones));
        yield return ("report.json", Encoding.UTF8.GetBytes(JsonSerializer.Serialize(ToJsonModel(r, crop), Json)));
        yield return ("report.md", Encoding.UTF8.GetBytes(Markdown(r)));
        yield return ("report.html", Encoding.UTF8.GetBytes(Html(r)));
        yield return ("summary.csv", Encoding.UTF8.GetBytes(SummaryCsv(r, zones, crop)));
    }

    /// <summary>All the files of one analysis in a zip, with the field outline as GeoJSON and a short read-me.</summary>
    public static byte[] ExportZip(AnalysisResult r, Geo.Field field, Crops.CropPlan? crop = null)
    {
        using var ms = new MemoryStream();
        using (var zip = new System.IO.Compression.ZipArchive(ms, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
        {
            void Add(string name, byte[] bytes)
            {
                var e = zip.CreateEntry(name, System.IO.Compression.CompressionLevel.Optimal);
                using var s = e.Open();
                s.Write(bytes);
            }
            foreach (var (name, bytes) in Files(r, crop)) Add(name, bytes);
            var feature = new { type = "Feature", properties = new { name = r.FieldName }, geometry = field.ToGeoJsonGeometry() };
            Add("field.geojson", Encoding.UTF8.GetBytes(JsonSerializer.Serialize(feature, Json)));
            Add("README.txt", Encoding.UTF8.GetBytes(ExportReadme(r)));
        }
        return ms.ToArray();
    }

    private static string ExportReadme(AnalysisResult r) => $"""
        FarmSat export for "{r.FieldName}", image {r.Scene.Id} of {r.Scene.Datetime:yyyy-MM-dd}.

        ndvi.tif    NDVI as UInt16 in EPSG:3857: value = (NDVI + 1) * 10000, 0 = no data. Opens in QGIS.
        zones.tif   Management zones as UInt16 in EPSG:3857: 0 no data, 1 weak, 2 middle, 3 strong.
        *.png       The map layers (true colour, NDVI, SAVI, moisture, water, zones), north up.
        summary.csv One row with the field's numbers, for a spreadsheet.
        report.*    The full report as JSON, Markdown and HTML.
        field.geojson  The field outline.

        {Disclaimer}
        {AttributionFor(r)}.
        """;

    public static string SummaryCsv(AnalysisResult r, ZonesResult zones, Crops.CropPlan? crop = null)
    {
        double Share(string key) => r.Classes.FirstOrDefault(c => c.Key == key)?.Share ?? 0;
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var assessment = crop is null ? null : Crops.CropAssessor.Assess(crop, r, today);
        var plain = PlainVerdictBuilder.Build(r, today, assessment);
        string Q(string s) => s.Contains(',') || s.Contains('"') ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
        string N(double? v, string f = "0.###") => v is null ? "" : v.Value.ToString(f, CultureInfo.InvariantCulture);
        var head = "name,area_ha,image_date,scene_id,cloud_over_field,ndvi_mean,ndvi_median,savi_mean,ndmi_mean,water_share,healthy_share,moderate_share,weak_share,bare_share,light,weak_zone_ha,middle_zone_ha,strong_zone_ha,crop,planted,crop_status,expected_ndvi_low,expected_ndvi_high";
        double? Zone(int id) => zones.Zones.FirstOrDefault(z => z.Id == id)?.AreaHectares;
        var row = string.Join(',', Q(r.FieldName), N(r.AreaHectares, "0.##"), r.Scene.Datetime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), Q(r.Scene.Id),
            N(r.FieldCloudFraction), N(r.Ndvi.Mean), N(r.Ndvi.Median), N(r.Savi.Mean), N(r.Ndmi?.Mean), N(r.WaterShare),
            N(Share("healthy")), N(Share("moderate")), N(Share("weak")), N(Share("bare")), plain.Light, N(Zone(1), "0.##"), N(Zone(2), "0.##"), N(Zone(3), "0.##"),
            assessment?.Key ?? "", assessment?.Planted?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "", assessment?.Status ?? "",
            N(assessment?.ExpectedLow), N(assessment?.ExpectedHigh));
        return head + "\n" + row + "\n";
    }

    /// <summary>
    /// NDVI as a GeoTIFF in Web Mercator (EPSG:3857), stored as UInt16: value = (NDVI + 1) * 10000, 0 = no data.
    /// </summary>
    public static byte[] NdviGeoTiff(AnalysisResult r)
    {
        const double R = 6378137.0;
        var data = new ushort[r.NdviGrid.Length];
        for (int i = 0; i < data.Length; i++)
        {
            float v = r.NdviGrid[i];
            data[i] = float.IsNaN(v) ? (ushort)0 : (ushort)Math.Clamp(Math.Round((v + 1) * 10000), 1, 20000);
        }
        double pixel = (r.ImageBounds.MaxLon - r.ImageBounds.MinLon) / r.ImageWidth * Math.PI / 180 * R;
        double originX = r.ImageBounds.MinLon * Math.PI / 180 * R;
        double originY = OutputGrid.MercY(r.ImageBounds.MaxLat) * R;
        return CogWriter.Write(data, r.ImageWidth, r.ImageHeight, 1, 16, originX, originY, pixel, 3857);
    }

    /// <summary>The management zones as a GeoTIFF in Web Mercator (EPSG:3857), UInt16: 0 no data, 1 weak, 2 middle, 3 strong.</summary>
    public static byte[] ZonesGeoTiff(AnalysisResult r, ZonesResult z)
    {
        const double R = 6378137.0;
        var data = z.Ids.Select(b => (ushort)b).ToArray();
        double pixel = (r.ImageBounds.MaxLon - r.ImageBounds.MinLon) / r.ImageWidth * Math.PI / 180 * R;
        double originX = r.ImageBounds.MinLon * Math.PI / 180 * R;
        double originY = OutputGrid.MercY(r.ImageBounds.MaxLat) * R;
        return CogWriter.Write(data, r.ImageWidth, r.ImageHeight, 1, 16, originX, originY, pixel, 3857);
    }

    private static string P(double v) => Pct.Of(v);
    private static string F(double v) => v.ToString("0.00", CultureInfo.InvariantCulture);

    public static string Markdown(AnalysisResult r)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"# FarmSat: {r.FieldName}");
        sb.AppendLine();
        sb.AppendLine($"> {Disclaimer}");
        sb.AppendLine();
        sb.AppendLine($"**{r.Summary.HeadlineAr}**");
        foreach (var d in r.Summary.DetailsAr) sb.AppendLine($"- {d}");
        sb.AppendLine();
        sb.AppendLine($"**{r.Summary.HeadlineEn}**");
        foreach (var d in r.Summary.DetailsEn) sb.AppendLine($"- {d}");
        sb.AppendLine();
        sb.AppendLine("| | |");
        sb.AppendLine("| --- | --- |");
        sb.AppendLine($"| Image date | {r.Scene.Datetime:yyyy-MM-dd} ({r.Scene.Platform}) |");
        sb.AppendLine($"| Scene | {r.Scene.Id} via {r.Scene.Source} |");
        sb.AppendLine($"| Field area | {r.AreaHectares:0.0} ha |");
        sb.AppendLine($"| Cloud over field | {P(r.FieldCloudFraction)} |");
        sb.AppendLine($"| Clear pixels used | {P(r.ValidFraction)} |");
        sb.AppendLine($"| NDVI mean / median | {F(r.Ndvi.Mean)} / {F(r.Ndvi.Median)} |");
        sb.AppendLine($"| SAVI mean / median | {F(r.Savi.Mean)} / {F(r.Savi.Median)} |");
        sb.AppendLine();
        sb.AppendLine("| Class | الفئة | Share |");
        sb.AppendLine("| --- | --- | --- |");
        foreach (var c in r.Classes) sb.AppendLine($"| {c.LabelEn} | {c.LabelAr} | {P(c.Share)} |");
        if (r.Warnings.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("Warnings:");
            foreach (var w in r.Warnings) sb.AppendLine($"- {w}");
        }
        sb.AppendLine();
        sb.AppendLine("![True colour](truecolor.png) ![NDVI](ndvi.png) ![SAVI](savi.png)" + (r.NdmiPng is null ? "" : " ![NDMI](ndmi.png)") + (r.NdwiPng is null ? "" : " ![NDWI](ndwi.png)"));
        sb.AppendLine();
        sb.AppendLine(AttributionFor(r) + ".");
        return sb.ToString();
    }

    public static string Html(AnalysisResult r)
    {
        string E(string s) => WebUtility.HtmlEncode(s);
        string legend = string.Join("", ColorRamp.LegendStops.Select(s => $"<span style=\"background:{s.Hex}\">{s.Value:0.00}</span>"));
        string classes = string.Join("", r.Classes.Select(c =>
            $"<tr><td><i style=\"background:{c.Color}\"></i>{E(c.LabelAr)}</td><td>{E(c.LabelEn)}</td><td>{P(c.Share)}</td></tr>"));
        return $$"""
        <!doctype html>
        <html lang="ar" dir="rtl"><head><meta charset="utf-8"><title>FarmSat: {{E(r.FieldName)}}</title>
        <style>
        body{font-family:system-ui,"Segoe UI",Tahoma,sans-serif;max-width:960px;margin:24px auto;padding:0 16px;color:#1d2a1f}
        .wip{background:#fff4d6;border:1px solid #e8c36a;padding:8px 12px;border-radius:8px}
        .imgs{display:flex;gap:12px;flex-wrap:wrap}.imgs figure{margin:0}.imgs img{max-width:300px;image-rendering:pixelated;border:1px solid #ccc;background:#eee}
        table{border-collapse:collapse;margin:12px 0}td{padding:4px 10px;border-bottom:1px solid #ddd}
        i{display:inline-block;width:12px;height:12px;margin-inline-end:6px;border-radius:2px}
        .legend span{display:inline-block;padding:2px 8px;color:#fff;font-size:12px}
        .en{direction:ltr;text-align:left;color:#444}
        </style></head><body>
        <p class="wip en">{{E(Disclaimer)}}</p>
        <h1>{{E(r.FieldName)}}</h1>
        <h2>{{E(r.Summary.HeadlineAr)}}</h2>
        <ul>{{string.Join("", r.Summary.DetailsAr.Select(d => $"<li>{E(d)}</li>"))}}</ul>
        <div class="en"><strong>{{E(r.Summary.HeadlineEn)}}</strong><ul>{{string.Join("", r.Summary.DetailsEn.Select(d => $"<li>{E(d)}</li>"))}}</ul></div>
        <div class="imgs">
        <figure><img src="truecolor.png" alt="true colour"><figcaption>صورة طبيعية</figcaption></figure>
        <figure><img src="ndvi.png" alt="NDVI"><figcaption>NDVI</figcaption></figure>
        <figure><img src="savi.png" alt="SAVI"><figcaption>SAVI</figcaption></figure>
        {{(r.NdmiPng is null ? "" : "<figure><img src=\"ndmi.png\" alt=\"NDMI\"><figcaption>NDMI (moisture)</figcaption></figure>")}}
        {{(r.NdwiPng is null ? "" : "<figure><img src=\"ndwi.png\" alt=\"NDWI\"><figcaption>NDWI (open water)</figcaption></figure>")}}
        </div>
        <p class="legend" dir="ltr">{{legend}}</p>
        <table>{{classes}}</table>
        <table>
        <tr><td>تاريخ الصورة</td><td dir="ltr">{{r.Scene.Datetime:yyyy-MM-dd}} ({{E(r.Scene.Platform ?? "")}})</td></tr>
        <tr><td>المساحة</td><td dir="ltr">{{r.AreaHectares:0.0}} ha</td></tr>
        <tr><td>السحاب فوق الأرض</td><td dir="ltr">{{P(r.FieldCloudFraction)}}</td></tr>
        <tr><td>NDVI</td><td dir="ltr">mean {{F(r.Ndvi.Mean)}}, median {{F(r.Ndvi.Median)}}</td></tr>
        <tr><td>SAVI</td><td dir="ltr">mean {{F(r.Savi.Mean)}}, median {{F(r.Savi.Median)}}</td></tr>
        </table>
        <p class="en">{{E(AttributionFor(r))}}. Scene {{E(r.Scene.Id)}} via {{E(r.Scene.Source)}}.</p>
        </body></html>
        """;
    }
}
