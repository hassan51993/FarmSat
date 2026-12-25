using FarmSat.Core.Crops;
using System.Text.Json;
using FarmSat.Core;
using FarmSat.Core.Analysis;
using FarmSat.Core.Geo;
using FarmSat.Core.Reports;
using FarmSat.Pdf;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton(_ => FarmSatServices.CreateHttpClient());
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p.WithOrigins("http://localhost:5173").AllowAnyHeader().AllowAnyMethod()));
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase);

var app = builder.Build();
string defaultSource = Environment.GetEnvironmentVariable("FARMSAT_SOURCE") ?? "auto";

app.UseCors();
app.UseDefaultFiles();
var contentTypes = new Microsoft.AspNetCore.StaticFiles.FileExtensionContentTypeProvider();
contentTypes.Mappings[".webmanifest"] = "application/manifest+json";
app.UseStaticFiles(new StaticFileOptions
{
    ContentTypeProvider = contentTypes,
    // The service worker must be checked for updates on every visit.
    OnPrepareResponse = ctx =>
    {
        if (ctx.File.Name == "sw.js") ctx.Context.Response.Headers.CacheControl = "no-cache";
    },
});

app.MapGet("/api/health", () => Results.Ok(new { status = "ok", version = "0.1.0-alpha", source = defaultSource, disclaimer = ReportWriter.Disclaimer }));

app.MapPost("/api/analyze", async (AnalyzeRequest req, HttpClient http, CancellationToken ct) =>
{
    if (FieldFrom(req, out var field) is { } bad) return bad;
    if (CropFrom(req, out var crop) is { } badCrop) return badCrop;

    // The server's source is the default; a request may only switch to the offline demo.
    string source = req.Source == "demo" ? "demo" : defaultSource;
    var analyzer = FarmSatServices.CreateAnalyzer(source, http);
    var options = new AnalysisOptions
    {
        Days = Math.Clamp(req.Days ?? 45, 5, 365),
        MaxFieldCloud = Math.Clamp(req.MaxCloud ?? 0.2, 0, 1),
    };
    try
    {
        var r = await analyzer.AnalyzeAsync(field, options, ct);
        return Results.Ok(new
        {
            report = ReportWriter.ToJsonModel(r, crop),
            field = field.ToGeoJsonGeometry(),
            cells = PlainVerdictBuilder.Cells(r),
            images = new
            {
                trueColor = "data:image/png;base64," + Convert.ToBase64String(r.TrueColorPng),
                ndvi = "data:image/png;base64," + Convert.ToBase64String(r.NdviPng),
                savi = "data:image/png;base64," + Convert.ToBase64String(r.SaviPng),
                ndmi = r.NdmiPng is null ? null : "data:image/png;base64," + Convert.ToBase64String(r.NdmiPng),
                ndwi = r.NdwiPng is null ? null : "data:image/png;base64," + Convert.ToBase64String(r.NdwiPng),
                zones = "data:image/png;base64," + Convert.ToBase64String(ManagementZones.Build(r).Png),
            },
        });
    }
    catch (NoImageFoundException e)
    {
        return Results.NotFound(new { error = "no-image", message = e.Message });
    }
    catch (HttpRequestException e)
    {
        return Results.Problem(title: "Image source unreachable", detail: e.Message, statusCode: 502);
    }
});

app.MapPost("/api/trend", async (AnalyzeRequest req, HttpClient http, CancellationToken ct) =>
{
    if (FieldFrom(req, out var field) is { } bad) return bad;
    if (CropFrom(req, out var crop) is { } badCrop) return badCrop;
    string source = req.Source == "demo" ? "demo" : defaultSource;
    var analyzer = FarmSatServices.CreateAnalyzer(source, http);
    var options = new TrendOptions
    {
        Days = Math.Clamp(req.Days ?? 180, 30, 400),
        MaxFieldCloud = Math.Clamp(req.MaxCloud ?? 0.3, 0, 1),
    };
    try
    {
        var t = await analyzer.TrendAsync(field, options, ct);
        return Results.Ok(new { trend = ReportWriter.ToJsonModel(t, crop) });
    }
    catch (NoImageFoundException e)
    {
        return Results.NotFound(new { error = "no-image", message = e.Message });
    }
    catch (HttpRequestException e)
    {
        return Results.Problem(title: "Image source unreachable", detail: e.Message, statusCode: 502);
    }
});

// The crops FarmSat knows, for the crop picker: names, whether a planting date is needed, and where the numbers come from.
app.MapGet("/api/crops", () => Results.Ok(new
{
    crops = CropCatalog.All.Select(c => new { c.Key, c.NameAr, c.NameEn, c.Perennial, seasonDays = c.Perennial ? (int?)null : c.SeasonDays, c.Source }),
    note = new { ar = CropAssessor.NoteAr, en = CropAssessor.NoteEn },
}));

