using System.Buffers.Binary;
using System.IO.Compression;
using FarmSat.Core.Imaging;
using FarmSat.Core.Raster;

namespace FarmSat.Core.Tests;

public class RasterTests
{
    [Fact]
    public async Task Cog_round_trips_16_bit_across_tiles()
    {
        int w = 300, h = 270;
        var data = new ushort[w * h];
        for (int i = 0; i < data.Length; i++) data[i] = (ushort)(1000 + (i * 37 % 9000));
        var bytes = CogWriter.Write(data, w, h, 1, 16, 200000, 3400000, 10, 32636, tileSize: 128);

        var cog = await CogReader.OpenAsync(new MemoryRangeReader("m", bytes));
        Assert.Equal(w, cog.Width);
        Assert.Equal(h, cog.Height);
        Assert.Equal(32636, cog.Epsg);
        Assert.Equal(2, cog.Predictor);

        var win = await cog.ReadWindowAsync(120, 100, 60, 70); // spans four tiles
        for (int y = 0; y < 70; y++)
        for (int x = 0; x < 60; x++)
            Assert.Equal(data[(100 + y) * w + 120 + x], win.At(120 + x, 100 + y));
    }

    [Fact]
    public async Task Cog_round_trips_8_bit_rgb_and_maps_coordinates()
    {
        int w = 50, h = 40;
        var data = new ushort[w * h * 3];
        for (int i = 0; i < w * h; i++) { data[i * 3] = (ushort)(i % 256); data[i * 3 + 1] = (ushort)((i * 3) % 256); data[i * 3 + 2] = 200; }
        var bytes = CogWriter.Write(data, w, h, 3, 8, 500000, 3000000, 10, 32636, tileSize: 32);
        var cog = await CogReader.OpenAsync(new MemoryRangeReader("m", bytes));
        Assert.Equal(3, cog.SamplesPerPixel);

        var (col, row) = cog.ToPixel(500000 + 105, 3000000 - 55);
        Assert.Equal(10.5, col, 6);
        Assert.Equal(5.5, row, 6);

        var win = await cog.ReadWindowAsync(0, 0, w, h);
        int idx = 5 * w + 10;
        Assert.Equal(data[idx * 3 + 1], win.At(10, 5, 1));
        Assert.Equal(200, win.At(49, 39, 2));
        Assert.Equal(0, win.At(60, 5)); // outside the image reads as nodata
    }

    [Fact]
    public async Task Cog_reader_rejects_files_that_are_not_tiff()
    {
        await Assert.ThrowsAnyAsync<Exception>(() => CogReader.OpenAsync(new MemoryRangeReader("m", "hello world, not a tiff"u8.ToArray())));
    }

    [Fact]
    public void Png_has_signature_size_and_pixels()
    {
        var rgba = new byte[3 * 2 * 4];
        rgba[0] = 255; rgba[3] = 255;
        var png = PngWriter.WriteRgba(rgba, 3, 2);
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, png[..4]);
        Assert.Equal(3, BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16)));
        Assert.Equal(2, BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20)));

        int idat = IndexOf(png, "IDAT"u8.ToArray());
        int len = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(idat - 4));
        using var z = new ZLibStream(new MemoryStream(png, idat + 4, len), CompressionMode.Decompress);
        using var ms = new MemoryStream();
        z.CopyTo(ms);
        Assert.Equal(2 * (1 + 3 * 4), ms.Length);
        Assert.Equal(255, ms.ToArray()[1]);
    }

    private static int IndexOf(byte[] hay, byte[] needle)
    {
        for (int i = 0; i <= hay.Length - needle.Length; i++)
            if (hay.AsSpan(i, needle.Length).SequenceEqual(needle)) return i;
        return -1;
    }
}
