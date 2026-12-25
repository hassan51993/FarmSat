using FarmSat.Core;
namespace FarmSat.Core.Analysis;

/// <summary>Turns the numbers into a sentence a farmer can read, in Arabic and English.</summary>
public static class HealthSummaryBuilder
{
    private static readonly (string Ar, string En)[,] Regions =
    {
        { ("الشمال الغربي", "north-west"), ("الشمال", "north"), ("الشمال الشرقي", "north-east") },
        { ("الغرب", "west"), ("النص", "centre"), ("الشرق", "east") },
        { ("الجنوب الغربي", "south-west"), ("الجنوب", "south"), ("الجنوب الشرقي", "south-east") },
    };

    public static HealthSummary Build(float[] ndvi, OutputGrid grid, IReadOnlyList<ClassShare> classes, double validFraction)
    {
        var detailsAr = new List<string>();
        var detailsEn = new List<string>();
        double bare = classes.First(c => c.Key == "bare").Share;
        double weak = classes.First(c => c.Key == "weak").Share;
        double vegShare = 1 - bare;

        if (validFraction < 0.5)
        {
            detailsAr.Add($"السحاب أو التراب مغطي جزء كبير من الأرض في الصورة دي، والواضح منها {Pct.Of(validFraction)} بس، فالأرقام تقريبية.");
            detailsEn.Add($"Cloud or haze covers much of the field; only {Pct.Of(validFraction)} is clear, so the numbers are rough.");
        }

        if (vegShare < 0.10)
        {
            detailsAr.Add("مفيش زرع واضح يتشاف من القمر الصناعي بدقة 10 متر. لو الزرع لسه صغير أو متفرق، ممكن ميبانش.");
            detailsEn.Add("No vegetation is visible at 10 m resolution. Young or widely spaced plants may not show yet.");
            return new HealthSummary("bare",
                "الأرض أغلبها رمل أو تربة مكشوفة في الصورة دي.",
                "The field is mostly bare soil or sand in this image.",
                detailsAr, detailsEn);
        }

        var veg = ndvi.Where(v => !float.IsNaN(v) && v >= 0.15).Select(v => (double)v).ToList();
        double meanVeg = veg.Average();
        string status, headAr, headEn;
        if (meanVeg >= 0.5) { status = "good"; headAr = "حالة الزرع كويسة."; headEn = "Vegetation looks healthy."; }
        else if (meanVeg >= 0.3) { status = "moderate"; headAr = "حالة الزرع متوسطة."; headEn = "Vegetation is moderate."; }
        else { status = "weak"; headAr = "حالة الزرع ضعيفة."; headEn = "Vegetation is weak."; }

        detailsAr.Add($"الزرع مغطي حوالي {Pct.Of(vegShare)} من الأرض.");
        detailsEn.Add($"Vegetation covers about {Pct.Of(vegShare)} of the field.");
        if (weak >= 0.15)
        {
            detailsAr.Add($"حوالي {Pct.Of(weak)} من الأرض فيها زرع ضعيف.");
            detailsEn.Add($"About {Pct.Of(weak)} of the field has weak vegetation.");
        }

        var weakest = WeakestRegion(ndvi, grid);
        if (weakest is { } w)
        {
            detailsAr.Add($"أضعف حتة في {w.Ar} الأرض.");
            detailsEn.Add($"The weakest part is the {w.En} of the field.");
        }
        return new HealthSummary(status, headAr, headEn, detailsAr, detailsEn);
    }

    private static (string Ar, string En)? WeakestRegion(float[] ndvi, OutputGrid grid) =>
        WeakestCell(ndvi, grid.Width, grid.Height) is { } c ? Regions[c.Row, c.Col] : null;

    /// <summary>The 3x3 part of the field (row 0 = north, col 0 = west) whose mean NDVI is clearly below the field mean, if any.</summary>
    internal static (int Row, int Col)? WeakestCell(float[] ndvi, int width, int height)
    {
        var grid = new { Width = width, Height = height };
        var sum = new double[3, 3];
        var count = new int[3, 3];
        double total = 0; int totalCount = 0;
        for (int i = 0; i < ndvi.Length; i++)
        {
            if (float.IsNaN(ndvi[i])) continue;
            int x = i % grid.Width, y = i / grid.Width;
            int cx = Math.Min(2, x * 3 / grid.Width), cy = Math.Min(2, y * 3 / grid.Height);
            sum[cy, cx] += ndvi[i]; count[cy, cx]++;
            total += ndvi[i]; totalCount++;
        }
        if (totalCount == 0) return null;
        double mean = total / totalCount;
        int minCount = Math.Max(4, totalCount / 30);
        (int r, int c, double m)? lowest = null;
        for (int r = 0; r < 3; r++)
        for (int c = 0; c < 3; c++)
        {
            if (count[r, c] < minCount) continue;
            double m = sum[r, c] / count[r, c];
            if (lowest is null || m < lowest.Value.m) lowest = (r, c, m);
        }
        if (lowest is null || mean - lowest.Value.m < 0.08) return null;
        return (lowest.Value.r, lowest.Value.c);
    }
}