// Find a town or village by name, to move the map there before drawing the field.
app.MapGet("/api/places", async (string? q, string? lang, HttpClient http, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(q) || q.Length > 100) return Results.BadRequest(new { error = "bad-query", message = "Type a place name (2 to 100 letters)." });
    string source = defaultSource == "demo" ? "demo" : "open-meteo";
    try
    {
        var places = await FarmSatServices.CreatePlaceSearch(source, http).SearchAsync(q, lang ?? "en", ct);
        return Results.Ok(new { places, attribution = FarmSat.Core.Places.OpenMeteoPlaceSearch.Attribution });
    }
    catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
    {
        return Results.Problem(title: "Place search unreachable", detail: e.Message, statusCode: 502);
    }
});

// Weather at the field from Open-Meteo (free, no key): rain, heat, cold and wind for the week, and the water the weather draws.
app.MapPost("/api/weather", async (AnalyzeRequest req, HttpClient http, CancellationToken ct) =>
{
    if (FieldFrom(req, out var field) is { } bad) return bad;
    if (CropFrom(req, out var crop) is { } badCrop) return badCrop;
    string source = req.Source == "demo" || defaultSource == "demo" ? "demo" : "open-meteo";
    try
    {
        var w = await FarmSatServices.CreateWeather(source, http).GetAsync(field.Center.Lat, field.Center.Lon, DateOnly.FromDateTime(DateTime.UtcNow), ct, crop);
        return Results.Ok(w);
    }
    catch (Exception e) when (e is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or KeyNotFoundException)
    {
        return Results.Problem(title: "Weather source unreachable", detail: e.Message, statusCode: 502);
    }
});

// Experimental: Sentinel-1 radar for cloudy weeks, from Microsoft Planetary Computer (no account, no key).
app.MapPost("/api/radar", async (AnalyzeRequest req, HttpClient http, CancellationToken ct) =>
{
    if (FieldFrom(req, out var field) is { } bad) return bad;
    string source = req.Source == "demo" || defaultSource == "demo" ? "demo" : "planetary";
    try
    {
        var t = await FarmSatServices.CreateRadarAnalyzer(source, http).TrendAsync(field, new FarmSat.Core.Radar.RadarOptions
        {
            Days = Math.Clamp(req.Days ?? 90, 30, 180),
        }, ct);
        return Results.Ok(new
        {
            radar = ReportWriter.ToJsonModel(t),
            image = t.LatestVhPng is null ? null : "data:image/png;base64," + Convert.ToBase64String(t.LatestVhPng),
        });
    }
    catch (NoImageFoundException e)
    {
        return Results.NotFound(new { error = "no-image", message = e.Message });
    }
    catch (HttpRequestException e)
    {
        return Results.Problem(title: "Radar source unreachable", detail: e.Message, statusCode: 502);
    }
});

// Two dates side by side: the clearest image near each date, and where NDVI rose or fell between them.
app.MapPost("/api/compare", async (AnalyzeRequest req, HttpClient http, CancellationToken ct) =>
{
    if (FieldFrom(req, out var field) is { } bad) return bad;
    if (!DateOnly.TryParseExact(req.Before, "yyyy-MM-dd", out var before) || !DateOnly.TryParseExact(req.After, "yyyy-MM-dd", out var after))
        return Results.BadRequest(new { error = "dates", message = "Give before and after as yyyy-mm-dd." });
    if (before == after) return Results.BadRequest(new { error = "dates", message = "Pick two different dates." });
    string source = req.Source == "demo" ? "demo" : defaultSource;
    var analyzer = FarmSatServices.CreateAnalyzer(source, http);
    try
    {
        var c = await Compare.RunAsync(analyzer, field, before, after, new AnalysisOptions
        {
            MaxFieldCloud = Math.Clamp(req.MaxCloud ?? 0.2, 0, 1),
            WindowDays = Math.Clamp(req.Days ?? 10, 3, 30),
        }, ct: ct);
        return Results.Ok(new
        {
            field = field.ToGeoJsonGeometry(),
            before = Side(c.Before),
            after = Side(c.After),
            change = c.Change,
            headlineAr = c.HeadlineAr,
            headlineEn = c.HeadlineEn,
            changeImage = "data:image/png;base64," + Convert.ToBase64String(c.ChangePng),
            changeLegend = Compare.ChangeRamp.LegendStops.Select(s => new { value = s.Value, color = s.Hex }),
            warnings = c.Warnings,
            disclaimer = ReportWriter.Disclaimer,
        });
    }
    catch (NoImageFoundException e)
    {
        return Results.NotFound(new { error = "no-image", message = e.Message });
    }
    catch (HttpRequestException e)
    {
        return Results.Problem(title: "Image source unreachable", detail: e.Message, statusCode: 502);
    }

    static object Side(AnalysisResult r) => new
    {
        report = ReportWriter.ToJsonModel(r),
        images = new
        {
            trueColor = r.TrueColorPng.Length == 0 ? null : "data:image/png;base64," + Convert.ToBase64String(r.TrueColorPng),
            ndvi = "data:image/png;base64," + Convert.ToBase64String(r.NdviPng),
        },
    };
});

