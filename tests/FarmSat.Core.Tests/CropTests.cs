using FarmSat.Core.Analysis;
using FarmSat.Core.Crops;
using FarmSat.Core.Geo;
using FarmSat.Core.Raster;
using FarmSat.Core.Sources;
using FarmSat.Core.Weather;

namespace FarmSat.Core.Tests;

public class CropTests
{
    private static readonly DateOnly Today = new(2026, 12, 25);
    private static readonly FarmSat.Core.Geo.Field Pivot = FarmSat.Core.Geo.Field.Circle(Samples.PivotCenter, Samples.PivotRadius, "sample pivot");

    private static CropPlan Wheat(int ageOnToday) => CropCatalog.Plan("wheat", Today.AddDays(-ageOnToday).ToString("yyyy-MM-dd"), Today)!;

    /// <summary>The demo field, with its image dated today, its median NDVI set and its health status as given.</summary>
    private static async Task<AnalysisResult> Sample(double ndviMedian, string status = "moderate")
    {
        var readers = new RangeReaderFactory(new HttpClient());
        var r = await new FieldAnalyzer(new DemoImageSource(readers, Today), readers).AnalyzeAsync(Pivot, new AnalysisOptions { To = Today });
        return r with
        {
            Scene = r.Scene with { Datetime = new DateTimeOffset(Today.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero) },
            Ndvi = r.Ndvi with { Median = ndviMedian },
            Ndmi = new IndexStats(0.2, 0.2, 0, 0.4, 0.1, 0.3),
            Summary = r.Summary with { Status = status },
        };
    }

    [Fact]
    public void Eight_crops_each_cite_fao_56_and_have_phases()
    {
        Assert.Equal(["wheat", "maize", "berseem", "potato", "tomato", "citrus", "olive", "date-palm"], CropCatalog.All.Select(c => c.Key));
        foreach (var c in CropCatalog.All)
        {
            Assert.Contains("FAO-56", c.Source);
            Assert.NotEmpty(c.Phases);
            Assert.Equal(c.Perennial ? 12 : 4, c.Ndvi.Length);
            if (!c.Perennial) Assert.Equal(4, c.Lengths.Length);
            Assert.All(c.Ndvi, n => Assert.True(n.Low < n.High && n.Low >= 0 && n.High <= 1));
        }
    }

    [Fact]
    public void Wheat_kc_follows_the_fao_56_stages()
    {
        // FAO-56: Kc ini 0.3 for the initial stage, a straight line up through development, Kc mid 1.15 at mid-season.
        Assert.Equal(0.3, CropCatalog.On(Wheat(10), Today).Kc);
        Assert.Equal("initial", CropCatalog.On(Wheat(10), Today).Stage);
        Assert.Equal(0.725, CropCatalog.On(Wheat(45), Today).Kc); // 25 of the 50 development days
        Assert.Equal(1.15, CropCatalog.On(Wheat(100), Today).Kc);
        Assert.Equal("mid", CropCatalog.On(Wheat(100), Today).Stage);
        Assert.Equal("heading", CropCatalog.On(Wheat(100), Today).Phase!.Key);
        Assert.Equal("over", CropCatalog.On(Wheat(250), Today).Stage);
    }

    [Fact]
    public void The_normal_green_rises_from_bare_soil_to_a_full_crop()
    {
        var young = CropCatalog.On(Wheat(5), Today);
        var full = CropCatalog.On(Wheat(100), Today);
        Assert.True(young.NdviHigh < 0.35, $"young wheat up to {young.NdviHigh}");
        Assert.True(full.NdviLow > 0.5, $"full wheat from {full.NdviLow}");
        var curve = CropCatalog.Curve(Wheat(100), Today.AddDays(-100), Today);
        Assert.Equal(Today, curve[^1].Date);
        Assert.True(curve.Zip(curve.Skip(1)).All(p => p.Second.NdviMid >= p.First.NdviMid - 1e-9), "rises until mid-season");
    }

    [Fact]
    public void Tree_crops_go_by_the_month_and_need_no_planting_date()
    {
        var citrus = CropCatalog.Plan("citrus", null, Today)!;
        Assert.Null(citrus.Planted);
        Assert.Equal("fruit-growth", CropCatalog.On(citrus, new DateOnly(2026, 7, 15)).Phase!.Key);
        Assert.Equal(0.65, CropCatalog.On(citrus, new DateOnly(2026, 7, 15)).Kc); // FAO-56 citrus, 70% canopy: Kc mid 0.65
        Assert.Equal(0.70, CropCatalog.On(citrus, new DateOnly(2026, 1, 15)).Kc);
        var olive = CropCatalog.Plan("olive", null, Today)!;
        Assert.Equal("rest", CropCatalog.On(olive, new DateOnly(2026, 12, 20)).Phase!.Key); // a phase that wraps past December
        Assert.Equal("rest", CropCatalog.On(olive, new DateOnly(2027, 2, 1)).Phase!.Key);
    }

