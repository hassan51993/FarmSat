using FarmSat.Core.Analysis;
using FarmSat.Core.Geo;
using FarmSat.Core.Raster;
using FarmSat.Core.Sources;

namespace FarmSat.Core.Tests;

public class TrendTests
{
    private static readonly Field Pivot = Field.Circle(Samples.PivotCenter, Samples.PivotRadius, "sample pivot");
    private static readonly DateOnly To = new(2026, 12, 24);

    private static FieldAnalyzer DemoAnalyzer()
    {
        var readers = new RangeReaderFactory(new HttpClient());
        return new FieldAnalyzer(new DemoImageSource(readers, To), readers);
    }

    [Fact]
    public async Task Demo_trend_shows_growth_skips_the_cloudy_image_and_flags_the_weak_patch()
    {
        var t = await DemoAnalyzer().TrendAsync(Pivot, new TrendOptions { Days = 180, To = To });

        Assert.Equal(18, t.ScenesFound);
        Assert.Equal(1, t.ScenesSkippedForCloud);
        Assert.Equal(17, t.Points.Count);
        Assert.Equal(To, t.Points[^1].Date);
        Assert.True(t.Points.Zip(t.Points.Skip(1)).All(p => p.First.Date < p.Second.Date), "oldest first");

        // The crop grows: early images are far below the later ones.
        Assert.True(t.Points[0].NdviMedian < 0.45, $"first {t.Points[0].NdviMedian}");
        Assert.True(t.Points[^2].NdviMedian > 0.65, $"second newest {t.Points[^2].NdviMedian}");

        // In the newest image a patch turns weak: the low share jumps, the median barely moves.
        var alert = Assert.Single(t.Alerts);
        Assert.Equal("low-area-up", alert.Kind);
        Assert.Contains("الجزء الضعيف", alert.MessageAr);
        Assert.True(t.Points[^1].LowShare - t.Points[^2].LowShare >= 0.10);

        // Moisture comes along: dry at the start, wet once the crop is up.
        Assert.All(t.Points, p => Assert.NotNull(p.NdmiMedian));
        Assert.True(t.Points[0].NdmiMedian < 0, $"first NDMI {t.Points[0].NdmiMedian}");
        Assert.True(t.Points[^2].NdmiMedian > 0.3, $"second newest NDMI {t.Points[^2].NdmiMedian}");
    }

    [Fact]
    public async Task Moisture_can_be_left_out_to_save_downloads()
    {
        var t = await DemoAnalyzer().TrendAsync(Pivot, new TrendOptions { Days = 60, To = To, IncludeMoisture = false });
        Assert.All(t.Points, p => Assert.Null(p.NdmiMedian));
    }

    private static TrendPoint W(int day, double ndvi, double ndmi) =>
        new(To.AddDays(day), $"S{day}", ndvi, ndvi, ndvi - 0.1, ndvi + 0.1, ndvi, 0.05, 1, 0, ndmi, ndmi - 0.1, ndmi + 0.1);

    [Fact]
    public void A_moisture_drop_is_flagged_even_when_ndvi_holds()
    {
        var a = Assert.Single(TrendAlerts.Detect([W(-20, 0.7, 0.40), W(-10, 0.71, 0.38), W(0, 0.7, 0.22)], To));
        Assert.Equal(("ndmi-drop", "warning"), (a.Kind, a.Severity));
        Assert.Contains("ري", a.MessageAr);
        Assert.Equal(0.16, a.Value!.Value, 3);
    }

    private static TrendPoint Wet(int day, double water) =>
        new(To.AddDays(day), $"S{day}", 0.7, 0.7, 0.6, 0.8, 0.5, 0.05, 1, 0, WaterShare: water);

    [Theory]
    [InlineData(0.01, 0.09, "water-up", "warning")]
    [InlineData(0.20, 0.08, "water-down", "info")]
    public void A_change_in_open_water_is_flagged(double before, double now, string kind, string severity)
    {
        var a = Assert.Single(TrendAlerts.Detect([Wet(-20, before), Wet(-10, before), Wet(0, now)], To));
        Assert.Equal((kind, severity), (a.Kind, a.Severity));
        Assert.Contains("الميه المكشوفة", a.MessageAr);
        Assert.Empty(TrendAlerts.Detect([Wet(-10, 0.02), Wet(0, 0.04)], To));
    }

    [Fact]
    public async Task Open_water_comes_along_in_the_trend()
    {
        var readers = new RangeReaderFactory(new HttpClient());
        var pond = new FieldAnalyzer(new DemoImageSource(readers, To, pond: true), readers);
        var t = await pond.TrendAsync(Pivot, new TrendOptions { Days = 60, To = To });
        Assert.All(t.Points, p => Assert.InRange(p.WaterShare!.Value, 0.02, 0.10));
        Assert.DoesNotContain(t.Alerts, a => a.Kind.StartsWith("water"));

        var dry = await DemoAnalyzer().TrendAsync(Pivot, new TrendOptions { Days = 60, To = To, IncludeWater = false });
        Assert.All(dry.Points, p => Assert.Null(p.WaterShare));
    }

    [Fact]
    public async Task Reads_at_most_the_requested_dates_and_keeps_the_newest()
    {
        var t = await DemoAnalyzer().TrendAsync(Pivot, new TrendOptions { Days = 180, To = To, MaxScenesToRead = 5 });
        Assert.True(t.Points.Count <= 5);
        Assert.Equal(To, t.Points[^1].Date);
        Assert.Contains(t.Warnings, w => w.Contains("spread over the window"));
    }

    private static TrendPoint P(int day, double median, double low = 0.05) =>
        new(To.AddDays(day), $"S{day}", median, median, median - 0.1, median + 0.1, median, low, 1, 0);

    [Fact]
    public void Growth_raises_no_alert()
    {
        Assert.Empty(TrendAlerts.Detect([P(-30, 0.4), P(-20, 0.5), P(-10, 0.6), P(0, 0.65)], To));
    }

    [Fact]
    public void A_big_drop_is_a_high_alert()
    {
        var a = Assert.Single(TrendAlerts.Detect([P(-20, 0.7), P(-10, 0.72), P(0, 0.45)], To));
        Assert.Equal(("ndvi-drop", "high"), (a.Kind, a.Severity));
        Assert.Equal(0.27, a.Value!.Value, 3);
        Assert.Contains("حصاد", a.MessageAr); // says a drop is not always a problem
    }

    [Fact]
    public void A_slow_slide_below_the_recent_peak_is_flagged()
    {
        var alerts = TrendAlerts.Detect([P(-40, 0.75), P(-30, 0.7), P(-20, 0.65), P(-10, 0.61), P(0, 0.56)], To);
        Assert.Equal("below-peak", Assert.Single(alerts).Kind);
    }

    [Fact]
    public void An_old_last_image_is_an_info_note()
    {
        var a = Assert.Single(TrendAlerts.Detect([P(-40, 0.6), P(-30, 0.62)], To));
        Assert.Equal(("stale", "info"), (a.Kind, a.Severity));
        Assert.Equal(30, a.Value);
    }

    [Fact]
    public void Thresholds_can_be_tuned()
    {
        var points = new[] { P(-10, 0.7), P(0, 0.64) };
        Assert.Empty(TrendAlerts.Detect(points, To));
        Assert.Equal("ndvi-drop", Assert.Single(TrendAlerts.Detect(points, To, new AlertThresholds { NdviDrop = 0.05 })).Kind);
    }
}
