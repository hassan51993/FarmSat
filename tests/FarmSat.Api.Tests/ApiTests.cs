using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace FarmSat.Api.Tests;

public class ApiTests : IClassFixture<ApiTests.DemoApi>
{
    public sealed class DemoApi : WebApplicationFactory<Program>
    {
        public DemoApi() => Environment.SetEnvironmentVariable("FARMSAT_SOURCE", "demo");
    }

    private readonly HttpClient _client;

    public ApiTests(DemoApi api) => _client = api.CreateClient();

    [Fact]
    public async Task Health_reports_the_wip_disclaimer()
    {
        var json = await _client.GetFromJsonAsync<JsonElement>("/api/health");
        Assert.Equal("ok", json.GetProperty("status").GetString());
        Assert.Contains("not for production", json.GetProperty("disclaimer").GetString());
    }

    [Fact]
    public async Task Analyze_point_returns_report_bounds_and_png_overlays()
    {
        var resp = await _client.PostAsJsonAsync("/api/analyze", new { lat = 30.4071, lon = 30.3908, radiusMeters = 280 });
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var json = await resp.Content.ReadFromJsonAsync<JsonElement>();

        var report = json.GetProperty("report");
        Assert.Equal("good", report.GetProperty("summary").GetProperty("status").GetString());
        var b = report.GetProperty("imageBounds");
        Assert.True(b.GetProperty("west").GetDouble() < 30.3908 && b.GetProperty("east").GetDouble() > 30.3908);
        Assert.True(b.GetProperty("south").GetDouble() < 30.4071 && b.GetProperty("north").GetDouble() > 30.4071);
        foreach (var key in new[] { "trueColor", "ndvi", "savi" })
            Assert.StartsWith("data:image/png;base64,", json.GetProperty("images").GetProperty(key).GetString());
        Assert.Equal("Polygon", json.GetProperty("field").GetProperty("type").GetString());

        // The plain verdict for land owners, and the coarse letter map for "tap a spot".
        var plain = report.GetProperty("plain");
        Assert.Contains(plain.GetProperty("light").GetString(), new[] { "green", "yellow", "red", "grey" });
        Assert.NotEmpty(plain.GetProperty("doAr").EnumerateArray());
        Assert.Contains("مهندس زراعي", plain.GetProperty("noteAr").GetString());
        Assert.Equal(3, report.GetProperty("zones").GetProperty("zones").GetArrayLength());
        Assert.StartsWith("data:image/png;base64,", json.GetProperty("images").GetProperty("zones").GetString());
        var cells = json.GetProperty("cells");
        Assert.Equal(cells.GetProperty("width").GetInt32() * cells.GetProperty("height").GetInt32(), cells.GetProperty("cells").GetString()!.Length);
    }

    [Fact]
    public async Task Weather_gives_the_week_in_plain_words()
    {
        var resp = await _client.PostAsJsonAsync("/api/weather", new { lat = 30.4071, lon = 30.3908, radiusMeters = 280 });
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var json = await resp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("demo", json.GetProperty("source").GetString());
        Assert.Equal(14, json.GetProperty("days").GetArrayLength());
        var o = json.GetProperty("outlook");
        Assert.NotEmpty(o.GetProperty("linesAr").EnumerateArray());
        Assert.True(o.GetProperty("waterM3PerFeddanPerDay").GetDouble() > 0);
    }

    [Fact]
    public async Task Export_is_a_zip_of_every_file()
    {
        var resp = await _client.PostAsJsonAsync("/api/export", new { lat = 30.4071, lon = 30.3908, radiusMeters = 280 });
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.Equal("application/zip", resp.Content.Headers.ContentType?.MediaType);
        Assert.EndsWith(".zip", resp.Content.Headers.ContentDisposition?.FileName);
        var bytes = await resp.Content.ReadAsByteArrayAsync();
        Assert.Equal((byte)'P', bytes[0]);
        Assert.Equal((byte)'K', bytes[1]);
    }

