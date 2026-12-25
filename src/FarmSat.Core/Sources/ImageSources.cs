using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using System.Xml.Linq;
using FarmSat.Core.Geo;
using FarmSat.Core.Stac;

namespace FarmSat.Core.Sources;

/// <summary>Finds Sentinel-2 L2A scenes over a field. Every source here works without an account or key.</summary>
public interface IImageSource
{
    string Name { get; }
    Task<IReadOnlyList<StacItem>> SearchAsync(Field field, DateOnly from, DateOnly to, CancellationToken ct = default);

    /// <summary>The same search, asking for up to <paramref name="maxResults"/> scenes. Sources that cap their results honour it.</summary>
    Task<IReadOnlyList<StacItem>> SearchAsync(Field field, DateOnly from, DateOnly to, int maxResults, CancellationToken ct = default) =>
        SearchAsync(field, from, to, ct);
}

/// <summary>Element 84 Earth Search STAC API (public, no account).</summary>
public sealed class EarthSearchSource(HttpClient http, string baseUrl = EarthSearchSource.DefaultUrl) : IImageSource
{
    public const string DefaultUrl = "https://earth-search.aws.element84.com/v1";
    public string Name => "earth-search";

    public Task<IReadOnlyList<StacItem>> SearchAsync(Field field, DateOnly from, DateOnly to, CancellationToken ct = default) =>
        SearchAsync(field, from, to, 50, ct);

    public async Task<IReadOnlyList<StacItem>> SearchAsync(Field field, DateOnly from, DateOnly to, int maxResults, CancellationToken ct = default)
    {
        var body = new
        {
            collections = new[] { "sentinel-2-l2a" },
            intersects = field.ToGeoJsonGeometry(),
            datetime = $"{from:yyyy-MM-dd}T00:00:00Z/{to:yyyy-MM-dd}T23:59:59Z",
            limit = Math.Clamp(maxResults, 1, 250),
            sortby = new[] { new { field = "properties.datetime", direction = "desc" } },
        };
        using var resp = await http.PostAsJsonAsync($"{baseUrl.TrimEnd('/')}/search", body, ct).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();
        await using var stream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct).ConfigureAwait(false);
        return StacItemParser.ParseFeatureCollection(doc.RootElement)
            .Where(i => i.Bounds.Intersects(field.Bounds))
            .OrderByDescending(i => i.Datetime)
            .ToList();
    }
}

/// <summary>
/// Reads the public AWS bucket that Earth Search indexes (sentinel-cogs), by MGRS tile and month.
/// Slower than the STAC API, but it keeps working when the API is down or blocked.
/// </summary>
public sealed class SentinelCogsBucketSource(HttpClient http, string bucketUrl = SentinelCogsBucketSource.DefaultUrl, int maxScenes = 16) : IImageSource
{
    public const string DefaultUrl = "https://sentinel-cogs.s3.us-west-2.amazonaws.com";
    private const string Root = "sentinel-s2-l2a-cogs";
    public string Name => "aws-bucket";

    public Task<IReadOnlyList<StacItem>> SearchAsync(Field field, DateOnly from, DateOnly to, CancellationToken ct = default) =>
        SearchAsync(field, from, to, maxScenes, ct);

    public async Task<IReadOnlyList<StacItem>> SearchAsync(Field field, DateOnly from, DateOnly to, int maxResults, CancellationToken ct = default)
    {
        var b = field.Bounds;
        var tiles = new[]
        {
            field.Center, new GeoPoint(b.MinLon, b.MinLat), new GeoPoint(b.MaxLon, b.MaxLat),
            new GeoPoint(b.MinLon, b.MaxLat), new GeoPoint(b.MaxLon, b.MinLat),
        }.Select(Mgrs.TileFor).Distinct().ToList();

        var scenes = new List<(DateOnly date, string prefix, string name)>();
        foreach (var tile in tiles)
        {
            for (var month = new DateOnly(to.Year, to.Month, 1); month >= new DateOnly(from.Year, from.Month, 1); month = month.AddMonths(-1))
            {
                string prefix = $"{Root}/{tile.Zone}/{tile.Band}/{tile.Square}/{month.Year}/{month.Month}/";
                foreach (var scenePrefix in await ListPrefixesAsync(prefix, ct).ConfigureAwait(false))
                {
                    string name = scenePrefix.TrimEnd('/').Split('/')[^1];
                    var parts = name.Split('_');
                    if (parts.Length < 3 || !DateOnly.TryParseExact(parts[2], "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) continue;
                    if (date < from || date > to) continue;
                    scenes.Add((date, scenePrefix, name));
                }
            }
        }

        var newest = scenes.OrderByDescending(s => s.date).Take(Math.Max(1, maxResults)).ToList();
        var items = await Task.WhenAll(newest.Select(async s =>
        {
            try
            {
                var json = await http.GetStringAsync($"{bucketUrl}/{s.prefix}{s.name}.json", ct).ConfigureAwait(false);
                return StacItemParser.Parse(json);
            }
            catch (Exception e) when (e is HttpRequestException or JsonException or FormatException or KeyNotFoundException)
            {
                return null;
            }
        })).ConfigureAwait(false);

        return items.OfType<StacItem>()
            .Where(i => i.Bounds.Intersects(field.Bounds))
            .OrderByDescending(i => i.Datetime)
            .ToList();
    }

    private async Task<List<string>> ListPrefixesAsync(string prefix, CancellationToken ct)
    {
        string url = $"{bucketUrl}/?list-type=2&delimiter=/&prefix={Uri.EscapeDataString(prefix)}";
        var xml = await http.GetStringAsync(url, ct).ConfigureAwait(false);
        return ParseCommonPrefixes(xml);
    }

    public static List<string> ParseCommonPrefixes(string xml)
    {
        var doc = XDocument.Parse(xml);
        return doc.Descendants().Where(e => e.Name.LocalName == "CommonPrefixes")
            .SelectMany(e => e.Elements().Where(x => x.Name.LocalName == "Prefix"))
            .Select(e => e.Value)
            .ToList();
    }
}

/// <summary>Tries each source in order and uses the first one that answers.</summary>
public sealed class FallbackImageSource(params IImageSource[] sources) : IImageSource
{
    public string Name => string.Join("+", sources.Select(s => s.Name));
    public string? LastUsed { get; private set; }
    public List<string> Errors { get; } = [];

    public Task<IReadOnlyList<StacItem>> SearchAsync(Field field, DateOnly from, DateOnly to, CancellationToken ct = default) =>
        SearchAsync(field, from, to, null, ct);

    public Task<IReadOnlyList<StacItem>> SearchAsync(Field field, DateOnly from, DateOnly to, int maxResults, CancellationToken ct = default) =>
        SearchAsync(field, from, to, (int?)maxResults, ct);

    private async Task<IReadOnlyList<StacItem>> SearchAsync(Field field, DateOnly from, DateOnly to, int? maxResults, CancellationToken ct)
    {
        Exception? last = null;
        foreach (var s in sources)
        {
            try
            {
                var result = maxResults is { } max
                    ? await s.SearchAsync(field, from, to, max, ct).ConfigureAwait(false)
                    : await s.SearchAsync(field, from, to, ct).ConfigureAwait(false);
                LastUsed = s.Name;
                return result;
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException && !ct.IsCancellationRequested)
            {
                Errors.Add($"{s.Name}: {e.Message}");
                last = e;
            }
        }
        throw new HttpRequestException("No image source could be reached. " + string.Join(" | ", Errors), last);
    }
}
