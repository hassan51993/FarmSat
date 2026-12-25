using FarmSat.Core.Analysis;
using FarmSat.Core.Geo;
using FarmSat.Core.Raster;
using FarmSat.Core.Sources;

namespace FarmSat.Core.Tests;

public class CompareTests
{
    private static readonly Field Pivot = Field.Circle(Samples.PivotCenter, Samples.PivotRadius, "sample pivot");
    private static readonly DateOnly To = new(2026, 12, 24);

    private static FieldAnalyzer DemoAnalyzer()
    {
        var readers = new RangeReaderFactory(new HttpClient());
        return new FieldAnalyzer(new DemoImageSource(readers, To), readers);
    }

    [Fact]
    public async Task A_target_date_picks_the_closest_clear_image()
    {
        var analyzer = DemoAnalyzer();
        var r = await analyzer.AnalyzeAsync(Pivot, new AnalysisOptions { To = To, Target = To.AddDays(-31) });
        Assert.Equal(To.AddDays(-30), DateOnly.FromDateTime(r.Scene.Datetime.UtcDateTime));

        // The demo image 20 days back is cloudy, so the next closest clear one wins.
        var cloudy = await analyzer.AnalyzeAsync(Pivot, new AnalysisOptions { To = To, Target = To.AddDays(-20) });
        Assert.NotEqual(To.AddDays(-20), DateOnly.FromDateTime(cloudy.Scene.Datetime.UtcDateTime));
    }

    [Fact]
    public async Task Two_dates_show_the_crop_growing_and_the_new_weak_patch()
    {
        // The demo series is built back from the newest date, so ask for it with a 180-day reach.
        var c = await Compare.RunAsync(DemoAnalyzer(), Pivot, To.AddDays(-120), To, new AnalysisOptions { To = To });

        Assert.Equal(To.AddDays(-120), DateOnly.FromDateTime(c.Before.Scene.Datetime.UtcDateTime));
        Assert.Equal(To, DateOnly.FromDateTime(c.After.Scene.Datetime.UtcDateTime));
        Assert.True(c.Change.ImprovedShare > 0.5, $"improved {c.Change.ImprovedShare} declined {c.Change.DeclinedShare} mean {c.Change.MeanChange} a {c.Before.Ndvi.Mean} b {c.After.Ndvi.Mean} {string.Join(";", c.Warnings)}");
        Assert.InRange(c.Change.DeclinedShare, 0.05, 0.3); // the weak patch in the north-east
        Assert.Contains("اتحسن", c.HeadlineAr);
        Assert.Equal(0x89, c.ChangePng[0]);
        Assert.Empty(c.Warnings);
    }

    [Fact]
    public async Task Dates_given_in_either_order_mean_the_same()
    {
        var c = await Compare.RunAsync(DemoAnalyzer(), Pivot, To, To.AddDays(-120), new AnalysisOptions { To = To });
        Assert.True(c.Before.Scene.Datetime < c.After.Scene.Datetime);
    }

    [Fact]
    public void Change_ramp_is_white_around_zero_and_diverges()
    {
        Assert.Equal(((byte)247, (byte)247, (byte)247), Compare.ChangeRamp.For(0));
        var loss = Compare.ChangeRamp.For(-0.3);
        var gain = Compare.ChangeRamp.For(0.3);
        Assert.True(loss.R > loss.B && gain.B > gain.R);
    }
}
