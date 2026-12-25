using System.Globalization;
using FarmSat.Core;
using FarmSat.Core.Analysis;
using FarmSat.Core.Crops;
using FarmSat.Core.Geo;
using FarmSat.Core.Reports;
using FarmSat.Pdf;

return await Cli.RunAsync(args);

static class Cli
{
    private const string Help = """
    FarmSat 0.1 (work in progress, not for production use)
    Satellite image + crop health (NDVI, SAVI), moisture (NDMI) and open water (NDWI) for a farm field, from free Sentinel-2 data.

    Usage:
      farmsat check --geojson field.geojson [options]
      farmsat check --kml field.kml [options]
      farmsat check --lat 30.40 --lon 30.37 --radius 400 [options]
      farmsat trend --geojson field.geojson [--days 180] [--fail-on-alert] [options]
      farmsat report --geojson field.geojson [--lang ar|en] [--trend-days 180] [options]
      farmsat compare --geojson field.geojson --before 2026-09-01 --after 2026-12-01 [options]
      farmsat radar --geojson field.geojson [--days 90] [--source planetary|demo]   (experimental, Sentinel-1)
      farmsat fields --geojson farm.geojson [--lang ar|en] [options]     (a FeatureCollection, or a KML with several Placemarks)
      farmsat weather --lat 30.40 --lon 30.37 [--source open-meteo|demo] [--lang ar|en]   (rain, heat and water need this week)

    Options:
      --out <folder>        Output folder (default: farmsat-output)
      --days <n>            Look back n days for an image (default: 45)
      --to <yyyy-mm-dd>     Last day to search (default: today)
      --max-cloud <0..1>    Max share of the field under cloud (default: 0.2)
      --source <name>       auto | earth-search | aws-bucket | demo (default: auto)
      --name <text>         Field name for the report
      --crop <name>         What grows there: wheat, maize, berseem, potato, tomato, citrus, olive, date-palm.
                            The verdict then compares the field with what is normal for that crop at its age,
                            and the water need uses the crop's FAO-56 coefficient (check, report, trend, weather).
      --planted <yyyy-mm-dd> Planting date, for field crops (not needed for citrus, olive, date-palm)

    check writes: truecolor.png, ndvi.png, savi.png, ndmi.png, ndwi.png, ndvi.tif, report.json, report.md, report.html
    trend writes: trend.json, trend.csv (one row per clear image) and prints any health alerts.
                  --fail-on-alert exits with code 5 when a warning or high alert fires (for cron jobs).
    report writes: report.pdf (Arabic by default, --lang en for English) with the map, the numbers,
                   the trend and the alerts, plus everything check writes. --trend-days 0 leaves the trend out.
    radar writes: radar.csv and radar.json (VV and VH backscatter in dB per pass, one orbit) and radar-vh.png.
                  Experimental: Sentinel-1 radar from Microsoft Planetary Computer, which sees through cloud.
    weather writes: weather.json (the last 7 days and the next 7) and prints the week in plain words.
                    Free weather from Open-Meteo, no account or key.
    fields writes: fields.csv and fields.json (every field, the one that needs a look first), fields-report.pdf
                   (a ranked table, then one page per field) and a folder per field like check.
    compare writes: before/ and after/ (each like check), change.png (red = NDVI fell, blue = rose)
                    and compare.json. It uses the clearest image within --window days (default 10) of each date.
    """;

