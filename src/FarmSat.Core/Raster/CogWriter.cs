using System.Buffers.Binary;
using System.IO.Compression;

namespace FarmSat.Core.Raster;

/// <summary>
/// Writes a minimal tiled GeoTIFF (DEFLATE + predictor 2), readable by <see cref="CogReader"/>, GDAL and QGIS.
/// Used for the demo scene, the tests, and NDVI GeoTIFF export.
/// </summary>
public static class CogWriter
{
    /// <param name="zstd">Compress tiles with ZSTD (TIFF compression 50000) instead of DEFLATE, with no predictor.</param>
    /// <param name="gcps">Ground control points (pixel, line, 0, lon, lat, 0 each) instead of a map grid, like Sentinel-1 GRD.</param>
    public static byte[] Write(ushort[] data, int width, int height, int samples, int bits, double originX, double originY,
        double pixelSize, int epsg, int tileSize = 256, bool zstd = false, double[]? gcps = null)
    {
        if (data.Length != width * height * samples) throw new ArgumentException("Data length does not match size.");
        int tilesX = (width + tileSize - 1) / tileSize, tilesY = (height + tileSize - 1) / tileSize;
        int bps = bits / 8;

        var tiles = new List<byte[]>();
        for (int ty = 0; ty < tilesY; ty++)
        for (int tx = 0; tx < tilesX; tx++)
        {
            var vals = new ushort[tileSize * tileSize * samples];
            for (int y = 0; y < tileSize; y++)
            for (int x = 0; x < tileSize; x++)
            {
                int gx = tx * tileSize + x, gy = ty * tileSize + y;
                if (gx >= width || gy >= height) continue;
                for (int s = 0; s < samples; s++) vals[(y * tileSize + x) * samples + s] = data[(gy * width + gx) * samples + s];
            }
            // Predictor 2: store differences along each row.
            int rowLen = tileSize * samples;
            for (int r = 0; r < tileSize && !zstd; r++)
            for (int i = rowLen - 1; i >= samples; i--)
            {
                int k = r * rowLen + i;
                vals[k] = (ushort)((vals[k] - vals[k - samples]) & (bps == 2 ? 0xFFFF : 0xFF));
            }
            var raw = new byte[vals.Length * bps];
            for (int i = 0; i < vals.Length; i++)
            {
                if (bps == 2) BinaryPrimitives.WriteUInt16LittleEndian(raw.AsSpan(i * 2), vals[i]);
                else raw[i] = (byte)vals[i];
            }
            if (zstd)
            {
                using var c = new ZstdSharp.Compressor(3);
                tiles.Add(c.Wrap(raw).ToArray());
                continue;
            }
            using var ms = new MemoryStream();
            using (var z = new ZLibStream(ms, CompressionLevel.Fastest, leaveOpen: true)) z.Write(raw);
            tiles.Add(ms.ToArray());
        }

        // Layout: header(8) | IFD | extra data | tiles
        var entries = new List<(ushort tag, ushort type, uint count, byte[] value)>();
        byte[] U16(params ushort[] v) { var b = new byte[v.Length * 2]; for (int i = 0; i < v.Length; i++) BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(i * 2), v[i]); return b; }
        byte[] U32(params uint[] v) { var b = new byte[v.Length * 4]; for (int i = 0; i < v.Length; i++) BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(i * 4), v[i]); return b; }
        byte[] F64(params double[] v) { var b = new byte[v.Length * 8]; for (int i = 0; i < v.Length; i++) BinaryPrimitives.WriteDoubleLittleEndian(b.AsSpan(i * 8), v[i]); return b; }

        entries.Add((256, 4, 1, U32((uint)width)));
        entries.Add((257, 4, 1, U32((uint)height)));
        entries.Add((258, 3, (uint)samples, U16(Enumerable.Repeat((ushort)bits, samples).ToArray())));
        entries.Add((259, 3, 1, U16(zstd ? (ushort)50000 : (ushort)8)));
        entries.Add((262, 3, 1, U16(samples == 3 ? (ushort)2 : (ushort)1)));
        entries.Add((277, 3, 1, U16((ushort)samples)));
        entries.Add((284, 3, 1, U16(1)));
        entries.Add((317, 3, 1, U16(zstd ? (ushort)1 : (ushort)2)));
        entries.Add((322, 3, 1, U16((ushort)tileSize)));
        entries.Add((323, 3, 1, U16((ushort)tileSize)));
        entries.Add((324, 4, (uint)tiles.Count, new byte[tiles.Count * 4])); // patched below
        entries.Add((325, 4, (uint)tiles.Count, U32(tiles.Select(t => (uint)t.Length).ToArray())));
        entries.Add((339, 3, (uint)samples, U16(Enumerable.Repeat((ushort)1, samples).ToArray())));
        if (gcps is null) entries.Add((33550, 12, 3, F64(pixelSize, pixelSize, 0)));
        entries.Add(gcps is null ? ((ushort)33922, (ushort)12, 6u, F64(0, 0, 0, originX, originY, 0)) : ((ushort)33922, (ushort)12, (uint)gcps.Length, F64(gcps)));
        bool projected = epsg != 4326;
        entries.Add((34735, 3, 16, U16(1, 1, 0, 3,
            1024, 0, 1, (ushort)(projected ? 1 : 2),
            1025, 0, 1, 1,
            (ushort)(projected ? 3072 : 2048), 0, 1, (ushort)epsg)));

        int ifdSize = 2 + entries.Count * 12 + 4;
        long extraOffset = 8 + ifdSize;
        long cursor = extraOffset;
        var extraOffsets = new long[entries.Count];
        for (int i = 0; i < entries.Count; i++)
        {
            if (entries[i].value.Length > 4) { extraOffsets[i] = cursor; cursor += entries[i].value.Length; if (cursor % 2 == 1) cursor++; }
        }
        long tileStart = cursor;
        var tileOffsets = new uint[tiles.Count];
        long t0 = tileStart;
        for (int i = 0; i < tiles.Count; i++) { tileOffsets[i] = (uint)t0; t0 += tiles[i].Length; }
        int offIdx = entries.FindIndex(e => e.tag == 324);
        entries[offIdx] = (324, 4, (uint)tiles.Count, U32(tileOffsets));

        using var output = new MemoryStream();
        output.Write("II"u8);
        output.Write(U16(42));
        output.Write(U32(8));
        output.Write(U16((ushort)entries.Count));
        for (int i = 0; i < entries.Count; i++)
        {
            var (tag, type, count, value) = entries[i];
            output.Write(U16(tag, type));
            output.Write(U32(count));
            if (value.Length <= 4) { var v = new byte[4]; value.CopyTo(v, 0); output.Write(v); }
            else output.Write(U32((uint)extraOffsets[i]));
        }
        output.Write(U32(0));
        for (int i = 0; i < entries.Count; i++)
        {
            if (entries[i].value.Length <= 4) continue;
            output.Position = extraOffsets[i];
            output.Write(entries[i].value);
        }
        output.Position = tileStart;
        foreach (var t in tiles) output.Write(t);
        return output.ToArray();
    }
}
