using System.Net;
using System.Text.Json;
using FarmSat.Core.Geo;
using FarmSat.Core.Sources;
using FarmSat.Core.Stac;

namespace FarmSat.Core.Tests;

public class StacAndSourceTests
{
    [Fact]
    public void Parses_a_real_earth_search_item()
    {
        var item = StacItemParser.Parse(Samples.Fixture("S2B_36RTU_20261221_0_L2A.json"));
        Assert.Equal("S2B_36RTU_20261221_0_L2A", item.Id);
        Assert.Equal(32636, item.Epsg);
        Assert.Equal("05.13", item.ProcessingBaseline);
        Assert.Equal(new DateOnly(2026, 12, 21), DateOnly.FromDateTime(item.Datetime.UtcDateTime));
        Assert.EndsWith("/B04.tif", item.Asset("red").Href);
        Assert.Equal(0.0001, item.Asset("nir").Scale);
        Assert.Equal(-0.1, item.Asset("nir").Offset);
        Assert.EndsWith("/SCL.tif", item.Asset("scl").Href);
        Assert.True(item.Bounds.Contains(Field.Circle(Samples.PivotCenter, Samples.PivotRadius).Bounds));
    }

    [Fact]
    public void Parses_bucket_listing()
    {
        var prefixes = SentinelCogsBucketSource.ParseCommonPrefixes(Samples.Fixture("bucket-listing.xml"));
        Assert.Contains(prefixes, p => p.EndsWith("S2B_36RTU_20261221_0_L2A/"));
    }

    [Fact]
    public async Task Earth_search_posts_the_field_and_sorts_newest_first()
    {
        string item = Samples.Fixture("S2B_36RTU_20261221_0_L2A.json");
        string older = item.Replace("2026-12-21T", "2026-12-11T").Replace("\"S2B_36RTU_20261221_0_L2A\"", "\"OLDER\"");
        var handler = new FakeHandler(_ => FakeHandler.Text($"{{\"type\":\"FeatureCollection\",\"features\":[{older},{item}]}}"));
        var source = new EarthSearchSource(new HttpClient(handler));

        var field = Field.Circle(Samples.PivotCenter, Samples.PivotRadius);
        var items = await source.SearchAsync(field, new DateOnly(2026, 11, 1), new DateOnly(2026, 12, 24));

        Assert.Equal(["S2B_36RTU_20261221_0_L2A", "OLDER"], items.Select(i => i.Id));
        var (req, body) = handler.Requests.Single();
        Assert.Equal(HttpMethod.Post, req.Method);
        Assert.EndsWith("/v1/search", req.RequestUri!.AbsolutePath);
        using var doc = JsonDocument.Parse(body!);
        Assert.Equal("sentinel-2-l2a", doc.RootElement.GetProperty("collections")[0].GetString());
        Assert.Equal("Polygon", doc.RootElement.GetProperty("intersects").GetProperty("type").GetString());
        Assert.Equal("2026-11-01T00:00:00Z/2026-12-24T23:59:59Z", doc.RootElement.GetProperty("datetime").GetString());
        Assert.Equal(50, doc.RootElement.GetProperty("limit").GetInt32());

        // A longer search (the trend) asks for more results, through the fallback source too.
        IImageSource fallback = new FallbackImageSource(source);
        await fallback.SearchAsync(field, new DateOnly(2026, 6, 1), new DateOnly(2026, 12, 24), 108);
        using var doc2 = JsonDocument.Parse(handler.Requests[^1].Body!);
        Assert.Equal(108, doc2.RootElement.GetProperty("limit").GetInt32());
    }

    [Fact]
    public async Task Bucket_source_lists_tile_months_and_reads_items()
    {
        string listing = Samples.Fixture("bucket-listing.xml");
        string item = Samples.Fixture("S2B_36RTU_20261221_0_L2A.json");
        var handler = new FakeHandler(r =>
        {
            string url = r.RequestUri!.ToString();
            if (url.Contains("list-type=2"))
                return FakeHandler.Text(url.Contains("%2F2026%2F12%2F") || url.Contains("/2026/12/") ? listing : "<ListBucketResult></ListBucketResult>");
            if (url.EndsWith("S2B_36RTU_20261221_0_L2A.json")) return FakeHandler.Text(item);
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });
        var source = new SentinelCogsBucketSource(new HttpClient(handler));
        var items = await source.SearchAsync(Field.Circle(Samples.PivotCenter, Samples.PivotRadius), new DateOnly(2026, 12, 15), new DateOnly(2026, 12, 24));

        Assert.Equal("S2B_36RTU_20261221_0_L2A", items.Single().Id);
        Assert.Contains(handler.Requests, r => Uri.UnescapeDataString(r.Request.RequestUri!.Query).Contains("sentinel-s2-l2a-cogs/36/R/TU/2026/12/"));
    }

    [Fact]
    public async Task Fallback_uses_the_second_source_when_the_first_fails()
    {
        var broken = new EarthSearchSource(new HttpClient(new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.Forbidden))));
        var item = StacItemParser.Parse(Samples.Fixture("S2B_36RTU_20261221_0_L2A.json"));
        var fallback = new FallbackImageSource(broken, new FixedSource(item));

        var items = await fallback.SearchAsync(Field.Circle(Samples.PivotCenter, 100), new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 24));
        Assert.Single(items);
        Assert.Equal("fixed", fallback.LastUsed);
        Assert.Single(fallback.Errors);
    }
}
