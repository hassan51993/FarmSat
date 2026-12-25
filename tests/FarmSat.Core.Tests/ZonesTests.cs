using FarmSat.Core.Analysis;
using FarmSat.Core.Geo;
using FarmSat.Core.Raster;
using FarmSat.Core.Reports;
using FarmSat.Core.Sources;

namespace FarmSat.Core.Tests;

public class ZonesTests
{
    private static readonly Field Pivot = Field.Circle(Samples.PivotCenter, Samples.PivotRadius, "sample pivot");
    private static readonly DateOnly To = new(2026, 12, 24);

    private static async Task<AnalysisResult> Demo()
    {
        var readers = new RangeReaderFactory(new HttpClient());
        return await new FieldAnalyzer(new DemoImageSource(readers, To), readers).AnalyzeAsync(Pivot, new AnalysisOptions { To = To });
    }

    private static AnalysisResult Grid(AnalysisResult r, Func<int, int, float> f) => r with
    {
        ImageWidth = 30, ImageHeight = 30, AreaHectares = 9, ValidFraction = 1,
        NdviGrid = Enumerable.Range(0, 900).Select(i => f(i % 30, i / 30)).ToArray(),
    };

    [Fact]
    public async Task A_field_with_a_weak_west_side_gets_its_weak_zone_there()
    {
        var r = Grid(await Demo(), (x, y) => x < 10 ? 0.2f : x < 20 ? 0.45f : 0.75f);
        var z = ManagementZones.Build(r);
        Assert.False(z.Uniform);
        Assert.Equal(3, z.Zones.Count);
        Assert.All(z.Zones, k => Assert.InRange(k.Share, 0.3, 0.37));
        Assert.Equal(1, z.Ids[15 * 30 + 2]);
        Assert.Equal(3, z.Ids[15 * 30 + 27]);
        Assert.Equal(0.2, z.Zones[0].MeanNdvi!.Value, 2);
        Assert.Equal(3.0, z.Zones[0].AreaHectares, 1);
        Assert.Equal(7.1, z.Zones[0].Feddans);
        Assert.Contains("الناحية الغربية", z.LinesAr[0]);
        Assert.Contains("7.1 فدان", z.LinesAr[0]);
        Assert.Equal(0x89, z.Png[0]);
    }

    [Fact]
    public async Task Speckles_are_smoothed_into_patches()
    {
        // A strong field with single weak pixels scattered on a grid: they are noise, not a zone.
        var r = Grid(await Demo(), (x, y) => x % 5 == 0 && y % 5 == 0 ? 0.2f : x < 15 ? 0.5f : 0.8f);
        var z = ManagementZones.Build(r);
        Assert.True(z.Zones[0].Share < 0.05, $"weak share {z.Zones[0].Share}");
    }

    [Fact]
    public async Task An_even_field_says_so()
    {
        var r = Grid(await Demo(), (x, y) => 0.70f + 0.002f * ((x + y) % 10));
        var z = ManagementZones.Build(r);
        Assert.True(z.Uniform);
        Assert.StartsWith("الأرض متساوية تقريبًا", z.LinesAr[0]);
    }

    [Fact]
    public async Task No_clear_pixel_gives_no_zones()
    {
        var r = Grid(await Demo(), (x, y) => float.NaN);
        var z = ManagementZones.Build(r);
        Assert.Empty(z.Zones);
        Assert.All(z.Ids, b => Assert.Equal(0, b));
    }

    [Fact]
    public async Task The_folder_gets_a_zones_picture_and_geotiff()
    {
        var r = await Demo();
        var dir = Path.Combine(Path.GetTempPath(), "farmsat-zones-" + Guid.NewGuid().ToString("N"));
        ReportWriter.WriteFolder(r, dir);
        var tif = File.ReadAllBytes(Path.Combine(dir, "zones.tif"));
        Assert.True(File.Exists(Path.Combine(dir, "zones.png")));
        Assert.Equal((byte)'I', tif[0]);
        var reader = await CogReader.OpenAsync(new MemoryRangeReader("zones.tif", tif));
        Assert.Equal(r.ImageWidth, reader.Width);
        Directory.Delete(dir, true);
    }
}
