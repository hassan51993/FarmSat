using FarmSat.Core.Geo;

namespace FarmSat.Core.Analysis;

/// <summary>One field of a batch: its result, or why it has none (no clear image, too small, network).</summary>
public sealed record FieldOutcome(int Rank, Field Field, AnalysisResult? Result, string? Error);

public sealed record MultiFieldResult(
    IReadOnlyList<FieldOutcome> Fields,
    double TotalAreaHectares,
    int NeedAttention,
    string HeadlineAr,
    string HeadlineEn);

/// <summary>
/// Several fields at once, ranked so the one that needs a look comes first: weak, then moderate, then healthy,
/// lowest NDVI first within each; bare fields (nothing planted yet) and fields with no result come last.
/// </summary>
public static class MultiField
{
    public const int MaxFields = 50;

    public static async Task<MultiFieldResult> RunAsync(FieldAnalyzer analyzer, IReadOnlyList<Field> fields,
        AnalysisOptions? options = null, int parallelism = 4, CancellationToken ct = default)
    {
        if (fields.Count == 0) throw new ArgumentException("No fields given.");
        if (fields.Count > MaxFields) throw new ArgumentException($"{fields.Count} fields; the limit is {MaxFields} at a time.");
        options ??= new AnalysisOptions();
        var results = new (AnalysisResult? R, string? E)[fields.Count];
        await Parallel.ForEachAsync(Enumerable.Range(0, fields.Count),
            new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, parallelism), CancellationToken = ct },
            async (i, token) =>
            {
                try { results[i] = (await analyzer.AnalyzeAsync(fields[i], options, token).ConfigureAwait(false), null); }
                catch (Exception e) when (e is NoImageFoundException or ArgumentException or HttpRequestException or IOException or InvalidDataException)
                {
                    results[i] = (null, e.Message);
                }
            }).ConfigureAwait(false);
        return Rank(fields, results);
    }

    public static MultiFieldResult Rank(IReadOnlyList<Field> fields, IReadOnlyList<(AnalysisResult? R, string? E)> results)
    {
        var order = Enumerable.Range(0, fields.Count)
            .OrderBy(i => Bucket(results[i].R))
            .ThenBy(i => results[i].R?.Ndvi.Mean ?? 0)
            .ThenBy(i => fields[i].Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var ranked = order.Select((i, k) => new FieldOutcome(k + 1, fields[i], results[i].R, results[i].E)).ToList();
        int attention = ranked.Count(f => f.Result?.Summary.Status is "weak" or "moderate");
        double area = Math.Round(fields.Sum(f => f.AreaHectares()), 1);
        int ok = ranked.Count(f => f.Result is not null);
        var first = ranked[0];

        string ar, en;
        if (ok == 0) { ar = "مفيش أي أرض لقيناها لها صورة واضحة."; en = "No field has a clear image."; }
        else if (attention == 0)
        {
            int bare = ranked.Count(f => f.Result?.Summary.Status == "bare");
            int good = ok - bare;
            string of = ok < fields.Count ? $" ({ok} of {fields.Count} have an image)" : "";
            string ofAr = ok < fields.Count ? $" ({ok} من {fields.Count} لقينالهم صورة)" : "";
            (ar, en) = (good, bare) switch
            {
                (_, 0) => ($"كل الأراضي حالتها كويسة{ofAr}.", $"All {good} fields look healthy{of}."),
                (0, _) => ($"كل الأراضي لسه مش مزروعة{ofAr}.", $"None of the fields is planted yet{of}."),
                _ => ($"{good} أرض حالتهم كويسة، و{bare} لسه مش مزروعين{ofAr}.", $"{good} fields look healthy and {bare} are not planted yet{of}."),
            };
        }
        else
        {
            ar = $"{attention} من {fields.Count} أرض محتاجين تبص عليهم، وأولهم \"{first.Field.Name}\".";
            en = $"{attention} of {fields.Count} fields need a look, starting with \"{first.Field.Name}\".";
        }
        return new MultiFieldResult(ranked, area, attention, ar, en);
    }

    private static int Bucket(AnalysisResult? r) => r?.Summary.Status switch
    {
        "weak" => 0,
        "moderate" => 1,
        "good" => 2,
        "bare" => 3,
        _ => 4,
    };
}
