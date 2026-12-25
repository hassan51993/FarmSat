using FarmSat.Core.Analysis;
using FarmSat.Core.Geo;
using FarmSat.Core.Raster;
using FarmSat.Core.Sources;

namespace FarmSat.Core.Tests;

public class PlainVerdictTests
{
    private static readonly Field Pivot = Field.Circle(Samples.PivotCenter, Samples.PivotRadius, "sample pivot");
    private static readonly DateOnly To = new(2026, 12, 24);

    private static async Task<AnalysisResult> Demo()
    {
        var readers = new RangeReaderFactory(new HttpClient());
        return await new FieldAnalyzer(new DemoImageSource(readers, To), readers).AnalyzeAsync(Pivot, new AnalysisOptions { To = To });
    }

    private static AnalysisResult Healthy(AnalysisResult r) => r with
    {
        Summary = r.Summary with { Status = "good" },
        Classes =
        [
            new("bare", "", "", 0.02, ""), new("weak", "", "", 0.03, ""),
            new("moderate", "", "", 0.05, ""), new("healthy", "", "", 0.90, ""),
        ],
        Ndmi = new IndexStats(0.3, 0.3, 0.1, 0.5, 0.2, 0.4),
        WaterShare = 0,
        NdviGrid = Enumerable.Repeat(0.7f, 900).ToArray(),
        ImageWidth = 30,
        ImageHeight = 30,
    };

    private static DateOnly Shot(AnalysisResult r) => DateOnly.FromDateTime(r.Scene.Datetime.UtcDateTime);

    [Fact]
    public async Task The_demo_field_gets_a_light_one_thing_to_do_and_the_honest_note()
    {
        var r = await Demo();
        var v = PlainVerdictBuilder.Build(r, Shot(r));
        Assert.Contains(v.Light, new[] { "green", "yellow", "red" });
        Assert.NotEmpty(v.DoAr);
        Assert.Equal(v.DoAr.Count, v.DoEn.Count);
        Assert.Contains("مش رأي مهندس زراعي", v.NoteAr);
        Assert.Equal(0, v.ImageAgeDays);
        foreach (var line in v.DoAr.Append(v.TitleAr))
            Assert.DoesNotContain("NDVI", line);
    }

    [Fact]
    public async Task A_healthy_field_is_green_with_nothing_urgent_and_no_spot()
    {
        var r = Healthy(await Demo());
        var v = PlainVerdictBuilder.Build(r, Shot(r));
        Assert.Equal("green", v.Light);
        Assert.Equal("الأرض كويسة", v.TitleAr);
        Assert.Null(v.SpotAr);
        Assert.Contains(v.DoAr, d => d.StartsWith("مفيش حاجة مستعجلة"));
    }

    [Fact]
    public async Task A_weak_south_part_is_named_the_Egyptian_way()
    {
        var h = Healthy(await Demo());
        var grid = new float[900];
        for (int i = 0; i < 900; i++) grid[i] = i / 30 >= 20 && i % 30 is >= 10 and < 20 ? 0.2f : 0.7f;
        var r = h with
        {
            NdviGrid = grid,
            Classes = [new("bare", "", "", 0.0, ""), new("weak", "", "", 0.11, ""), new("moderate", "", "", 0, ""), new("healthy", "", "", 0.89, "")],
        };
        r = r with { Summary = r.Summary with { Status = "moderate" } };
        var v = PlainVerdictBuilder.Build(r, Shot(r));
        Assert.Equal("yellow", v.Light);
        Assert.Equal("الناحية القبلي", v.SpotAr);
        Assert.Contains(v.DoAr, d => d.Contains("الناحية القبلي"));
    }

    [Fact]
    public async Task Weak_crop_needs_action_and_points_to_an_agronomist()
    {
        var r = await Demo();
        r = r with { Summary = r.Summary with { Status = "weak" } };
        var v = PlainVerdictBuilder.Build(r, Shot(r));
        Assert.Equal("red", v.Light);
        Assert.Equal("محتاج تدخل", v.TitleAr);
        Assert.Contains(v.DoAr, d => d.Contains("مهندس زراعي"));
    }

    [Fact]
    public async Task Thirsty_leaves_ask_to_check_the_water()
    {
        var h = Healthy(await Demo());
        var r = h with { Ndmi = new IndexStats(-0.1, -0.1, -0.3, 0.1, -0.2, 0) };
        var v = PlainVerdictBuilder.Build(r, Shot(r));
        Assert.Equal("yellow", v.Light);
        Assert.Contains(v.DoAr, d => d.Contains("عطشان"));
    }

    [Fact]
    public async Task Cloud_and_bare_fields_are_grey_and_say_why()
    {
        var r = await Demo();
        var cloudy = PlainVerdictBuilder.Build(r with { ValidFraction = 0.3 }, Shot(r));
        Assert.Equal("grey", cloudy.Light);
        Assert.Contains(cloudy.DoAr, d => d.Contains("استنى صورة أوضح"));
        Assert.Null(cloudy.SpotAr);

        var bare = PlainVerdictBuilder.Build(r with { Summary = r.Summary with { Status = "bare" } }, Shot(r));
        Assert.Equal("grey", bare.Light);
        Assert.Equal("الأرض شكلها مش مزروعة دلوقتي", bare.TitleAr);
    }

    [Fact]
    public async Task An_old_image_says_how_old_it_is()
    {
        var r = Healthy(await Demo());
        var v = PlainVerdictBuilder.Build(r, Shot(r).AddDays(30));
        Assert.Equal(30, v.ImageAgeDays);
        Assert.Contains(v.DoAr, d => d.Contains("من 30 يوم"));
    }

    [Fact]
    public async Task Standing_water_asks_about_drainage()
    {
        var r = Healthy(await Demo()) with { WaterShare = 0.12 };
        var v = PlainVerdictBuilder.Build(r, Shot(r));
        Assert.Contains(v.DoEn, d => d.Contains("drainage"));
    }

    [Fact]
    public async Task Cells_are_a_small_letter_map_of_the_field()
    {
        var r = await Demo();
        var c = PlainVerdictBuilder.Cells(r, 64);
        Assert.InRange(c.Width, 1, 64);
        Assert.InRange(c.Height, 1, 64);
        Assert.Equal(c.Width * c.Height, c.Cells.Length);
        Assert.All(c.Cells, ch => Assert.Contains(ch, ".bwmh"));
        Assert.Contains('h', c.Cells);
        Assert.Contains('.', c.Cells); // the corners of the square around a round field
    }
}
