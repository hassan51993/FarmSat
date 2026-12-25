using FarmSat.Core.Analysis;
using FarmSat.Core.Geo;

namespace FarmSat.Core.Tests;

/// <summary>
/// Reads real Sentinel-2 data from the public AWS bucket. Off by default so CI stays fast and offline;
/// run with FARMSAT_LIVE=1 dotnet test --filter Category=Live
/// </summary>
public class LiveTests
{
    private static bool Enabled => Environment.GetEnvironmentVariable("FARMSAT_LIVE") == "1";

    [Fact]
    [Trait("Category", "Live")]
    public async Task Sample_pivot_reads_as_vegetated_from_real_data()
    {
        if (!Enabled) return;
        using var http = FarmSatServices.CreateHttpClient();
        var analyzer = FarmSatServices.CreateAnalyzer("aws-bucket", http);
        var r = await analyzer.AnalyzeAsync(Field.Circle(Samples.PivotCenter, Samples.PivotRadius),
            new AnalysisOptions { To = new DateOnly(2026, 12, 24), Days = 30 });
        Assert.StartsWith("S2", r.Scene.Id);
        Assert.True(r.Ndvi.Median > 0.4, $"NDVI median {r.Ndvi.Median}");
        Assert.True(r.ValidFraction > 0.8);
    }

    [Fact]
    [Trait("Category", "Live")]
    public async Task Open_meteo_answers_with_no_key()
    {
        if (!Enabled) return;
        using var http = FarmSatServices.CreateHttpClient();
        var w = await FarmSatServices.CreateWeather("open-meteo", http).GetAsync(Samples.PivotCenter.Lat, Samples.PivotCenter.Lon, DateOnly.FromDateTime(DateTime.UtcNow));
        Assert.InRange(w.Days.Count, 10, 16);
        Assert.Contains(w.Days, d => d.Forecast);
        Assert.Contains(w.Days, d => d.Et0Mm > 0);
        Assert.NotEmpty(w.Outlook.LinesAr);
    }

    [Fact]
    [Trait("Category", "Live")]
    public async Task Open_meteo_finds_an_egyptian_town_by_its_arabic_name()
    {
        if (!Enabled) return;
        using var http = FarmSatServices.CreateHttpClient();
        var places = await FarmSatServices.CreatePlaceSearch("open-meteo", http).SearchAsync("الخطاطبة", "ar");
        Assert.Contains(places, p => p.Lat is > 30 and < 31 && p.Lon is > 30 and < 31);
        // Typed with ى at the end, as many people write it.
        var beniSuef = await FarmSatServices.CreatePlaceSearch("open-meteo", http).SearchAsync("بنى سويف", "ar");
        Assert.Contains(beniSuef, p => p.Lat is > 28.5 and < 29.5);
    }
}
