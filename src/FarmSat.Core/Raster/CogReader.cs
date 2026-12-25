using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.IO.Compression;

namespace FarmSat.Core.Raster;

/// <summary>
/// A small reader for tiled GeoTIFF / Cloud Optimized GeoTIFF files in pure C#, no GDAL needed.
/// Supports what Sentinel-2 COGs use: little-endian classic TIFF, tiled, DEFLATE or no compression,
/// predictor 1 or 2, 8 or 16 bit unsigned samples, chunky (interleaved) bands.
/// Only the full-resolution image (the first IFD) is read.
/// </summary>
public sealed class CogReader
{
    private const int TagWidth = 256, TagHeight = 257, TagBits = 258, TagCompression = 259, TagSamples = 277,
        TagPlanar = 284, TagPredictor = 317, TagTileWidth = 322, TagTileLength = 323, TagTileOffsets = 324,
        TagTileByteCounts = 325, TagSampleFormat = 339, TagPixelScale = 33550, TagTiepoint = 33922, TagGeoKeys = 34735;

    private readonly IRangeReader _reader;
    private readonly long[] _tileOffsets;
    private readonly long[] _tileByteCounts;
    private readonly ConcurrentDictionary<int, Task<ushort[]>> _tiles = new();

    public int Width { get; }
    public int Height { get; }
    public int TileWidth { get; }
    public int TileHeight { get; }
    public int SamplesPerPixel { get; }
    public int BitsPerSample { get; }
    public int Compression { get; }
    public int Predictor { get; }
    /// <summary>Map X of the left edge of pixel column 0.</summary>
    public double OriginX { get; }
    /// <summary>Map Y of the top edge of pixel row 0.</summary>
    public double OriginY { get; }
    public double PixelSizeX { get; }
    public double PixelSizeY { get; }
    public int? Epsg { get; }
    /// <summary>
    /// The ModelTiepoint tag as stored: (pixel, line, 0, x, y, z) per point. One point for a map-projected image;
    /// many ground control points (GCPs) for an image in its own geometry, like a Sentinel-1 GRD.
    /// </summary>
    public IReadOnlyList<double> Tiepoints { get; }
    public string Source => _reader.Source;

    private int TilesAcross => (Width + TileWidth - 1) / TileWidth;

    private CogReader(IRangeReader reader, Dictionary<int, long[]> tags, int? epsg, double[] scale, double[] tie)
    {
        _reader = reader;
        Width = (int)tags[TagWidth][0];
        Height = (int)tags[TagHeight][0];
        BitsPerSample = (int)tags[TagBits][0];
        Compression = (int)(tags.GetValueOrDefault(TagCompression)?[0] ?? 1);
        SamplesPerPixel = (int)(tags.GetValueOrDefault(TagSamples)?[0] ?? 1);
        Predictor = (int)(tags.GetValueOrDefault(TagPredictor)?[0] ?? 1);
        int planar = (int)(tags.GetValueOrDefault(TagPlanar)?[0] ?? 1);
        int sampleFormat = (int)(tags.GetValueOrDefault(TagSampleFormat)?[0] ?? 1);

        if (!tags.ContainsKey(TagTileWidth)) throw new NotSupportedException($"{reader.Source} is not tiled. Only tiled GeoTIFFs (COGs) are supported.");
        TileWidth = (int)tags[TagTileWidth][0];
        TileHeight = (int)tags[TagTileLength][0];
        _tileOffsets = tags[TagTileOffsets];
        _tileByteCounts = tags[TagTileByteCounts];

        if (BitsPerSample is not (8 or 16)) throw new NotSupportedException($"{BitsPerSample}-bit samples are not supported.");
        if (Compression is not (1 or 8 or 32946 or 50000)) throw new NotSupportedException($"TIFF compression {Compression} is not supported (only none, DEFLATE and ZSTD).");
        if (Predictor is not (1 or 2)) throw new NotSupportedException($"TIFF predictor {Predictor} is not supported.");
        if (planar != 1 && SamplesPerPixel > 1) throw new NotSupportedException("Planar (separate band) layout is not supported.");
        if (sampleFormat != 1) throw new NotSupportedException("Only unsigned integer samples are supported.");

        Epsg = epsg;
        Tiepoints = tie;
        PixelSizeX = scale[0];
        PixelSizeY = scale[1];
        OriginX = tie[3] - tie[0] * PixelSizeX;
        OriginY = tie[4] + tie[1] * PixelSizeY;
    }

