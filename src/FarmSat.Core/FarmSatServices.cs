using System.Net;
using FarmSat.Core.Analysis;
using FarmSat.Core.Raster;
using FarmSat.Core.Sources;

namespace FarmSat.Core;

/// <summary>Wires the HTTP client, readers and image source together for the CLI and the API.</summary>
public static class FarmSatServices
{
    public static HttpClient CreateHttpClient()
    {
        var handler = new SocketsHttpHandler
        {
            AutomaticDecompression = DecompressionMethods.All,
            MaxConnectionsPerServer = 8,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        };
        var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(60) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("FarmSat/0.1 (+open source; satellite crop health)");
        return http;
    }

    /// <param name="sourceName">auto (Earth Search, then the AWS bucket), earth-search, aws-bucket or demo.</param>
    public static IImageSource CreateSource(string sourceName, HttpClient http, RangeReaderFactory readers) => sourceName.ToLowerInvariant() switch
    {
        "auto" => new FallbackImageSource(new EarthSearchSource(http), new SentinelCogsBucketSource(http)),
        "earth-search" => new EarthSearchSource(http),
        "aws-bucket" or "bucket" => new SentinelCogsBucketSource(http),
        "demo" => new DemoImageSource(readers),
        _ => throw new ArgumentException($"Unknown source '{sourceName}'. Use auto, earth-search, aws-bucket or demo."),
    };

    public static FieldAnalyzer CreateAnalyzer(string sourceName, HttpClient http)
    {
        var readers = new RangeReaderFactory(http);
        return new FieldAnalyzer(CreateSource(sourceName, http, readers), readers);
    }
}
