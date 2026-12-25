using FarmSat.Core.Imaging;

namespace FarmSat.Core.Analysis;

public sealed record Zone(int Id, string Key, string LabelAr, string LabelEn, double Share, double AreaHectares, double Feddans, double? MeanNdvi, string Color);

/// <summary>
/// The field split into three management zones (weak, middle, strong) by NDVI compared with the rest of the same
/// field (three natural groups of its NDVI values), smoothed so each zone is a few connected patches rather than single pixels. For giving more care where the
/// crop is weaker, or for variable-rate tools. <see cref="Ids"/> holds 0 (no data), 1 (weak), 2 (middle), 3 (strong).
/// </summary>
public sealed record ZonesResult(
    byte[] Ids,
    int Width,
    int Height,
    byte[] Png,
    IReadOnlyList<Zone> Zones,
    bool Uniform,
    double? LowThreshold,
    double? HighThreshold,
    IReadOnlyList<string> LinesAr,
    IReadOnlyList<string> LinesEn);

public static class ManagementZones
{
    public const double FeddansPerHectare = 10_000 / 4_200.0;
    /// <summary>When the middle 80% of the field's NDVI spans less than this, the field counts as even.</summary>
    public const double UniformSpread = 0.12;

    private static readonly (string Key, string Ar, string En, string Color, byte R, byte G, byte B)[] Kinds =
    [
        ("weak", "الحتة الضعيفة", "Weak zone", "#d73027", 0xd7, 0x30, 0x27),
        ("middle", "الحتة المتوسطة", "Middle zone", "#fee08b", 0xfe, 0xe0, 0x8b),
        ("strong", "الحتة القوية", "Strong zone", "#1a9850", 0x1a, 0x98, 0x50),
    ];