// Several fields at once from one GeoJSON FeatureCollection (or KML text), ranked so the one that needs a look comes first.
app.MapPost("/api/fields", async (FieldsRequest req, HttpClient http, CancellationToken ct) =>
{
    if (FieldsFrom(req, out var fields) is { } bad) return bad;
    try
    {
        var m = await RunFields(req, fields, http, ct);
        return Results.Ok(new
        {
            headlineAr = m.HeadlineAr,
            headlineEn = m.HeadlineEn,
            totalAreaHectares = m.TotalAreaHectares,
            needAttention = m.NeedAttention,
            fields = m.Fields.Select(f => new
            {
                rank = f.Rank,
                name = f.Field.Name,
                areaHectares = Math.Round(f.Field.AreaHectares(), 2),
                field = f.Field.ToGeoJsonGeometry(),
                error = f.Error,
                report = f.Result is { } r ? ReportWriter.ToJsonModel(r) : null,
                images = f.Result is { } r2 ? new { ndvi = "data:image/png;base64," + Convert.ToBase64String(r2.NdviPng) } : null,
            }),
            disclaimer = ReportWriter.Disclaimer,
        });
    }
    catch (ArgumentException e)
    {
        return Results.BadRequest(new { error = "fields", message = e.Message });
    }
});

app.MapPost("/api/fields/report", async (FieldsRequest req, HttpClient http, CancellationToken ct) =>
{
    if (FieldsFrom(req, out var fields) is { } bad) return bad;
    try
    {
        var m = await RunFields(req, fields, http, ct);
        if (m.Fields.All(f => f.Result is null)) return Results.NotFound(new { error = "no-image", message = m.HeadlineEn });
        string lang = req.Lang == "en" ? "en" : "ar";
        return Results.File(PdfReport.RenderMany(m, lang), "application/pdf", $"farmsat-fields-{lang}.pdf");
    }
    catch (ArgumentException e)
    {
        return Results.BadRequest(new { error = "fields", message = e.Message });
    }
});

// A printable report: the latest image, and the trend unless trendDays is 0. Arabic by default, lang=en for English.
app.MapPost("/api/report", async (AnalyzeRequest req, HttpClient http, CancellationToken ct) =>
{
    if (FieldFrom(req, out var field) is { } bad) return bad;
    if (CropFrom(req, out var crop) is { } badCrop) return badCrop;
    string source = req.Source == "demo" ? "demo" : defaultSource;
    var analyzer = FarmSatServices.CreateAnalyzer(source, http);
    try
    {
        var r = await analyzer.AnalyzeAsync(field, new AnalysisOptions
        {
            Days = Math.Clamp(req.Days ?? 45, 5, 365),
            MaxFieldCloud = Math.Clamp(req.MaxCloud ?? 0.2, 0, 1),
        }, ct);
        int trendDays = Math.Clamp(req.TrendDays ?? 180, 0, 400);
        TrendResult? trend = trendDays >= 30 ? await analyzer.TrendAsync(field, new TrendOptions { Days = trendDays }, ct) : null;
        string lang = req.Lang == "en" ? "en" : "ar";
        return Results.File(PdfReport.Render(r, trend, lang, crop), "application/pdf", $"farmsat-report-{lang}.pdf");
    }
    catch (NoImageFoundException e)
    {
        return Results.NotFound(new { error = "no-image", message = e.Message });
    }
    catch (HttpRequestException e)
    {
        return Results.Problem(title: "Image source unreachable", detail: e.Message, statusCode: 502);
    }
});

