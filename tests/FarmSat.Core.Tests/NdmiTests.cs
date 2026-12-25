using FarmSat.Core.Analysis;
using FarmSat.Core.Geo;
using FarmSat.Core.Raster;
using FarmSat.Core.Sources;

namespace FarmSat.Core.Tests;

public class NdmiTests
{
    private static readonly Field Pivot = Field.Circle(Samples.PivotCenter, Samples.PivotRadius, "sample pivot");

    [Fact]
    public void Formula()
    {
        Assert.Equal(0.5, Indices.Ndmi(0.3, 0.1), 6);
        Assert.True(Indices.Ndmi(0.3, 0.45) < 0);
        Assert.True(double.IsNaN(Indices.Ndmi(0, 0)));
    }

    [Fact]
    public async Task Demo_scene_has_a_moisture_layer_that_is_wet_on_the_crop()
    {
        var readers = new RangeReaderFactory(new HttpClient());
        var r = await new FieldAnalyzer(new DemoImageSource(readers), readers).AnalyzeAsync(Pivot);
        Assert.NotNull(r.Ndmi);
        Assert.InRange(r.Ndmi!.Median, 0.3, 0.6); // most of the field is well-watered crop
        Assert.True(r.Ndmi.P10 < 0, "the weak patch is dry");
        Assert.Equal(0x89, r.NdmiPng![0]); // PNG signature
    }

    [Fact]
    public async Task Scenes_without_swir_leave_moisture_out()
    {
        var readers = new RangeReaderFactory(new HttpClient());
        var scene = SceneBuilder.Build(readers, Pivot, "NOSWIR", new DateTimeOffset(2026, 12, 21, 9, 0, 0, TimeSpan.Zero), (_, _) => (0.05, 0.4));
        var r = await new FieldAnalyzer(new FixedSource(scene), readers).AnalyzeAsync(Pivot, new AnalysisOptions { To = new DateOnly(2026, 12, 24) });
        Assert.Null(r.Ndmi);
        Assert.Null(r.NdmiPng);
    }

    [Fact]
    public void Swir_asset_is_read_from_stac_items_with_the_l2a_scale()
    {
        var json = Samples.Fixture("S2B_36RTU_20261221_0_L2A.json").Replace("\"scl\":", "\"swir16\": {\"href\": \"https://example.invalid/B11.tif\"}, \"scl\":");
        var item = FarmSat.Core.Stac.StacItemParser.Parse(json);
        var swir = item.Asset("swir16");
        Assert.Equal(0.0001, swir.Scale, 8);
    }
}
