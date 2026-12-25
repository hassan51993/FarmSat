using FarmSat.Core.Geo;
using FarmSat.Core.Radar;
using FarmSat.Core.Raster;

namespace FarmSat.Core.Tests;

public class RadarTests
{
    private static readonly Field Pivot = Field.Circle(Samples.PivotCenter, Samples.PivotRadius, "sample pivot");
    private static readonly DateOnly To = new(2026, 12, 24);

    [Fact]
    public void Ground_control_points_map_lon_lat_to_pixel_and_line()
    {
        // A tilted grid, as a radar scene is: pixel and line are not aligned with north.
        var gcps = new List<double>();
        for (int j = 0; j < 7; j++)
        for (int i = 0; i < 7; i++)
        {
            double px = i * 1000, ln = j * 1000;
            gcps.AddRange([px, ln, 0, 30 + px * 1e-4 + ln * 2e-5, 31 - ln * 9e-5 + px * 1e-5, 0]);
        }
        var m = GcpModel.Fit(gcps, 30.3, 30.75);
        var (p, l) = m.ToImage(30 + 2500 * 1e-4 + 3500 * 2e-5, 31 - 3500 * 9e-5 + 2500 * 1e-5);
        Assert.Equal(2500, p, 1);
        Assert.Equal(3500, l, 1);
        Assert.Throws<InvalidDataException>(() => GcpModel.Fit(gcps.Take(18).ToList(), 30, 31));
    }

    [Fact]
    public void Calibration_table_interpolates_and_gives_decibels()
    {
        const string xml = """
        <calibration><calibrationVectorList count="2">
          <calibrationVector><line>0</line><pixel count="2">0 100</pixel><sigmaNought count="2">400 600</sigmaNought></calibrationVector>
          <calibrationVector><line>100</line><pixel count="2">0 100</pixel><sigmaNought count="2">500 700</sigmaNought></calibrationVector>
        </calibrationVectorList></calibration>
        """;
        var lut = CalibrationLut.Parse(xml);
        Assert.Equal(550, lut.SigmaNought(50, 50), 6);
        Assert.Equal(400, lut.SigmaNought(-5, -5), 6);
        Assert.Equal(700, lut.SigmaNought(500, 500), 6);
        Assert.Equal(0, lut.ToDb(400, 0, 0), 6);       // DN equal to A is 1, so 0 dB
        Assert.Equal(-20, lut.ToDb(40, 0, 0), 6);
        Assert.True(double.IsNaN(lut.ToDb(0, 0, 0)));
    }

    [Fact]
    public async Task Zstd_tiles_with_ground_control_points_round_trip()
    {
        var data = Enumerable.Range(0, 300 * 200).Select(i => (ushort)(i % 5000 + 1)).ToArray();
        double[] gcps = [0, 0, 0, 30, 31, 0, 300, 0, 0, 30.03, 31, 0, 0, 200, 0, 30, 30.98, 0];
        var tif = CogWriter.Write(data, 300, 200, 1, 16, 0, 0, 1, 4326, 256, zstd: true, gcps: gcps);
        var readers = new RangeReaderFactory(new HttpClient());
        readers.RegisterMemory("memory://t.tif", tif);
        var cog = await CogReader.OpenAsync(readers.Create("memory://t.tif"));
        Assert.Equal(50000, cog.Compression);
        Assert.Equal(gcps, cog.Tiepoints);
        var win = await cog.ReadWindowAsync(250, 190, 30, 10);
        Assert.Equal(data[190 * 300 + 250], win.At(250, 190));
        Assert.Equal(data[199 * 300 + 279], win.At(279, 199));
    }

    [Fact]
    public async Task Demo_passes_show_the_crop_growing_in_VH()
    {
        var readers = new RangeReaderFactory(new HttpClient());
        var t = await new RadarAnalyzer(new DemoRadarSource(readers, To), readers).TrendAsync(Pivot, new RadarOptions { To = To, Days = 90 });

        Assert.Equal(12, t.Points.Count); // the newest 12 of 16 passes
        Assert.Equal(To, t.Points[^1].Date);
        Assert.True(t.Points[0].VhDb < t.Points[^1].VhDb - 2, $"VH {t.Points[0].VhDb} -> {t.Points[^1].VhDb}");
        double expected = -24 + 9 * Math.Clamp((To.DayNumber - To.AddDays(-180).DayNumber) / 180.0, 0, 1);
        Assert.Equal(expected, t.Points[^1].VhDb, 1);
        Assert.InRange(t.Points[^1].ValidFraction, 0.95, 1.0);
        Assert.Equal(0x89, t.LatestVhPng![0]);
        Assert.Equal("ascending", t.OrbitState);
    }

    [Fact]
    public async Task No_pass_means_a_clear_error()
    {
        var readers = new RangeReaderFactory(new HttpClient());
        var analyzer = new RadarAnalyzer(new DemoRadarSource(readers, To), readers);
        await Assert.ThrowsAsync<FarmSat.Core.Analysis.NoImageFoundException>(() =>
            analyzer.TrendAsync(Pivot, new RadarOptions { To = To.AddDays(400), Days = 30 }));
    }
}