    public static async Task<CogReader> OpenAsync(IRangeReader reader, CancellationToken ct = default)
    {
        const int headerChunk = 64 * 1024;
        var buffer = new HeaderBuffer(reader, await reader.ReadAsync(0, headerChunk, ct).ConfigureAwait(false));

        var head = await buffer.GetAsync(0, 8, ct).ConfigureAwait(false);
        if (head[0] != (byte)'I' || head[1] != (byte)'I') throw new NotSupportedException("Only little-endian TIFF files are supported.");
        ushort magic = BinaryPrimitives.ReadUInt16LittleEndian(head.AsSpan(2));
        if (magic == 43) throw new NotSupportedException("BigTIFF is not supported yet.");
        if (magic != 42) throw new InvalidDataException($"{reader.Source} is not a TIFF file.");
        uint ifdOffset = BinaryPrimitives.ReadUInt32LittleEndian(head.AsSpan(4));

        var countBytes = await buffer.GetAsync(ifdOffset, 2, ct).ConfigureAwait(false);
        int count = BinaryPrimitives.ReadUInt16LittleEndian(countBytes);
        var entries = await buffer.GetAsync(ifdOffset + 2, count * 12, ct).ConfigureAwait(false);

        var tags = new Dictionary<int, long[]>();
        double[] scale = [1, 1, 0];
        double[] tie = [0, 0, 0, 0, 0, 0];
        int? epsg = null;

        for (int i = 0; i < count; i++)
        {
            var e = entries.AsSpan(i * 12, 12);
            int tag = BinaryPrimitives.ReadUInt16LittleEndian(e);
            int type = BinaryPrimitives.ReadUInt16LittleEndian(e[2..]);
            int n = (int)BinaryPrimitives.ReadUInt32LittleEndian(e[4..]);
            int size = type switch { 1 or 2 or 6 or 7 => 1, 3 or 8 => 2, 4 or 9 or 11 => 4, 5 or 10 or 12 => 8, 16 or 17 or 18 => 8, _ => 1 } * n;
            byte[] value = size <= 4
                ? e.Slice(8, 4).ToArray()
                : await buffer.GetAsync(BinaryPrimitives.ReadUInt32LittleEndian(e[8..]), size, ct).ConfigureAwait(false);

            if (tag is TagPixelScale or TagTiepoint && type == 12)
            {
                var d = new double[n];
                for (int k = 0; k < n; k++) d[k] = BinaryPrimitives.ReadDoubleLittleEndian(value.AsSpan(k * 8));
                if (tag == TagPixelScale) scale = d; else tie = d;
                continue;
            }

            var arr = new long[n];
            for (int k = 0; k < n; k++)
            {
                arr[k] = type switch
                {
                    3 => BinaryPrimitives.ReadUInt16LittleEndian(value.AsSpan(k * 2)),
                    4 => BinaryPrimitives.ReadUInt32LittleEndian(value.AsSpan(k * 4)),
                    16 => (long)BinaryPrimitives.ReadUInt64LittleEndian(value.AsSpan(k * 8)),
                    1 or 2 => value[k],
                    _ => 0,
                };
            }
            tags[tag] = arr;

            if (tag == TagGeoKeys && arr.Length >= 4)
            {
                for (int k = 4; k + 3 < arr.Length; k += 4)
                {
                    // ProjectedCSTypeGeoKey (3072) or GeographicTypeGeoKey (2048), stored inline.
                    if ((arr[k] == 3072 || (arr[k] == 2048 && epsg is null)) && arr[k + 1] == 0) epsg = (int)arr[k + 3];
                }
            }
        }

        foreach (int required in new[] { TagWidth, TagHeight, TagBits })
        {
            if (!tags.ContainsKey(required)) throw new InvalidDataException($"TIFF tag {required} is missing in {reader.Source}.");
        }
        return new CogReader(reader, tags, epsg, scale, tie);
    }

    /// <summary>Map coordinate to (fractional) pixel column/row.</summary>
    public (double Col, double Row) ToPixel(double x, double y) => ((x - OriginX) / PixelSizeX, (OriginY - y) / PixelSizeY);

