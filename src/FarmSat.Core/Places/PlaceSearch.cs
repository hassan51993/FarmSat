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
        // People write the same Arabic name in more than one way (بنى سويف or بني سويف), so when the name as typed
        // finds nothing, the usual other spellings are tried in turn.
        foreach (string q in Spellings(query))
        {
            string url = $"{baseUrl}?name={Uri.EscapeDataString(q)}&count=8&language={(lang == "ar" ? "ar" : "en")}&format=json";
            using var resp = await http.GetAsync(url, ct);
            resp.EnsureSuccessStatusCode();
            var found = Parse(await resp.Content.ReadAsStringAsync(ct));
            if (found.Count > 0) return found;
        }
        return [];
    }

    private static readonly string[] GenericWords = ["مدينة", "قرية", "مركز", "محافظة", "عزبة", "نجع"];

    /// <summary>The name as typed first, then its usual other Arabic spellings, without repeats.</summary>
    public static IReadOnlyList<string> Spellings(string query)
    {
        var all = new List<string> { query };
        if (!query.Any(c => c is >= '\u0600' and <= '\u06FF')) return all;
        string[] words = query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        static string EndYa(string w, char from, char to) => w.Length > 1 && w[^1] == from ? w[..^1] + to : w;
        all.Add(string.Join(' ', words.Select(w => EndYa(w, 'ى', 'ي'))));
        all.Add(string.Join(' ', words.Select(w => EndYa(w, 'ي', 'ى'))));
        all.Add(query.Replace('أ', 'ا').Replace('إ', 'ا').Replace('آ', 'ا'));
        var rest = words.SkipWhile(w => GenericWords.Contains(w)).ToArray();
        if (rest.Length > 0 && rest.Length < words.Length) all.Add(string.Join(' ', rest));
        return all.Distinct().ToList();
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
        new("الخطاطبة البلد", "محافظة المنوفية", "مصر", 30.37538, 30.83957, "PPL"),
    ];

    public Task<IReadOnlyList<Place>> SearchAsync(string query, string lang, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<Place>>(All.Where(p => p.Name.Contains(query.Trim(), StringComparison.OrdinalIgnoreCase)).ToList());
}