    [Fact]
    public async Task Places_are_found_by_name()
    {
        var json = await _client.GetFromJsonAsync<JsonElement>("/api/places?q=Sadat&lang=en");
        Assert.Equal("Sadat City", json.GetProperty("places")[0].GetProperty("name").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.GetAsync("/api/places?q=")).StatusCode);
    }

    [Fact]
    public async Task Analyze_drawn_polygon()
    {
        var geometry = new { type = "Polygon", coordinates = new[] { new[] { new[] { 30.387, 30.404 }, new[] { 30.394, 30.404 }, new[] { 30.394, 30.41 }, new[] { 30.387, 30.41 }, new[] { 30.387, 30.404 } } } };
        var resp = await _client.PostAsJsonAsync("/api/analyze", new { geometry, name = "plot" });
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var json = await resp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("plot", json.GetProperty("report").GetProperty("field").GetProperty("name").GetString());
    }

    [Fact]
    public async Task Bad_or_huge_fields_get_400()
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostAsJsonAsync("/api/analyze", new { lat = 30.4 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostAsJsonAsync("/api/analyze", new { lat = 30.4, lon = 30.39, radiusMeters = 19000 })).StatusCode);
    }

    [Theory]
    [InlineData("ar")]
    [InlineData("en")]
    public async Task Report_returns_a_pdf(string lang)
    {
        var resp = await _client.PostAsJsonAsync("/api/report", new { lat = 30.4071, lon = 30.3908, radiusMeters = 280, lang, trendDays = 90 });
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.Equal("application/pdf", resp.Content.Headers.ContentType?.MediaType);
        Assert.Equal($"farmsat-report-{lang}.pdf", resp.Content.Headers.ContentDisposition?.FileName);
        var bytes = await resp.Content.ReadAsByteArrayAsync();
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));
    }

    [Fact]
    public async Task Trend_returns_points_oldest_first_and_alerts()
    {
        var resp = await _client.PostAsJsonAsync("/api/trend", new { lat = 30.4071, lon = 30.3908, radiusMeters = 280, days = 120 });
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var trend = (await resp.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("trend");

        var points = trend.GetProperty("points").EnumerateArray().ToList();
        Assert.True(points.Count >= 10, $"{points.Count} points");
        var dates = points.Select(p => DateOnly.Parse(p.GetProperty("date").GetString()!)).ToList();
        Assert.Equal(dates.Order(), dates);
        Assert.True(points[0].GetProperty("ndviMedian").GetDouble() < points[^2].GetProperty("ndviMedian").GetDouble());
        Assert.Equal("low-area-up", trend.GetProperty("alerts")[0].GetProperty("kind").GetString());
        Assert.StartsWith("Demo data", trend.GetProperty("attribution").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostAsJsonAsync("/api/trend", new { lon = 30.39 })).StatusCode);
    }

    [Fact]
    public async Task Compare_returns_both_dates_and_a_change_map()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var resp = await _client.PostAsJsonAsync("/api/compare", new
        {
            lat = 30.4071, lon = 30.3908, radiusMeters = 280,
            before = today.AddDays(-120).ToString("yyyy-MM-dd"), after = today.ToString("yyyy-MM-dd"),
        });
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var json = await resp.Content.ReadFromJsonAsync<JsonElement>();
        var before = json.GetProperty("before").GetProperty("report");
        var after = json.GetProperty("after").GetProperty("report");
        Assert.True(before.GetProperty("ndvi").GetProperty("mean").GetDouble() < after.GetProperty("ndvi").GetProperty("mean").GetDouble());
        Assert.True(json.GetProperty("change").GetProperty("improvedShare").GetDouble() > 0.5);
        Assert.StartsWith("data:image/png;base64,", json.GetProperty("changeImage").GetString());
        Assert.Equal(6, json.GetProperty("changeLegend").GetArrayLength());

        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostAsJsonAsync("/api/compare", new { lat = 30.4071, lon = 30.3908, before = "yesterday" })).StatusCode);
    }

    private static object Square(double lon, double lat, double d, string name) => new
    {
        type = "Feature",
        properties = new { name },
        geometry = new { type = "Polygon", coordinates = new[] { new[] { new[] { lon, lat }, new[] { lon + d, lat }, new[] { lon + d, lat + d }, new[] { lon, lat + d }, new[] { lon, lat } } } },
    };

    [Fact]
    public async Task Fields_ranks_several_fields_and_reports_the_one_that_failed()
    {
        var geoJson = new
        {
            type = "FeatureCollection",
            features = new[] { Square(30.388, 30.404, 0.004, "A"), Square(30.400, 30.404, 0.004, "B"), Square(30.42, 30.41, 0.00001, "tiny") },
        };
        var resp = await _client.PostAsJsonAsync("/api/fields", new { geoJson });
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var json = await resp.Content.ReadFromJsonAsync<JsonElement>();
        var fields = json.GetProperty("fields").EnumerateArray().ToList();
        Assert.Equal(3, fields.Count);
        Assert.Equal("tiny", fields[2].GetProperty("name").GetString());
        Assert.Contains("too small", fields[2].GetProperty("error").GetString());
        Assert.StartsWith("data:image/png;base64,", fields[0].GetProperty("images").GetProperty("ndvi").GetString());
        Assert.Equal(1, fields[0].GetProperty("rank").GetInt32());

        var pdf = await _client.PostAsJsonAsync("/api/fields/report", new { geoJson, lang = "en" });
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType!.MediaType);
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostAsJsonAsync("/api/fields", new { days = 30 })).StatusCode);
    }

    [Fact]
    public async Task Radar_returns_an_experimental_backscatter_trend()
    {
        var resp = await _client.PostAsJsonAsync("/api/radar", new { lat = 30.4071, lon = 30.3908, radiusMeters = 280, days = 60 });
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var json = await resp.Content.ReadFromJsonAsync<JsonElement>();
        var radar = json.GetProperty("radar");
        Assert.StartsWith("Experimental", radar.GetProperty("experimental").GetString());
        var points = radar.GetProperty("points").EnumerateArray().ToList();
        Assert.True(points.Count >= 8, $"{points.Count} passes");
        Assert.True(points[0].GetProperty("vhDb").GetDouble() < points[^1].GetProperty("vhDb").GetDouble());
        Assert.StartsWith("data:image/png;base64,", json.GetProperty("image").GetString());
    }
}