    public static ZonesResult Build(AnalysisResult r)
    {
        int w = r.ImageWidth, h = r.ImageHeight;
        var ndvi = r.NdviGrid;
        var valid = ndvi.Where(v => !float.IsNaN(v)).OrderBy(v => v).ToArray();
        var ids = new byte[w * h];
        if (valid.Length == 0)
            return new ZonesResult(ids, w, h, Render(ids, w, h), [], true, null, null,
                ["مفيش جزء واضح من الأرض في الصورة عشان نقسمه."], ["No clear part of the field in this image to split."]);

        double Q(double p) => valid[(int)Math.Clamp(Math.Round(p * (valid.Length - 1)), 0, valid.Length - 1)];
        // Three natural groups of NDVI (1-D k-means, started at the sixths), split halfway between their centres.
        double c1 = Q(1 / 6.0), c2 = Q(0.5), c3 = Q(5 / 6.0);
        for (int it = 0; it < 12; it++)
        {
            double b1 = (c1 + c2) / 2, b2 = (c2 + c3) / 2;
            double s1 = 0, s2 = 0, s3 = 0; int n1 = 0, n2 = 0, n3 = 0;
            foreach (var v in valid)
            {
                if (v < b1) { s1 += v; n1++; } else if (v < b2) { s2 += v; n2++; } else { s3 += v; n3++; }
            }
            double d1 = n1 > 0 ? s1 / n1 : c1, d2 = n2 > 0 ? s2 / n2 : c2, d3 = n3 > 0 ? s3 / n3 : c3;
            if (Math.Abs(d1 - c1) + Math.Abs(d2 - c2) + Math.Abs(d3 - c3) < 1e-6) break;
            (c1, c2, c3) = (d1, d2, d3);
        }
        double low = (c1 + c2) / 2, high = (c2 + c3) / 2;
        bool uniform = Q(0.9) - Q(0.1) < UniformSpread;

        for (int i = 0; i < ids.Length; i++)
        {
            float v = ndvi[i];
            ids[i] = float.IsNaN(v) ? (byte)0 : v < low ? (byte)1 : v < high ? (byte)2 : (byte)3;
        }
        for (int pass = 0; pass < 2; pass++) ids = Majority(ids, w, h);

        int total = ids.Count(b => b != 0);
        var zones = new List<Zone>();
        for (int z = 1; z <= 3; z++)
        {
            int count = 0; double sum = 0;
            for (int i = 0; i < ids.Length; i++)
                if (ids[i] == z) { count++; sum += ndvi[i]; }
            double share = total == 0 ? 0 : (double)count / total;
            double ha = r.AreaHectares * r.ValidFraction * share;
            var k = Kinds[z - 1];
            zones.Add(new Zone(z, k.Key, k.Ar, k.En, Math.Round(share, 3), Math.Round(ha, 2), Math.Round(ha * FeddansPerHectare, 1),
                count == 0 ? null : Math.Round(sum / count, 3), k.Color));
        }

        var ar = new List<string>();
        var en = new List<string>();
        if (uniform)
        {
            ar.Add("الأرض متساوية تقريبًا: مفيش فرق كبير بين أجزائها، فعاملها كلها زي بعض.");
            en.Add("The field is fairly even: no big difference between its parts, so treat it as one.");
        }
        else
        {
            var weak = zones[0];
            var spot = Centroid(ids, w, h, 1) is { } c ? PlainVerdictBuilder.Spots[c.Row, c.Col] : (Ar: "الأرض", En: "field");
            ar.Add($"قسمنا الأرض 3 حتت حسب قوة الزرع. الحتة الضعيفة حوالي {weak.Feddans:0.#} فدان ({Pct.Of(weak.Share)}) وأغلبها في {spot.Ar}.");
            en.Add($"The field splits into 3 zones by crop strength. The weak zone is about {weak.AreaHectares:0.#} ha ({Pct.Of(weak.Share)}), mostly in the {spot.En}.");
            ar.Add("ممكن تدي الحتة الضعيفة اهتمام زيادة في الري والسماد، بعد ما تنزل تشوف سببها إيه.");
            en.Add("You could give the weak zone more water or fertiliser, after you have looked at why it is weak.");
        }
        return new ZonesResult(ids, w, h, Render(ids, w, h), zones, uniform, Math.Round(low, 3), Math.Round(high, 3), ar, en);
    }

    /// <summary>Each pixel takes the most common zone among itself and its 8 neighbours; ties keep the pixel's own zone.</summary>
    private static byte[] Majority(byte[] ids, int w, int h)
    {
        var o = new byte[ids.Length];
        Span<int> n = stackalloc int[4];
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            int i = y * w + x;
            if (ids[i] == 0) continue;
            n.Clear();
            for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int xx = x + dx, yy = y + dy;
                if (xx < 0 || yy < 0 || xx >= w || yy >= h) continue;
                n[ids[yy * w + xx]]++;
            }
            byte best = ids[i];
            for (byte z = 1; z <= 3; z++) if (n[z] > n[best]) best = z;
            o[i] = best;
        }
        return o;
    }

    private static (int Row, int Col)? Centroid(byte[] ids, int w, int h, byte zone)
    {
        double sx = 0, sy = 0; int c = 0;
        for (int i = 0; i < ids.Length; i++)
            if (ids[i] == zone) { sx += i % w; sy += i / w; c++; }
        if (c == 0) return null;
        return (Math.Min(2, (int)(sy / c * 3 / h)), Math.Min(2, (int)(sx / c * 3 / w)));
    }

    private static byte[] Render(byte[] ids, int w, int h)
    {
        var rgba = new byte[w * h * 4];
        for (int i = 0; i < ids.Length; i++)
        {
            if (ids[i] == 0) continue;
            var k = Kinds[ids[i] - 1];
            rgba[i * 4] = k.R; rgba[i * 4 + 1] = k.G; rgba[i * 4 + 2] = k.B; rgba[i * 4 + 3] = 255;
        }
        return PngWriter.WriteRgba(rgba, w, h);
    }
}
