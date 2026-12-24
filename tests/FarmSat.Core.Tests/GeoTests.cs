using FarmSat.Core.Geo;

namespace FarmSat.Core.Tests;

public class GeoTests
{
    [Fact]
    public void Utm_central_meridian_on_equator_is_false_easting()
    {
        var (e, n) = Utm.Forward(new GeoPoint(33, 0), 36, true);
        Assert.Equal(500000, e, 3);
        Assert.Equal(0, n, 3);
    }

    [Fact]
    public void Utm_matches_published_northing_at_45_degrees()
    {
        // 45°N on the central meridian of zone 18 is 4,982,950.40 m north (WGS84).
        var (e, n) = Utm.Forward(new GeoPoint(-75, 45), 18, true);
        Assert.Equal(500000, e, 2);
        Assert.Equal(4982950.40, n, 1);
    }

    [Theory]
    [InlineData(30.3908, 30.4071)]
    [InlineData(12.4964, 41.9028)]
    [InlineData(-58.38, -34.6)]
    [InlineData(151.2, -33.87)]
    public void Utm_round_trips(double lon, double lat)
    {
        int zone = Utm.ZoneFor(lon);
        bool north = lat >= 0;
        var (e, n) = Utm.Forward(new GeoPoint(lon, lat), zone, north);
        var back = Utm.Inverse(e, n, zone, north);
        Assert.Equal(lon, back.Lon, 7);
        Assert.Equal(lat, back.Lat, 7);
    }

    [Fact]
    public void Mgrs_matches_sentinel_tile_names()
    {
        // Centroid of a real scene of tile 36RUQ, and the sample pivot that lies in tile 36RTU.
        Assert.Equal("36RUQ", Mgrs.TileFor(new GeoPoint(31.54252, 26.61895)).ToString());
        Assert.Equal("36RTU", Mgrs.TileFor(Samples.PivotCenter).ToString());
    }

    [Fact]
    public void Circle_area_matches_pi_r_squared()
    {
        var f = Field.Circle(Samples.PivotCenter, 300);
        Assert.Equal(Math.PI * 300 * 300 / 10_000, f.AreaHectares(), 0.15);
        Assert.True(f.Contains(Samples.PivotCenter.Lon, Samples.PivotCenter.Lat));
        Assert.False(f.Contains(Samples.PivotCenter.Lon + 0.01, Samples.PivotCenter.Lat));
    }

    [Fact]
    public void Reads_geojson_feature_collection_and_name()
    {
        const string json = """
        {"type":"FeatureCollection","features":[{"type":"Feature","properties":{"name":"North plot"},
         "geometry":{"type":"Polygon","coordinates":[[[30.38,30.40],[30.39,30.40],[30.39,30.41],[30.38,30.41],[30.38,30.40]]]}}]}
        """;
        var f = FieldParser.FromGeoJson(json);
        Assert.Equal("North plot", f.Name);
        Assert.Equal(4, f.Ring.Count);
        Assert.True(f.Contains(30.385, 30.405));
    }

    [Fact]
    public void Reads_multipolygon_and_kml()
    {
        var mp = FieldParser.FromGeoJson("""{"type":"MultiPolygon","coordinates":[[[[1,1],[2,1],[2,2],[1,1]]]]}""");
        Assert.Equal(3, mp.Ring.Count);

        const string kml = """
        <kml><Document><Placemark><name>Plot A</name><Polygon><outerBoundaryIs><LinearRing>
        <coordinates>30.38,30.40,0 30.39,30.40,0 30.39,30.41,0 30.38,30.40,0</coordinates>
        </LinearRing></outerBoundaryIs></Polygon></Placemark></Document></kml>
        """;
        var k = FieldParser.FromKml(kml);
        Assert.Equal("Plot A", k.Name);
        Assert.Equal(3, k.Ring.Count);
    }

    [Fact]
    public void Rejects_swapped_or_invalid_coordinates()
    {
        Assert.Throws<ArgumentException>(() => new Field([new(30, 95), new(31, 95), new(31, 96)]));
        Assert.Throws<FormatException>(() => FieldParser.FromGeoJson("""{"type":"Point","coordinates":[1,2]}"""));
    }
}
