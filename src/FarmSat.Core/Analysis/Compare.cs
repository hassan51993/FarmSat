using FarmSat.Core.Imaging;

namespace FarmSat.Core.Analysis;

public sealed record ChangeStats(
    double MeanChange,
    /// <summary>Share of the field whose NDVI rose by more than the threshold.</summary>
    double ImprovedShare,
    /// <summary>Share of the field whose NDVI fell by more than the threshold.</summary>
    double DeclinedShare,
    double Threshold,
    /// <summary>Share of the clear field that is clear in both images.</summary>
    double ValidFraction);

public sealed record CompareResult(
    AnalysisResult Before,
    AnalysisResult After,
    ChangeStats Change,
    byte[] ChangePng,
    float[] ChangeGrid,
    string HeadlineAr,
    string HeadlineEn,
    IReadOnlyList<string> Warnings);

/// <summary>
/// Two dates side by side: the clearest image near each date, and the NDVI change between them on the same grid.
/// Loss is red-orange and gain is blue (a colour-blind-safe pair), with no change in near white.
/// </summary>
public static class Compare
{
    public static readonly Ramp ChangeRamp = new(
    [
        (-0.40, 178, 24, 43),
        (-0.15, 239, 138, 98),
        (-0.05, 247, 247, 247),
        (0.05, 247, 247, 247),
        (0.15, 103, 169, 207),
        (0.40, 33, 102, 172),
    ]);

    public static async Task<CompareResult> RunAsync(FieldAnalyzer analyzer, Geo.Field field, DateOnly before, DateOnly after,
        AnalysisOptions? options = null, double threshold = 0.10, CancellationToken ct = default)
    {
        if (after < before) (before, after) = (after, before);
        options ??= new AnalysisOptions();
        var a = await analyzer.AnalyzeAsync(field, options with { Target = before }, ct).ConfigureAwait(false);
        var b = await analyzer.AnalyzeAsync(field, options with { Target = after }, ct).ConfigureAwait(false);
        return Build(a, b, threshold);
    }

    public static CompareResult Build(AnalysisResult a, AnalysisResult b, double threshold = 0.10)
    {
        if (a.ImageWidth != b.ImageWidth || a.ImageHeight != b.ImageHeight)
            throw new ArgumentException("The two results are not on the same grid.");
        var warnings = new List<string>();
        if (a.Scene.Id == b.Scene.Id) warnings.Add("Both dates found the same image; pick dates further apart.");

        int n = a.NdviGrid.Length, valid = 0, up = 0, down = 0, clearA = 0, clearB = 0;
        double sum = 0;
        var change = new float[n];
        var rgba = new byte[n * 4];
        for (int i = 0; i < n; i++)
        {
            float va = a.NdviGrid[i], vb = b.NdviGrid[i];
            if (!float.IsNaN(va)) clearA++;
            if (!float.IsNaN(vb)) clearB++;
            change[i] = float.NaN;
            if (float.IsNaN(va) || float.IsNaN(vb)) continue; // outside the field, or cloud in either image
            float d = vb - va;
            change[i] = d;
            valid++;
            sum += d;
            if (d > threshold) up++;
            else if (d < -threshold) down++;
            var (r, g, bl) = ChangeRamp.For(d);
            rgba[i * 4] = r; rgba[i * 4 + 1] = g; rgba[i * 4 + 2] = bl; rgba[i * 4 + 3] = 255;
        }
        if (valid == 0) throw new NoImageFoundException("The two images have no clear pixels over the field in common.");
        double common = (double)valid / Math.Max(clearA, clearB);
        if (common < 0.8) warnings.Add($"Only {Pct.Of(common)} of the field is clear in both images.");

        var stats = new ChangeStats(Math.Round(sum / valid, 3), Math.Round((double)up / valid, 3), Math.Round((double)down / valid, 3),
            threshold, Math.Round(common, 3));
        var (ar, en) = Headline(stats, a.Scene.Datetime, b.Scene.Datetime);
        return new CompareResult(a, b, stats, PngWriter.WriteRgba(rgba, a.ImageWidth, a.ImageHeight), change, ar, en, warnings);
    }

    private static (string Ar, string En) Headline(ChangeStats s, DateTimeOffset a, DateTimeOffset b)
    {
        string da = a.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), db = b.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        string up = Pct.Of(s.ImprovedShare), down = Pct.Of(s.DeclinedShare);
        if (s.ImprovedShare < 0.05 && s.DeclinedShare < 0.05)
            return ($"الأرض تقريبًا زي ما هي بين {da} و{db}.", $"The field barely changed between {da} and {db}.");
        return s.ImprovedShare >= s.DeclinedShare
            ? ($"الزرع اتحسن في {up} من الأرض بين {da} و{db}، وقلّ في {down}.", $"Vegetation grew on {up} of the field between {da} and {db}, and fell on {down}.")
            : ($"الزرع قلّ في {down} من الأرض بين {da} و{db}، واتحسن في {up}. شوف الأجزاء الحمرا على الخريطة.",
               $"Vegetation fell on {down} of the field between {da} and {db}, and grew on {up}. See the red parts on the map.");
    }
}
