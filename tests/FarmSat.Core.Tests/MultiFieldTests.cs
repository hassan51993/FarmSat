using FarmSat.Core.Analysis;
using FarmSat.Core.Geo;
using FarmSat.Core.Raster;
using FarmSat.Core.Sources;

namespace FarmSat.Core.Tests;

public class MultiFieldTests
{
    private static readonly DateOnly To = new(2026, 12, 24);

    private static FieldAnalyzer DemoAnalyzer()
    {
        var readers = new RangeReaderFactory(new HttpClient());
        return new FieldAnalyzer(new DemoImageSource(readers, To), readers);
    }

    private static Field Pivot(double dLon, string name) =>
        Field.Circle(new GeoPoint(Samples.PivotCenter.Lon + dLon, Samples.PivotCenter.Lat), 250, name);

    [Fact]
    public void A_feature_collection_gives_one_field_per_polygon_with_unique_names()
    {
        const string json = """
        {"type":"FeatureCollection","features":[
          {"type":"Feature","properties":{"name":"North"},"geometry":{"type":"Polygon","coordinates":[[[30.38,30.40],[30.39,30.40],[30.39,30.41],[30.38,30.40]]]}},
          {"type":"Feature","properties":{},"geometry":{"type":"Point","coordinates":[30.38,30.40]}},
          {"type":"Feature","properties":{"name":"North"},"geometry":{"type":"Polygon","coordinates":[[[30.40,30.40],[30.41,30.40],[30.41,30.41],[30.40,30.40]]]}},
          {"type":"Feature","properties":{},"geometry":{"type":"Polygon","coordinates":[[[30.42,30.40],[30.43,30.40],[30.43,30.41],[30.42,30.40]]]}}
        ]}
        """;
        var fields = FieldParser.ManyFromGeoJson(json, "farm");
        Assert.Equal(["North", "North (2)", "farm 4"], fields.Select(f => f.Name));
    }

    [Fact]
    public void A_kml_gives_one_field_per_placemark()
    {
        const string kml = """
        <kml><Document><name>doc</name>
          <Placemark><name>A</name><Polygon><outerBoundaryIs><LinearRing><coordinates>30.38,30.40,0 30.39,30.40,0 30.39,30.41,0 30.38,30.40,0</coordinates></LinearRing></outerBoundaryIs></Polygon></Placemark>
          <Placemark><name>B</name><Polygon><outerBoundaryIs><LinearRing><coordinates>30.40,30.40,0 30.41,30.40,0 30.41,30.41,0 30.40,30.40,0</coordinates></LinearRing></outerBoundaryIs></Polygon></Placemark>
        </Document></kml>
        """;
        Assert.Equal(["A", "B"], FieldParser.ManyFromKml(kml).Select(f => f.Name));
        Assert.Single(FieldParser.ManyFromGeoJson("""{"type":"Polygon","coordinates":[[[30.38,30.40],[30.39,30.40],[30.39,30.41],[30.38,30.40]]]}"""));
    }

    [Fact]
    public async Task Fields_run_together_and_a_failed_one_goes_last_with_its_reason()
    {
        var tiny = new Field([new(30.39, 30.40), new(30.39001, 30.40), new(30.39001, 30.40001), new(30.39, 30.40)], "tiny");
        var m = await MultiField.RunAsync(DemoAnalyzer(), [Pivot(0, "west"), tiny, Pivot(0.02, "east")], new AnalysisOptions { To = To });

        Assert.Equal(3, m.Fields.Count);
        Assert.Equal([1, 2, 3], m.Fields.Select(f => f.Rank));
        Assert.True(m.Fields[^1].Field.Name == "tiny", string.Join("; ", m.Fields.Select(f => $"{f.Rank} {f.Field.Name} {f.Result?.Summary.Status} {f.Error}")));
        Assert.Null(m.Fields[^1].Result);
        Assert.Contains("too small", m.Fields[^1].Error);
        Assert.All(m.Fields.Take(2), f => Assert.Equal("good", f.Result!.Summary.Status));
        Assert.Equal("All 2 fields look healthy (2 of 3 have an image).", m.HeadlineEn);
    }

    [Fact]
    public async Task Weak_fields_rank_before_healthy_ones_and_bare_ones_last()
    {
        var analyzer = DemoAnalyzer();
        // The demo crop is younger (lower NDVI) the further back the image is.
        Field a = Pivot(0, "healthy"), b = Pivot(0.02, "young"), c = Pivot(0.04, "youngest");
        var ra = await analyzer.AnalyzeAsync(a, new AnalysisOptions { To = To });
        var rb = await analyzer.AnalyzeAsync(b, new AnalysisOptions { To = To.AddDays(-130), Days = 15 });
        var rc = await analyzer.AnalyzeAsync(c, new AnalysisOptions { To = To.AddDays(-170), Days = 15 });
        Assert.Equal("moderate", rb.Summary.Status);

        var m = MultiField.Rank([a, b, c], [(ra, null), (rb, null), (rc, null)]);
        Assert.Equal(["youngest", "young", "healthy"], m.Fields.Select(f => f.Field.Name));
        Assert.Equal(2, m.NeedAttention);
        Assert.Contains("\"youngest\"", m.HeadlineAr);
    }

    [Fact]
    public async Task More_than_the_limit_is_refused()
    {
        var many = Enumerable.Range(0, MultiField.MaxFields + 1).Select(i => Pivot(i * 0.01, $"f{i}")).ToList();
        await Assert.ThrowsAsync<ArgumentException>(() => MultiField.RunAsync(DemoAnalyzer(), many));
    }
}
