using System.Globalization;
using System.Text.Json;

namespace FarmSat.Core.Places;

public sealed record Place(string Name, string? Region, string? Country, double Lat, double Lon, string? Kind);

public interface IPlaceSearch
{
    Task<IReadOnlyList<Place>> SearchAsync(string query, string lang, CancellationToken ct = default);
}

/// <summary>Finds a town or village by name with the free Open-Meteo geocoding API (GeoNames data, no account or key).</summary>
public sealed class OpenMeteoPlaceSearch(HttpClient http, string baseUrl = "https://geocoding-api.open-meteo.com/v1/search") : IPlaceSearch
{
    public const string Attribution = "Place names from GeoNames via Open-Meteo (CC BY 4.0)";

    public async Task<IReadOnlyList<Place>> SearchAsync(string query, string lang, CancellationToken ct = default)
    {
        query = query.Trim();
        if (query.Length < 2) return [];
        string url = $"{baseUrl}?name={Uri.EscapeDataString(query)}&count=8&language={(lang == "ar" ? "ar" : "en")}&format=json";
        using var resp = await http.GetAsync(url, ct);
        resp.EnsureSuccessStatusCode();
        return Parse(await resp.Content.ReadAsStringAsync(ct));
    }

    public static IReadOnlyList<Place> Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("results", out var results) || results.ValueKind != JsonValueKind.Array) return [];
        static string? S(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        return results.EnumerateArray()
            .Where(e => e.TryGetProperty("latitude", out _) && e.TryGetProperty("longitude", out _))
            .Select(e => new Place(S(e, "name") ?? "?", S(e, "admin1"), S(e, "country"),
                Math.Round(e.GetProperty("latitude").GetDouble(), 5), Math.Round(e.GetProperty("longitude").GetDouble(), 5), S(e, "feature_code")))
            .ToList();
    }
}

/// <summary>A few public places for the offline demo and tests.</summary>
public sealed class DemoPlaceSearch : IPlaceSearch
{
    private static readonly Place[] All =
    [
        new("Wadi El Natrun", "Beheira", "Egypt", 30.4167, 30.3333, "PPL"),
        new("وادي النطرون", "البحيرة", "مصر", 30.4167, 30.3333, "PPL"),
        new("Sadat City", "Monufia", "Egypt", 30.3667, 30.5167, "PPL"),
    ];

    public Task<IReadOnlyList<Place>> SearchAsync(string query, string lang, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<Place>>(All.Where(p => p.Name.Contains(query.Trim(), StringComparison.OrdinalIgnoreCase)).ToList());
}
