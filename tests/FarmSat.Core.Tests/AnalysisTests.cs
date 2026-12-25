using FarmSat.Core.Analysis;
using FarmSat.Core.Geo;
using FarmSat.Core.Raster;
using FarmSat.Core.Reports;
using FarmSat.Core.Sources;

namespace FarmSat.Core.Tests;

public class AnalysisTests
{
    private static readonly Field Pivot = Field.Circle(Samples.PivotCenter, Samples.PivotRadius, "sample pivot");

    [Theory]
    [InlineData(0.05, 0.40, 0.778)]
    [InlineData(0.30, 0.35, 0.077)]
    public void Ndvi_matches_formula(double red, double nir, double expected) =>
        Assert.Equal(expected, Indices.Ndvi(red, nir), 3);

    [Fact]
    public void Savi_is_lower_than_ndvi_on_bright_soil()
    {
        Assert.Equal(1.5 * 0.35 / 0.95, Indices.Savi(0.05, 0.40), 6);
        Assert.True(Indices.Savi(0.25, 0.32) < Indices.Ndvi(0.25, 0.32));
    }

    [Fact]
    public void Health_classes_and_colours_cover_the_range()
    {
        Assert.Equal("bare", HealthClasses.For(0.05).Key);
        Assert.Equal("weak", HealthClasses.For(0.2).Key);
        Assert.Equal("moderate", HealthClasses.For(0.4).Key);
        Assert.Equal("healthy", HealthClasses.For(0.7).Key);
        Assert.Equal((165, 0, 38), ((int)ColorRamp.For(-0.2).R, (int)ColorRamp.For(-0.2).G, (int)ColorRamp.For(-0.2).B));
        Assert.True(ColorRamp.For(0.8).G > ColorRamp.For(0.8).R);
    }

    [Fact]
    public async Task Demo_scene_reports_healthy_crop_with_weak_north_east()
    {
        var readers = new RangeReaderFactory(new HttpClient());
        var analyzer = new FieldAnalyzer(new DemoImageSource(readers, new DateOnly(2026, 12, 24)), readers);
        var r = await analyzer.AnalyzeAsync(Field.Circle(Samples.PivotCenter, 500), new AnalysisOptions { To = new DateOnly(2026, 12, 24) });

        Assert.Equal("good", r.Summary.Status);
        Assert.Contains(r.Summary.DetailsEn, d => d.Contains("north-east"));
        Assert.Equal(1.0, r.Classes.Sum(c => c.Share), 6);
        Assert.Equal(1.0, r.ValidFraction, 6);
        Assert.InRange(r.ImageWidth, 95, 110);
        Assert.True(r.NdviPng.Length > 100 && r.TrueColorPng.Length > 100);
        Assert.Equal("demo", r.Scene.Source);
        Assert.Contains("Demo data", ReportWriter.AttributionFor(r));
    }

    [Fact]
    public async Task Skips_a_cloudy_newer_image_and_uses_the_clear_older_one()
    {
        var readers = new RangeReaderFactory(new HttpClient());
        var cloudy = SceneBuilder.Build(readers, Pivot, "CLOUDY", new DateTimeOffset(2026, 12, 21, 9, 0, 0, TimeSpan.Zero),
            (_, _) => (0.05, 0.40), scl: (_, _) => 9);
        var clear = SceneBuilder.Build(readers, Pivot, "CLEAR", new DateTimeOffset(2026, 12, 16, 9, 0, 0, TimeSpan.Zero),
            (_, _) => (0.05, 0.40));
        var analyzer = new FieldAnalyzer(new FixedSource(cloudy, clear), readers);

        var r = await analyzer.AnalyzeAsync(Pivot, new AnalysisOptions { To = new DateOnly(2026, 12, 24) });
        Assert.Equal("CLEAR", r.Scene.Id);
        Assert.Equal(0.778, r.Ndvi.Mean, 2);
        Assert.Empty(r.Warnings);
    }

    [Fact]
    public async Task Applies_the_metadata_offset_when_the_data_has_it()
    {
        var readers = new RangeReaderFactory(new HttpClient());
        var item = SceneBuilder.Build(readers, Pivot, "WITH_OFFSET", DateTimeOffset.UtcNow, (_, _) => (0.05, 0.40));
        var r = await new FieldAnalyzer(new FixedSource(item), readers).AnalyzeAsync(Pivot);
        Assert.Equal(0.778, r.Ndvi.Median, 2);
        Assert.DoesNotContain(r.Warnings, w => w.Contains("offset"));
    }

    [Fact]
    public async Task Does_not_apply_the_offset_twice_when_the_data_is_already_harmonized()
    {
        // Real Earth Search files can say "offset -0.1" while the pixels already have it removed.
        var readers = new RangeReaderFactory(new HttpClient());
        var item = SceneBuilder.Build(readers, Pivot, "HARMONIZED", DateTimeOffset.UtcNow, (_, _) => (0.05, 0.40), dataOffset: 0);
        var r = await new FieldAnalyzer(new FixedSource(item), readers).AnalyzeAsync(Pivot);
        Assert.Equal(0.778, r.Ndvi.Median, 2);
        Assert.Contains(r.Notes!, n => n.Contains("offset")); // a developer note, not a user warning
    }

    [Fact]
    public async Task Bare_sand_is_reported_as_bare()
    {
        var readers = new RangeReaderFactory(new HttpClient());
        var item = SceneBuilder.Build(readers, Pivot, "SAND", DateTimeOffset.UtcNow, (_, _) => (0.30, 0.35));
        var r = await new FieldAnalyzer(new FixedSource(item), readers).AnalyzeAsync(Pivot);
        Assert.Equal("bare", r.Summary.Status);
        Assert.Contains("رمل", r.Summary.HeadlineAr);
    }

    [Fact]
    public async Task No_scene_gives_a_clear_error()
    {
        var readers = new RangeReaderFactory(new HttpClient());
        var analyzer = new FieldAnalyzer(new FixedSource(), readers);
        await Assert.ThrowsAsync<NoImageFoundException>(() => analyzer.AnalyzeAsync(Pivot));
    }

    [Fact]
    public async Task Report_folder_has_all_files_and_the_wip_notice()
    {
        var readers = new RangeReaderFactory(new HttpClient());
        var r = await new FieldAnalyzer(new DemoImageSource(readers), readers).AnalyzeAsync(Pivot);
        string dir = Path.Combine(Path.GetTempPath(), "farmsat-test-" + Guid.NewGuid().ToString("N"));
        ReportWriter.WriteFolder(r, dir);
        foreach (var f in new[] { "truecolor.png", "ndvi.png", "savi.png", "ndvi.tif", "report.json", "report.md", "report.html" })
            Assert.True(File.Exists(Path.Combine(dir, f)), f);
        Assert.Contains("Work in progress", File.ReadAllText(Path.Combine(dir, "report.md")));
        var html = File.ReadAllText(Path.Combine(dir, "report.html"));
        Assert.Contains("Work in progress", html);
        Assert.DoesNotContain("مش نهائي", html); // the notice is English only

        var tif = await CogReader.OpenAsync(new FileRangeReader(Path.Combine(dir, "ndvi.tif")));
        Assert.Equal(3857, tif.Epsg);
        Assert.Equal(r.ImageWidth, tif.Width);
        Directory.Delete(dir, recursive: true);
    }
}