    public static async Task<int> RunAsync(string[] args)
    {
        if (args.Length == 0 || args[0] is "-h" or "--help" or "help") { Console.WriteLine(Help); return 0; }
        if (args[0] is not ("check" or "trend" or "report" or "compare" or "fields" or "radar" or "weather")) { Console.Error.WriteLine($"Unknown command '{args[0]}'.\n\n{Help}"); return 2; }

        var opts = ParseOptions(args.Skip(1).ToArray());
        if (opts is null) return 2;

        if (args[0] == "fields") return await FieldsAsync(opts);

        Field field;
        try { field = BuildField(opts); }
        catch (Exception e) when (e is FormatException or ArgumentException or IOException)
        {
            Console.Error.WriteLine($"Could not read the field: {e.Message}");
            return 2;
        }

        CropPlan? crop;
        try { crop = CropCatalog.Plan(opts.GetValueOrDefault("crop"), opts.GetValueOrDefault("planted"), DateOnly.FromDateTime(DateTime.UtcNow)); }
        catch (ArgumentException e)
        {
            Console.Error.WriteLine(e.Message);
            return 2;
        }

        string source = opts.GetValueOrDefault("source", "auto");
        if (args[0] == "trend") return await TrendAsync(field, source, opts, crop);
        if (args[0] == "compare") return await CompareAsync(field, source, opts);
        if (args[0] == "radar") return await RadarAsync(field, opts);
        if (args[0] == "weather") return await WeatherAsync(field, opts, crop);
        var analysisOptions = new AnalysisOptions
        {
            Days = int.Parse(opts.GetValueOrDefault("days", "45"), CultureInfo.InvariantCulture),
            MaxFieldCloud = double.Parse(opts.GetValueOrDefault("max-cloud", "0.2"), CultureInfo.InvariantCulture),
            To = opts.TryGetValue("to", out var to) ? DateOnly.Parse(to, CultureInfo.InvariantCulture) : null,
        };
        string outDir = opts.GetValueOrDefault("out", "farmsat-output");

        Console.WriteLine($"Field '{field.Name}', {field.AreaHectares():0.0} ha. Searching {source} for the last {analysisOptions.Days} days...");
        using var http = FarmSatServices.CreateHttpClient();
        var analyzer = FarmSatServices.CreateAnalyzer(source, http);
        try
        {
            var result = await analyzer.AnalyzeAsync(field, analysisOptions);
            ReportWriter.WriteFolder(result, outDir, crop);
            if (args[0] == "report")
            {
                int trendDays = int.Parse(opts.GetValueOrDefault("trend-days", "180"), CultureInfo.InvariantCulture);
                TrendResult? trend = null;
                if (trendDays > 0)
                {
                    Console.WriteLine($"Reading the last {trendDays} days for the trend...");
                    trend = await analyzer.TrendAsync(field, new TrendOptions { Days = trendDays, To = analysisOptions.To });
                    ReportWriter.WriteTrend(trend, outDir, crop);
                }
                string lang = opts.GetValueOrDefault("lang", "ar");
                File.WriteAllBytes(Path.Combine(outDir, "report.pdf"), PdfReport.Render(result, trend, lang, crop));
                Console.WriteLine($"PDF report ({(lang == "en" ? "English" : "Arabic")}): {Path.GetFullPath(Path.Combine(outDir, "report.pdf"))}");
            }
            Console.WriteLine();
            Console.WriteLine($"Image: {result.Scene.Datetime:yyyy-MM-dd} {result.Scene.Id} ({result.Scene.Source})");
            Console.WriteLine($"Cloud over field: {Pct.Of(result.FieldCloudFraction)}, clear pixels: {Pct.Of(result.ValidFraction)}");
            Console.WriteLine($"NDVI mean {result.Ndvi.Mean:0.00}, SAVI mean {result.Savi.Mean:0.00}" +
                (result.Ndmi is { } m ? $", NDMI (moisture) mean {m.Mean:0.00}" : "") +
                (result.WaterShare is { } ws ? $", open water {Pct.Of(ws)}" : ""));
            Console.WriteLine(result.Summary.HeadlineEn);
            foreach (var d in result.Summary.DetailsEn) Console.WriteLine($"  - {d}");
            if (crop is not null)
            {
                var a = CropAssessor.Assess(crop, result, DateOnly.FromDateTime(DateTime.UtcNow));
                Console.WriteLine($"Crop: {a.NameEn} ({a.Status}).");
                foreach (var line in a.LinesEn) Console.WriteLine($"  - {line}");
            }
            foreach (var w in result.Warnings) Console.WriteLine($"Warning: {w}");
            foreach (var n in result.Notes ?? []) Console.WriteLine($"Note: {n}");
            Console.WriteLine($"\nWrote {Path.GetFullPath(outDir)} (open report.html)");
            Console.WriteLine(ReportWriter.AttributionFor(result).TrimEnd('.') + ".");
            return 0;
        }
        catch (NoImageFoundException e)
        {
            Console.Error.WriteLine(e.Message + " Try --days 90 or a higher --max-cloud.");
            return 3;
        }
        catch (HttpRequestException e)
        {
            Console.Error.WriteLine($"Network problem: {e.Message}");
            return 4;
        }
    }