    [Theory]
    [InlineData("rice", "2026-11-01", "Unknown crop")]
    [InlineData("wheat", null, "planting date")]
    [InlineData("wheat", "1/11/2026", "2026-11-15")]
    [InlineData("wheat", "2027-03-01", "future")]
    [InlineData("wheat", "2025-01-01", "400 days")]
    public void Wrong_crop_input_is_explained(string crop, string? planted, string message)
    {
        var e = Assert.Throws<ArgumentException>(() => CropCatalog.Plan(crop, planted, Today));
        Assert.Contains(message, e.Message);
    }

    [Fact]
    public void No_crop_is_no_plan() => Assert.Null(CropCatalog.Plan(" ", "2026-11-01", Today));

    [Fact]
    public async Task Young_wheat_with_little_green_is_normal_not_bare()
    {
        var r = await Sample(0.2, status: "bare");
        var a = CropAssessor.Assess(Wheat(12), r, Today);
        Assert.Equal("normal", a.Status);
        var v = PlainVerdictBuilder.Build(r, Today, a);
        Assert.Equal("green", v.Light);
        Assert.Equal("الزرع لسه صغير، وده طبيعي لعمره", v.TitleAr);
        Assert.Contains(v.DoAr, l => l.Contains("عمر القمح 12 يوم") && l.Contains("الإنبات"));
        Assert.Contains(v.DoAr, l => l.Contains("الخضرة زي الطبيعي للقمح"));
        foreach (var line in v.DoAr.Concat(v.DoEn)) Assert.DoesNotContain("NDVI", line);
    }

    [Fact]
    public async Task The_same_low_green_at_heading_is_far_below_normal_and_red()
    {
        var r = await Sample(0.25);
        var a = CropAssessor.Assess(Wheat(100), r, Today);
        Assert.Equal("far-below", a.Status);
        var v = PlainVerdictBuilder.Build(r, Today, a);
        Assert.Equal("red", v.Light);
        Assert.Contains("أقل كتير من الطبيعي للقمح في عمره", v.TitleAr);
        Assert.Contains(v.DoAr, l => l.Contains("طرد السنابل والتزهير أكتر وقت"));
    }

    [Fact]
    public async Task A_sensitive_phase_just_ahead_gets_a_heads_up()
    {
        var a = CropAssessor.Assess(Wheat(82), await Sample(0.7), Today);
        Assert.Contains(a.LinesAr, l => l.StartsWith("خلال حوالي 8 يوم هتبدأ مرحلة طرد السنابل والتزهير"));
    }

    [Fact]
    public async Task An_image_from_before_planting_cannot_be_compared()
    {
        var r = await Sample(0.6);
        var a = CropAssessor.Assess(CropCatalog.Plan("potato", Today.ToString("yyyy-MM-dd"), Today)! with { Planted = Today.AddDays(1) }, r, Today);
        Assert.Equal("unknown", a.Status);
        // Then the verdict is the usual one, with the crop's line added.
        var v = PlainVerdictBuilder.Build(r, Today, a);
        Assert.Contains(v.DoAr, l => l.Contains("قبل تاريخ الزراعة"));
    }

    [Fact]
    public void Crop_water_is_et0_times_the_crop_coefficient()
    {
        var days = OpenMeteoWeatherSource.Parse(Samples.Fixture("open-meteo.json"), Today);
        var o = WeatherOutlookBuilder.Build(days, Wheat(100), Today);
        Assert.NotNull(o.Crop);
        Assert.Equal(1.15, o.Crop!.Kc);
        Assert.Equal(Math.Round(o.Et0Next7PerDayMm * 1.15, 2), o.Crop.EtcPerDayMm, 2);
        Assert.Equal(Math.Round(o.Et0Next7PerDayMm * 1.15 * 4.2, 1), o.Crop.M3PerFeddanPerDay, 1);
        Assert.Contains(o.LinesAr, l => l.StartsWith("القمح في مرحلة طرد السنابل والتزهير بيشرب حوالي") && l.Contains("للفدان في اليوم"));
        Assert.DoesNotContain(o.LinesAr, l => l.Contains("لزرع مغطي الأرض كلها"));

        var young = WeatherOutlookBuilder.Build(days, Wheat(5), Today);
        Assert.True(young.Crop!.M3PerFeddanPerDay < o.Crop.M3PerFeddanPerDay / 3, "young wheat drinks far less");
    }

    [Fact]
    public async Task The_csv_and_report_carry_the_crop()
    {
        var r = await Sample(0.7);
        var csv = FarmSat.Core.Reports.ReportWriter.SummaryCsv(r, ManagementZones.Build(r), Wheat(100));
        Assert.Contains(",crop,planted,crop_status,", csv);
        Assert.Contains($",wheat,{Today.AddDays(-100):yyyy-MM-dd},normal,", csv);
    }
}
