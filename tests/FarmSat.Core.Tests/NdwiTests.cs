using FarmSat.Core.Analysis;
using FarmSat.Core.Geo;
using FarmSat.Core.Raster;
using FarmSat.Core.Sources;

namespace FarmSat.Core.Tests;

public class NdwiTests
{
    private static readonly Field Pivot = Field.Circle(Samples.PivotCenter, Samples.PivotRadius, "sample pivot");
    private static readonly DateOnly To = new(2026, 12, 24);

    [Fact]
    public void Water_is_positive_and_crop_and_sand_are_negative()
    {
        Assert.True(Indices.Ndwi(0.06, 0.02) > Indices.WaterThreshold);
        Assert.True(Indices.Ndwi(0.07, 0.36) < 0);
        Assert.True(Indices.Ndwi(0.24, 0.36) < 0);
        Assert.True(double.IsNaN(Indices.Ndwi(0, 0)));
        var land = ColorRamp.Water.For(-0.5);
        var water = ColorRamp.Water.For(0.4);
        Assert.True(water.B > water.R && land.R > land.B);
    }

    [Fact]
    public async Task A_pond_shows_as_open_water_with_a_line_in_the_summary()
    {
        var readers = new RangeReaderFactory(new HttpClient());
        var r = await new FieldAnalyzer(new DemoImageSource(readers, To, pond: true), readers).AnalyzeAsync(Pivot, new AnalysisOptions { To = To });

        Assert.NotNull(r.Ndwi);
        Assert.Equal(0x89, r.NdwiPng![0]);
        Assert.InRange(r.WaterShare!.Value, 0.02, 0.10);
        Assert.Contains(r.Summary.DetailsEn, d => d.StartsWith("Open water covers about"));
        Assert.Contains(r.Summary.DetailsAr, d => d.Contains("ميه مكشوفة"));
    }

    [Fact]
    public async Task A_field_with_no_water_says_nothing_about_water()
    {
        var readers = new RangeReaderFactory(new HttpClient());
        var r = await new FieldAnalyzer(new DemoImageSource(readers, To), readers).AnalyzeAsync(Pivot, new AnalysisOptions { To = To });

        Assert.Equal(0, r.WaterShare);
        Assert.DoesNotContain(r.Summary.DetailsEn, d => d.Contains("water"));
    }
}
