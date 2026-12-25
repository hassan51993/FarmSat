using FarmSat.Core.Places;

namespace FarmSat.Core.Tests;

public class PlaceTests
{
    [Fact]
    public void Results_become_places_and_broken_ones_are_dropped()
    {
        var p = OpenMeteoPlaceSearch.Parse(Samples.Fixture("open-meteo-geocoding.json"));
        Assert.Equal(2, p.Count);
        Assert.Equal("وادي النطرون", p[0].Name);
        Assert.Equal("البحيرة", p[0].Region);
        Assert.Equal(30.41667, p[0].Lat);
        Assert.Null(p[1].Region);
    }

    [Fact]
    public void No_results_is_an_empty_list() => Assert.Empty(OpenMeteoPlaceSearch.Parse("{\"generationtime_ms\":0.1}"));

    [Fact]
    public async Task The_query_is_escaped_and_needs_no_key()
    {
        var handler = new FakeHandler(_ => FakeHandler.Text(Samples.Fixture("open-meteo-geocoding.json")));
        var p = await new OpenMeteoPlaceSearch(new HttpClient(handler)).SearchAsync("وادي النطرون", "ar");
        var url = handler.Requests.Single().Request.RequestUri!.AbsoluteUri;
        Assert.StartsWith("https://geocoding-api.open-meteo.com/v1/search?name=%D9%88", url);
        Assert.Contains("language=ar", url);
        Assert.DoesNotContain("key", url, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(2, p.Count);
    }

    [Fact]
    public async Task A_one_letter_query_asks_nothing()
    {
        var handler = new FakeHandler(_ => throw new InvalidOperationException("should not be called"));
        Assert.Empty(await new OpenMeteoPlaceSearch(new HttpClient(handler)).SearchAsync(" x ", "en"));
    }
}
