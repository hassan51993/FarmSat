using System.Text;
using FarmSat.Core.Analysis;
using FarmSat.Core.Geo;
using FarmSat.Core.Raster;
using FarmSat.Core.Sources;
using FarmSat.Pdf;

namespace FarmSat.Core.Tests;

public class BidiTextTests
{
    private static string Show(string text, bool rtl) =>
        string.Join(" | ", BidiText.VisualRuns(text, rtl).Select(r => (r.Rtl ? "R:" : "L:") + r.Text));

    [Fact]
    public void Numbers_keep_their_percent_sign_and_runs_come_in_visual_order()
    {
        // Read right to left: "الزرع" first, then 73%, then "من الأرض".
        Assert.Equal("R: من الأرض. | L:73% | R:الزرع مغطي حوالي ", Show("الزرع مغطي حوالي 73% من الأرض.", true));
        Assert.Equal("L:2026-12-21 | R:تاريخ ", Show("تاريخ 2026-12-21", true));
        // Two numbers with an Arabic colon between them stay two numbers.
        Assert.Equal("R: صورة | L:20 | R::  | L:2026-12-25 | R:لـ ", Show("لـ 2026-12-25: 20 صورة", true));
        Assert.Equal("L:NDVI 0.52, SAVI 0.38", Show("NDVI 0.52, SAVI 0.38", false));
    }

    [Fact]
    public void Brackets_follow_what_they_enclose()
    {
        Assert.Equal("L:Sample pivot (desert road) | R:الأرض: ", Show("الأرض: Sample pivot (desert road)", true));
        Assert.Equal("R:) | L:0.65 | R:الصحة (", Show("الصحة (0.65)", true)); // brackets mirror in the Arabic runs
    }

    [Fact]
    public void English_text_with_an_arabic_word_keeps_left_to_right_order()
    {
        Assert.Equal("L:Field  | R:الحقل | L: is ready", Show("Field الحقل is ready", false));
        Assert.False(BidiText.StartsRtl("NDVI 0.5"));
        Assert.True(BidiText.StartsRtl("0.5 الحقل"));
    }
}

public class PdfReportTests
{
    private static readonly Field Pivot = Field.Circle(Samples.PivotCenter, Samples.PivotRadius, "sample pivot");

    [Theory]
    [InlineData("ar")]
    [InlineData("en")]
    public async Task Renders_a_pdf_with_the_arabic_font_embedded(string lang)
    {
        var readers = new RangeReaderFactory(new HttpClient());
        var to = new DateOnly(2026, 12, 24);
        var analyzer = new FieldAnalyzer(new DemoImageSource(readers, to), readers);
        var r = await analyzer.AnalyzeAsync(Pivot, new AnalysisOptions { To = to });
        var t = await analyzer.TrendAsync(Pivot, new TrendOptions { To = to, Days = 120 });

        var pdf = PdfReport.Render(r, t, lang);

        Assert.True(pdf.Length > 20_000, $"{pdf.Length} bytes");
        Assert.Equal("%PDF", Encoding.ASCII.GetString(pdf, 0, 4));
        string raw = Encoding.Latin1.GetString(pdf);
        Assert.Contains("IBMPlexSansArabic", raw);
        Assert.Contains("/Count 2", raw); // summary and map on page 1, trend on page 2
    }

    [Fact]
    public async Task Works_without_a_trend()
    {
        var readers = new RangeReaderFactory(new HttpClient());
        var r = await new FieldAnalyzer(new DemoImageSource(readers), readers).AnalyzeAsync(Pivot);
        var pdf = PdfReport.Render(r, null, "ar");
        Assert.Contains("/Count 1", Encoding.Latin1.GetString(pdf));
    }

    [Theory]
    [InlineData("ar")]
    [InlineData("en")]
    public async Task Several_fields_get_a_ranked_table_then_a_page_each(string lang)
    {
        var readers = new RangeReaderFactory(new HttpClient());
        var to = new DateOnly(2026, 12, 24);
        var analyzer = new FieldAnalyzer(new DemoImageSource(readers, to), readers);
        var fields = new[]
        {
            Field.Circle(new GeoPoint(30.3908, 30.4071), 250, "الغربية"),
            Field.Circle(new GeoPoint(30.4108, 30.4071), 250, "East pivot"),
            new Field([new(30.39, 30.40), new(30.39001, 30.40), new(30.39001, 30.40001), new(30.39, 30.40)], "tiny"),
        };
        var m = await MultiField.RunAsync(analyzer, fields, new AnalysisOptions { To = to });

        var pdf = PdfReport.RenderMany(m, lang);
        string raw = Encoding.Latin1.GetString(pdf);
        Assert.Equal("%PDF", raw[..4]);
        Assert.Contains("/Count 3", raw); // the table, then two fields with a result
        if (Environment.GetEnvironmentVariable("FARMSAT_PDF_OUT") is { } dir) File.WriteAllBytes(Path.Combine(dir, $"fields-{lang}.pdf"), pdf);
    }
}