    private static async Task<int> WeatherAsync(Field field, Dictionary<string, string> opts, CropPlan? crop)
    {
        string source = opts.GetValueOrDefault("source", "open-meteo");
        bool ar = opts.GetValueOrDefault("lang", "en") == "ar";
        string outDir = opts.GetValueOrDefault("out", "farmsat-output");
        using var http = FarmSatServices.CreateHttpClient();
        try
        {
            var today = opts.TryGetValue("to", out var to) ? DateOnly.Parse(to, CultureInfo.InvariantCulture) : DateOnly.FromDateTime(DateTime.UtcNow);
            var w = await FarmSatServices.CreateWeather(source, http).GetAsync(field.Center.Lat, field.Center.Lon, today, default, crop);
            Directory.CreateDirectory(outDir);
            File.WriteAllText(Path.Combine(outDir, "weather.json"), System.Text.Json.JsonSerializer.Serialize(w, ReportWriter.Json));
            Console.WriteLine($"Weather at {w.Lat:0.####}, {w.Lon:0.####} ({w.Source}):");
            Console.WriteLine($"{"Date",-10}  {"Max",5}  {"Min",5}  {"Rain",5}  {"ET0",4}  {"Wind",4}");
            foreach (var d in w.Days)
                Console.WriteLine($"{d.Date:yyyy-MM-dd}  {d.TMaxC,5:0.0}  {d.TMinC,5:0.0}  {d.RainMm,5:0.0}  {d.Et0Mm,4:0.0}  {d.WindMaxKmh,4:0}{(d.Forecast ? "  forecast" : "")}");
            Console.WriteLine();
            foreach (var line in ar ? w.Outlook.LinesAr : w.Outlook.LinesEn) Console.WriteLine("- " + line);
            Console.WriteLine($"\nWrote {Path.GetFullPath(outDir)} (weather.json). {w.Attribution.TrimEnd('.')}.");
            return 0;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or KeyNotFoundException)
        {
            Console.Error.WriteLine($"Network problem: {e.Message}");
            return 4;
        }
    }

    private static async Task<int> RadarAsync(Field field, Dictionary<string, string> opts)
    {
        string source = opts.GetValueOrDefault("source", "planetary");
        var options = new FarmSat.Core.Radar.RadarOptions
        {
            Days = int.Parse(opts.GetValueOrDefault("days", "90"), CultureInfo.InvariantCulture),
            To = opts.TryGetValue("to", out var to) ? DateOnly.Parse(to, CultureInfo.InvariantCulture) : null,
        };
        string outDir = opts.GetValueOrDefault("out", "farmsat-output");
        Console.WriteLine($"Field '{field.Name}', {field.AreaHectares():0.0} ha. Sentinel-1 radar ({source}) for the last {options.Days} days...");
        Console.WriteLine(FarmSat.Core.Radar.RadarTrend.Experimental);
        using var http = FarmSatServices.CreateHttpClient();
        try
        {
            var t = await FarmSatServices.CreateRadarAnalyzer(source, http).TrendAsync(field, options);
            ReportWriter.WriteRadar(t, outDir);
            Console.WriteLine();
            Console.WriteLine($"{t.Points.Count} passes of the {t.OrbitState} orbit {t.RelativeOrbit} ({t.PassesFound} passes found):");
            Console.WriteLine($"{"Date",-10}  {"VV dB",6}  {"VH dB",6}  {"VH-VV",6}  Clear");
            foreach (var p in t.Points)
                Console.WriteLine($"{p.Date:yyyy-MM-dd}  {p.VvDb,6:0.0}  {p.VhDb,6:0.0}  {p.VhMinusVvDb,6:0.0}  {Pct.Of(p.ValidFraction)}");
            foreach (var w in t.Warnings) Console.WriteLine($"Warning: {w}");
            Console.WriteLine($"\nWrote {Path.GetFullPath(outDir)} (radar.csv, radar.json, radar-vh.png)");
            Console.WriteLine(ReportWriter.AttributionFor(t) + ".");
            return t.Points.Count == 0 ? 3 : 0;
        }
        catch (NoImageFoundException e)
        {
            Console.Error.WriteLine(e.Message);
            return 3;
        }
        catch (HttpRequestException e)
        {
            Console.Error.WriteLine($"Network problem: {e.Message}");
            return 4;
        }
    }