    /// <summary>
    /// Reads a window. Returns samples as ushort, interleaved by band: index = (row * w + col) * SamplesPerPixel + band.
    /// Pixels outside the image are 0 (the Sentinel-2 nodata value).
    /// </summary>
    public async Task<RasterWindow> ReadWindowAsync(int x0, int y0, int w, int h, CancellationToken ct = default)
    {
        if (w <= 0 || h <= 0) throw new ArgumentOutOfRangeException(nameof(w), "Window must not be empty.");
        if ((long)w * h > 25_000_000) throw new ArgumentOutOfRangeException(nameof(w), "Window too large.");
        var data = new ushort[w * h * SamplesPerPixel];

        int tx0 = Math.Max(0, x0 / TileWidth), ty0 = Math.Max(0, y0 / TileHeight);
        int tx1 = Math.Min(TilesAcross - 1, (x0 + w - 1) / TileWidth);
        int ty1 = Math.Min((Height + TileHeight - 1) / TileHeight - 1, (y0 + h - 1) / TileHeight);

        var jobs = new List<(int tx, int ty, Task<ushort[]> task)>();
        for (int ty = ty0; ty <= ty1; ty++)
        for (int tx = tx0; tx <= tx1; tx++)
        {
            if (x0 + w <= 0 || y0 + h <= 0 || x0 >= Width || y0 >= Height) continue;
            jobs.Add((tx, ty, GetTileAsync(tx, ty, ct)));
        }
        await Task.WhenAll(jobs.Select(j => j.task)).ConfigureAwait(false);

        int spp = SamplesPerPixel;
        foreach (var (tx, ty, task) in jobs)
        {
            var tile = task.Result;
            int baseX = tx * TileWidth, baseY = ty * TileHeight;
            int fromY = Math.Max(y0, baseY), toY = Math.Min(Math.Min(y0 + h, baseY + TileHeight), Height);
            int fromX = Math.Max(x0, baseX), toX = Math.Min(Math.Min(x0 + w, baseX + TileWidth), Width);
            for (int y = fromY; y < toY; y++)
            {
                int src = ((y - baseY) * TileWidth + (fromX - baseX)) * spp;
                int dst = ((y - y0) * w + (fromX - x0)) * spp;
                Array.Copy(tile, src, data, dst, (toX - fromX) * spp);
            }
        }
        return new RasterWindow(x0, y0, w, h, spp, data);
    }

    private Task<ushort[]> GetTileAsync(int tx, int ty, CancellationToken ct) =>
        _tiles.GetOrAdd(ty * TilesAcross + tx, idx => LoadTileAsync(idx, ct));

    private async Task<ushort[]> LoadTileAsync(int index, CancellationToken ct)
    {
        int samples = TileWidth * TileHeight * SamplesPerPixel;
        long offset = _tileOffsets[index];
        long count = _tileByteCounts[index];
        if (count == 0) return new ushort[samples]; // sparse tile: all nodata

        var raw = await _reader.ReadAsync(offset, (int)count, ct).ConfigureAwait(false);
        int bytesPerSample = BitsPerSample / 8;
        byte[] bytes;
        if (Compression == 1)
        {
            bytes = raw;
        }
        else if (Compression == 50000)
        {
            using var zstd = new ZstdSharp.Decompressor();
            bytes = zstd.Unwrap(raw).ToArray();
        }
        else
        {
            bytes = new byte[samples * bytesPerSample];
            using var z = new ZLibStream(new MemoryStream(raw), CompressionMode.Decompress);
            int read = 0;
            while (read < bytes.Length)
            {
                int n = z.Read(bytes, read, bytes.Length - read);
                if (n == 0) break;
                read += n;
            }
        }

        var result = new ushort[samples];
        if (bytesPerSample == 2)
        {
            for (int i = 0; i < samples && i * 2 + 1 < bytes.Length; i++) result[i] = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(i * 2));
        }
        else
        {
            for (int i = 0; i < samples && i < bytes.Length; i++) result[i] = bytes[i];
        }

        if (Predictor == 2)
        {
            int spp = SamplesPerPixel;
            int rowLen = TileWidth * spp;
            ushort mask = bytesPerSample == 2 ? ushort.MaxValue : (ushort)0xFF;
            for (int r = 0; r < TileHeight; r++)
            {
                int start = r * rowLen;
                for (int i = spp; i < rowLen; i++) result[start + i] = (ushort)((result[start + i] + result[start + i - spp]) & mask);
            }
        }
        return result;
    }

    /// <summary>Caches header bytes and fetches more when an IFD array lies beyond the first chunk.</summary>
    private sealed class HeaderBuffer(IRangeReader reader, byte[] first)
    {
        private byte[] _data = first;

        public async Task<byte[]> GetAsync(long offset, int length, CancellationToken ct)
        {
            if (offset + length <= _data.Length) return _data.AsSpan((int)offset, length).ToArray();
            if (offset + length <= 16 * 1024 * 1024 && offset <= _data.Length)
            {
                var more = await reader.ReadAsync(_data.Length, (int)(offset + length - _data.Length) + 64 * 1024, ct).ConfigureAwait(false);
                _data = [.. _data, .. more];
                if (offset + length <= _data.Length) return _data.AsSpan((int)offset, length).ToArray();
            }
            var direct = await reader.ReadAsync(offset, length, ct).ConfigureAwait(false);
            if (direct.Length < length) throw new InvalidDataException("Unexpected end of TIFF header.");
            return direct;
        }
    }
}

public sealed record RasterWindow(int X0, int Y0, int Width, int Height, int Samples, ushort[] Data)
{
    /// <summary>Sample at absolute pixel (col,row), or 0 when outside the window.</summary>
    public ushort At(int col, int row, int band = 0)
    {
        int x = col - X0, y = row - Y0;
        if ((uint)x >= (uint)Width || (uint)y >= (uint)Height) return 0;
        return Data[(y * Width + x) * Samples + band];
    }
}
