using System.Collections.Concurrent;
using System.Net.Http.Headers;

namespace FarmSat.Core.Raster;

/// <summary>Reads byte ranges from a file, so a COG can be read without downloading all of it.</summary>
public interface IRangeReader
{
    string Source { get; }
    Task<byte[]> ReadAsync(long offset, int length, CancellationToken ct = default);
}

public sealed class HttpRangeReader(HttpClient http, string url) : IRangeReader
{
    public string Source => url;

    public async Task<byte[]> ReadAsync(long offset, int length, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Range = new RangeHeaderValue(offset, offset + length - 1);
        using var resp = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();
        var bytes = await resp.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
        if (resp.StatusCode == System.Net.HttpStatusCode.OK && bytes.Length > length)
        {
            // Server ignored the Range header and sent the whole file.
            return bytes.AsSpan((int)offset, Math.Min(length, bytes.Length - (int)offset)).ToArray();
        }
        return bytes;
    }
}

public sealed class FileRangeReader(string path) : IRangeReader
{
    public string Source => path;

    public async Task<byte[]> ReadAsync(long offset, int length, CancellationToken ct = default)
    {
        await using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true);
        if (offset >= fs.Length) return [];
        fs.Seek(offset, SeekOrigin.Begin);
        var buf = new byte[Math.Min(length, fs.Length - offset)];
        int read = 0;
        while (read < buf.Length)
        {
            int n = await fs.ReadAsync(buf.AsMemory(read), ct).ConfigureAwait(false);
            if (n == 0) break;
            read += n;
        }
        return buf;
    }
}

public sealed class MemoryRangeReader(string name, byte[] data) : IRangeReader
{
    public string Source => name;

    public Task<byte[]> ReadAsync(long offset, int length, CancellationToken ct = default)
    {
        if (offset >= data.Length) return Task.FromResult(Array.Empty<byte>());
        int n = (int)Math.Min(length, data.Length - offset);
        return Task.FromResult(data.AsSpan((int)offset, n).ToArray());
    }
}

/// <summary>Turns an asset href into a range reader: https://, a local path, or memory://name.</summary>
public sealed class RangeReaderFactory(HttpClient http)
{
    private readonly ConcurrentDictionary<string, byte[]> _memory = new();

    public void RegisterMemory(string key, byte[] data) => _memory[key] = data;

    public IRangeReader Create(string href)
    {
        if (href.StartsWith("memory://", StringComparison.Ordinal))
        {
            return _memory.TryGetValue(href, out var data)
                ? new MemoryRangeReader(href, data)
                : throw new FileNotFoundException($"No in-memory raster named {href}.");
        }
        if (href.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || href.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
        {
            return new HttpRangeReader(http, href);
        }
        if (href.StartsWith("s3://", StringComparison.OrdinalIgnoreCase))
        {
            throw new NotSupportedException($"{href} needs AWS credentials (requester pays). FarmSat only reads public https assets.");
        }
        return new FileRangeReader(href.StartsWith("file://", StringComparison.Ordinal) ? new Uri(href).LocalPath : href);
    }
}