    private static async Task<int> FieldsAsync(Dictionary<string, string> opts)
    {
        IReadOnlyList<Field> fields;
        try
        {
            string path = opts.GetValueOrDefault("geojson") ?? opts.GetValueOrDefault("kml") ?? throw new ArgumentException("fields needs --geojson or --kml.");
            fields = FieldParser.ManyFromFile(path);
        }
        catch (Exception e) when (e is FormatException or ArgumentException or IOException or System.Text.Json.JsonException)
        {
            Console.Error.WriteLine($"Could not read the fields: {e.Message}");
            return 2;
        }
        string source = opts.GetValueOrDefault("source", "auto");
        var options = new AnalysisOptions
        {
            Days = int.Parse(opts.GetValueOrDefault("days", "45"), CultureInfo.InvariantCulture),
            MaxFieldCloud = double.Parse(opts.GetValueOrDefault("max-cloud", "0.2"), CultureInfo.InvariantCulture),
            To = opts.TryGetValue("to", out var to) ? DateOnly.Parse(to, CultureInfo.InvariantCulture) : null,
        };
        string outDir = opts.GetValueOrDefault("out", "farmsat-output");
        Console.WriteLine($"{fields.Count} fields, {fields.Sum(f => f.AreaHectares()):0.0} ha. Searching {source} for the last {options.Days} days...");
        using var http = FarmSatServices.CreateHttpClient();
        MultiFieldResult m;
        try { m = await MultiField.RunAsync(FarmSatServices.CreateAnalyzer(source, http), fields, options); }
        catch (ArgumentException e)
        {
            Console.Error.WriteLine(e.Message);
            return 2;
        }
        ReportWriter.WriteFields(m, outDir);
        string lang = opts.GetValueOrDefault("lang", "ar");
        if (m.Fields.Any(f => f.Result is not null))
            File.WriteAllBytes(Path.Combine(outDir, "fields-report.pdf"), PdfReport.RenderMany(m, lang));

        Console.WriteLine();
        Console.WriteLine(m.HeadlineEn);
        Console.WriteLine($"{"#",-3} {"Field",-28} {"ha",8} {"Image",-10} {"NDVI",5} {"Weak",5}  Status");
        foreach (var f in m.Fields)
        {
            var r = f.Result;
            string name = f.Field.Name.Length > 28 ? f.Field.Name[..27] + "…" : f.Field.Name;
            Console.WriteLine(r is null
                ? $"{f.Rank,-3} {name,-28} {f.Field.AreaHectares(),8:0.0} {"-",-10} {"-",5} {"-",5}  {f.Error}"
                : $"{f.Rank,-3} {name,-28} {f.Field.AreaHectares(),8:0.0} {r.Scene.Datetime,-10:yyyy-MM-dd} {r.Ndvi.Mean,5:0.00} {Pct.Of(r.Classes.First(c => c.Key == "weak").Share),5}  {r.Summary.Status}");
        }
        Console.WriteLine($"\nWrote {Path.GetFullPath(outDir)} (fields.csv, fields.json, fields-report.pdf, a folder per field)");
        if (m.Fields.FirstOrDefault(f => f.Result is not null)?.Result is { } any)
            Console.WriteLine(ReportWriter.AttributionFor(any).TrimEnd('.') + ".");
        return m.Fields.All(f => f.Result is null) ? 3 : 0;
    }

    private static async Task<int> CompareAsync(Field field, string source, Dictionary<string, string> opts)
    {
        if (!opts.TryGetValue("before", out var b) || !opts.TryGetValue("after", out var a)
            || !DateOnly.TryParseExact(b, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var before)
            || !DateOnly.TryParseExact(a, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var after))
        {
            Console.Error.WriteLine("compare needs --before and --after as yyyy-mm-dd.");
            return 2;
        }
        var options = new AnalysisOptions
        {
            MaxFieldCloud = double.Parse(opts.GetValueOrDefault("max-cloud", "0.2"), CultureInfo.InvariantCulture),
            WindowDays = int.Parse(opts.GetValueOrDefault("window", "10"), CultureInfo.InvariantCulture),
        };
        string outDir = opts.GetValueOrDefault("out", "farmsat-output");
        Console.WriteLine($"Field '{field.Name}', {field.AreaHectares():0.0} ha. Comparing {before:yyyy-MM-dd} with {after:yyyy-MM-dd} ({source})...");
        using var http = FarmSatServices.CreateHttpClient();
        var analyzer = FarmSatServices.CreateAnalyzer(source, http);
        try
        {
            var c = await Compare.RunAsync(analyzer, field, before, after, options);
            ReportWriter.WriteCompare(c, outDir);
            Console.WriteLine();
            Console.WriteLine($"Before: {c.Before.Scene.Datetime:yyyy-MM-dd} {c.Before.Scene.Id}, NDVI mean {c.Before.Ndvi.Mean:0.00}");
            Console.WriteLine($"After:  {c.After.Scene.Datetime:yyyy-MM-dd} {c.After.Scene.Id}, NDVI mean {c.After.Ndvi.Mean:0.00}");
            Console.WriteLine(c.HeadlineEn);
            Console.WriteLine($"  Mean change {c.Change.MeanChange:+0.00;-0.00;0.00}; rose on {Pct.Of(c.Change.ImprovedShare)}, fell on {Pct.Of(c.Change.DeclinedShare)} (by more than {c.Change.Threshold:0.00}).");
            foreach (var w in c.Warnings) Console.WriteLine($"Warning: {w}");
            Console.WriteLine($"\nWrote {Path.GetFullPath(outDir)} (change.png, compare.json, before/, after/)");
            Console.WriteLine(ReportWriter.AttributionFor(c.After).TrimEnd('.') + ".");
            return 0;
        }
        catch (NoImageFoundException e)
        {
            Console.Error.WriteLine(e.Message + " Try a wider --window or a higher --max-cloud.");
            return 3;
        }
        catch (HttpRequestException e)
        {
            Console.Error.WriteLine($"Network problem: {e.Message}");
            return 4;
        }
    }

    private static async Task<int> TrendAsync(Field field, string source, Dictionary<string, string> opts, CropPlan? crop)
    {
        var options = new TrendOptions
        {
            Days = int.Parse(opts.GetValueOrDefault("days", "180"), CultureInfo.InvariantCulture),
            MaxFieldCloud = double.Parse(opts.GetValueOrDefault("max-cloud", "0.3"), CultureInfo.InvariantCulture),
            To = opts.TryGetValue("to", out var to) ? DateOnly.Parse(to, CultureInfo.InvariantCulture) : null,
        };
        string outDir = opts.GetValueOrDefault("out", "farmsat-output");
        Console.WriteLine($"Field '{field.Name}', {field.AreaHectares():0.0} ha. Reading every clear image from {source} in the last {options.Days} days...");
        using var http = FarmSatServices.CreateHttpClient();
        try
        {
            var t = await FarmSatServices.CreateAnalyzer(source, http).TrendAsync(field, options);
            ReportWriter.WriteTrend(t, outDir, crop);
            Console.WriteLine($"\n{t.Points.Count} clear images ({t.ScenesFound} dates found, {t.ScenesSkippedForCloud} too cloudy).");
            Console.WriteLine("date        NDVI median  low share");
            foreach (var p in t.Points) Console.WriteLine($"{p.Date:yyyy-MM-dd}  {p.NdviMedian,11:0.00}  {Pct.Of(p.LowShare),9}");
            foreach (var a in t.Alerts) Console.WriteLine($"Alert ({a.Severity}): {a.MessageEn}");
            if (t.Alerts.Count == 0) Console.WriteLine("No health alerts.");
            foreach (var w in t.Warnings) Console.WriteLine($"Warning: {w}");
            foreach (var n in t.Notes ?? []) Console.WriteLine($"Note: {n}");
            Console.WriteLine($"\nWrote {Path.GetFullPath(outDir)} (trend.json, trend.csv)");
            Console.WriteLine(ReportWriter.AttributionFor(t).TrimEnd('.') + ".");
            bool fail = opts.GetValueOrDefault("fail-on-alert", "false") is "true" or "1" or "yes";
            return fail && t.Alerts.Any(a => a.Severity is "warning" or "high") ? 5 : 0;
        }
        catch (NoImageFoundException e)
        {
            Console.Error.WriteLine(e.Message + " Try a longer --days.");
            return 3;
        }
        catch (HttpRequestException e)
        {
            Console.Error.WriteLine($"Network problem: {e.Message}");
            return 4;
        }
    }

    private static Field BuildField(Dictionary<string, string> o)
    {
        Field f;
        if (o.TryGetValue("geojson", out var g)) f = FieldParser.FromFile(g);
        else if (o.TryGetValue("kml", out var k)) f = FieldParser.FromFile(k);
        else if (o.TryGetValue("lat", out var lat) && o.TryGetValue("lon", out var lon))
        {
            double radius = double.Parse(o.GetValueOrDefault("radius", "300"), CultureInfo.InvariantCulture);
            f = Field.Circle(new GeoPoint(double.Parse(lon, CultureInfo.InvariantCulture), double.Parse(lat, CultureInfo.InvariantCulture)), radius);
        }
        else throw new ArgumentException("Give --geojson, --kml, or --lat and --lon.");
        return o.TryGetValue("name", out var name) ? new Field(f.Ring, name) : f;
    }

    private static Dictionary<string, string>? ParseOptions(string[] args)
    {
        var d = new Dictionary<string, string>();
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--fail-on-alert") { d["fail-on-alert"] = "true"; continue; }
            if (!args[i].StartsWith("--") || i + 1 >= args.Length)
            {
                Console.Error.WriteLine($"Unexpected argument '{args[i]}'.\n\n{Help}");
                return null;
            }
            d[args[i][2..]] = args[++i];
        }
        return d;
    }
}