// Every file of one analysis in a zip: GeoTIFFs for QGIS and variable-rate tools, pictures, the report and a CSV.
app.MapPost("/api/export", async (AnalyzeRequest req, HttpClient http, CancellationToken ct) =>
{
    if (FieldFrom(req, out var field) is { } bad) return bad;
    if (CropFrom(req, out var crop) is { } badCrop) return badCrop;
    string source = req.Source == "demo" ? "demo" : defaultSource;
    try
    {
        var r = await FarmSatServices.CreateAnalyzer(source, http).AnalyzeAsync(field, new AnalysisOptions
        {
            Days = Math.Clamp(req.Days ?? 45, 5, 365),
            MaxFieldCloud = Math.Clamp(req.MaxCloud ?? 0.2, 0, 1),
        }, ct);
        return Results.File(ReportWriter.ExportZip(r, field, crop), "application/zip", $"farmsat-{r.Scene.Datetime:yyyy-MM-dd}.zip");
    }
    catch (NoImageFoundException e)
    {
        return Results.NotFound(new { error = "no-image", message = e.Message });
    }
    catch (HttpRequestException e)
    {
        return Results.Problem(title: "Image source unreachable", detail: e.Message, statusCode: 502);
    }
});

app.MapFallbackToFile("index.html");
app.Run();

Task<MultiFieldResult> RunFields(FieldsRequest req, IReadOnlyList<Field> fields, HttpClient http, CancellationToken ct)
{
    string source = req.Source == "demo" ? "demo" : defaultSource;
    return MultiField.RunAsync(FarmSatServices.CreateAnalyzer(source, http), fields, new AnalysisOptions
    {
        Days = Math.Clamp(req.Days ?? 45, 5, 365),
        MaxFieldCloud = Math.Clamp(req.MaxCloud ?? 0.2, 0, 1),
        MaxImageSide = 800, // one picture per field, so keep each one small
    }, parallelism: 4, ct);
}

static IResult? FieldsFrom(FieldsRequest req, out IReadOnlyList<Field> fields)
{
    try
    {
        fields = req.GeoJson is { ValueKind: JsonValueKind.Object } g ? FieldParser.ManyFromGeoJson(g, "field")
            : !string.IsNullOrWhiteSpace(req.Kml) ? FieldParser.ManyFromKml(req.Kml, "field")
            : throw new FormatException("Send geoJson (a FeatureCollection of polygons) or kml.");
    }
    catch (Exception e) when (e is FormatException or ArgumentException or JsonException or KeyNotFoundException or InvalidOperationException or IndexOutOfRangeException)
    {
        fields = [];
        return Results.BadRequest(new { error = "fields", message = e.Message });
    }
    if (fields.Count > MultiField.MaxFields)
        return Results.BadRequest(new { error = "fields", message = $"{fields.Count} fields; the limit is {MultiField.MaxFields} at a time." });
    if (fields.FirstOrDefault(f => f.AreaHectares() > 10_000) is { } big)
        return Results.BadRequest(new { error = "fields", message = $"'{big.Name}' is {big.AreaHectares():0} ha. The limit is 10,000 ha per field." });
    return null;
}

static IResult? CropFrom(AnalyzeRequest req, out CropPlan? crop)
{
    try { crop = CropCatalog.Plan(req.Crop, req.Planted, DateOnly.FromDateTime(DateTime.UtcNow)); }
    catch (ArgumentException e)
    {
        crop = null;
        return Results.BadRequest(new { error = "crop", message = e.Message });
    }
    return null;
}

static IResult? FieldFrom(AnalyzeRequest req, out Field field)
{
    try { field = req.ToField(); }
    catch (Exception e) when (e is FormatException or ArgumentException or JsonException or KeyNotFoundException or InvalidOperationException)
    {
        field = null!;
        return Results.BadRequest(new { error = "field", message = e.Message });
    }
    double area = field.AreaHectares();
    return area > 10_000 ? Results.BadRequest(new { error = "field", message = $"The field is {area:0} ha. The limit is 10,000 ha." }) : null;
}

public sealed record FieldsRequest(JsonElement? GeoJson, string? Kml, int? Days, double? MaxCloud, string? Source, string? Lang = null);

public sealed record AnalyzeRequest(JsonElement? Geometry, double? Lat, double? Lon, double? RadiusMeters, int? Days, double? MaxCloud, string? Source, string? Name,
    string? Lang = null, int? TrendDays = null, string? Before = null, string? After = null, string? Crop = null, string? Planted = null)
{
    public Field ToField()
    {
        string name = string.IsNullOrWhiteSpace(Name) ? "field" : Name!.Trim();
        if (Geometry is { ValueKind: JsonValueKind.Object } g) return FieldParser.FromGeoJson(g, name);
        if (Lat is { } lat && Lon is { } lon) return Field.Circle(new GeoPoint(lon, lat), RadiusMeters ?? 300, name);
        throw new ArgumentException("Send a GeoJSON polygon in 'geometry', or 'lat' and 'lon' (and 'radiusMeters').");
    }
}

public partial class Program;
