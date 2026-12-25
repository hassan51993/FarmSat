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
        var places = await FarmSatServices.CreatePlaceSearch("open-meteo", http).SearchAsync("وادي النطرون", "ar");
        Assert.Contains(places, p => p.Lat is > 30 and < 31 && p.Lon is > 30 and < 31);
    }

    [Fact]
    [Trait("Category", "Live")]
    public async Task Probe_arabic_spellings()
    {
        if (!Enabled) return;
        using var http = FarmSatServices.CreateHttpClient();
        var lines = new List<string>();
        foreach (var lang in new[] { "ar", "en" })
            foreach (var q in new[] { "وادي النطرون", "وادى النطرون", "وادي نطرون", "النطرون", "نطرون", "Wadi El Natrun", "Wadi an Natrun", "السادات", "مدينة السادات", "الخطاطبة", "طنطا", "بني سويف", "بنى سويف", "المنيا", "كفر الشيخ" })
            {
                var r = await new FarmSat.Core.Places.OpenMeteoPlaceSearch(http).SearchAsync(q, lang);
                lines.Add($"{lang}|{q}|{r.Count}|{string.Join(";", r.Take(3).Select(p => $"{p.Name},{p.Region},{p.Lat},{p.Lon}"))}");
            }
        Assert.Fail("PROBE\n" + string.Join("\n", lines));
    }
}
