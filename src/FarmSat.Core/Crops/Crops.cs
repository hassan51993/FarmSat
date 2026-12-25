using System.Globalization;

namespace FarmSat.Core.Crops;

/// <summary>A named part of a crop's season, with an optional note for that time (most often: it is sensitive to thirst).</summary>
/// <param name="From">First day of the phase: days since planting for a field crop, or month (1-12) for a tree crop.</param>
/// <param name="To">Day after the phase ends (field crop), or last month of the phase (tree crop, may wrap past December).</param>
public sealed record CropPhase(string Key, string NameAr, string NameEn, int From, int To, string? NoteAr = null, string? NoteEn = null);

/// <summary>
/// One crop: its FAO-56 crop coefficients and stage lengths (for water), and a rough guide of the NDVI a healthy field
/// shows through the season (for the verdict and the expected curve).
/// </summary>
/// <remarks>
/// Kc and stage lengths are from FAO Irrigation and Drainage Paper 56 (Allen, Pereira, Raes and Smith, 1998), Tables 11 and 12,
/// with the row closest to Egyptian conditions named in <see cref="Source"/>. The NDVI ranges are NOT from FAO: they are a rough
/// guide written for this tool from the usual look of these crops in Sentinel-2 images. They change with variety, plant density,
/// soil and, for orchards, the share of ground the trees cover. Treat them as approximate.
/// </remarks>
public sealed record Crop(
    string Key,
    string NameAr,
    string NameEn,
    bool Perennial,
    /// <summary>FAO-56 Kc at the initial stage, mid-season and end of season.</summary>
    double KcIni,
    double KcMid,
    double KcEnd,
    /// <summary>Field crops: FAO-56 lengths in days of the initial, development, mid-season and late-season stages.</summary>
    int[] Lengths,
    /// <summary>Field crops: NDVI range of a healthy field at the end of each of the four stages. Tree crops: by month, Jan..Dec.</summary>
    (double Low, double High)[] Ndvi,
    IReadOnlyList<CropPhase> Phases,
    string Source,
    string? NoteAr = null,
    string? NoteEn = null)
{
    public int SeasonDays => Lengths.Sum();
}

/// <summary>What the user told us about the field: which crop, and when it was planted (field crops only).</summary>
public sealed record CropPlan(Crop Crop, DateOnly? Planted);

/// <summary>Where a crop stands on a given day.</summary>
public sealed record CropDay(
    DateOnly Date,
    /// <summary>Days since planting (field crops); null for tree crops.</summary>
    int? AgeDays,
    CropPhase? Phase,
    /// <summary>FAO-56 stage for field crops: initial, development, mid, late, over or before; "season" for tree crops.</summary>
    string Stage,
    double Kc,
    double NdviLow,
    double NdviHigh)
{
    public double NdviMid => (NdviLow + NdviHigh) / 2;
}

public static class CropCatalog
{
    // Healthy-field NDVI at planting, before the crop shows: mostly soil.
    private static readonly (double, double) Sown = (0.10, 0.25);

    public static readonly IReadOnlyList<Crop> All =
    [
        new("wheat", "قمح", "Wheat", false, 0.3, 1.15, 0.30, [20, 50, 60, 30],
            [(0.15, 0.35), (0.55, 0.85), (0.55, 0.88), (0.22, 0.45)],
            [
                new("establishment", "الإنبات", "establishment", 0, 20),
                new("tillering", "التفريع", "tillering", 20, 60, "التفريع محتاج ري منتظم وسماد آزوتي في ميعاده.", "Tillering needs regular water and nitrogen on time."),
                new("stem", "طرد الساق", "stem elongation", 60, 90),
                new("heading", "طرد السنابل والتزهير", "heading and flowering", 90, 120, "طرد السنابل والتزهير أكتر وقت القمح بيتأذي فيه من العطش: متأخرش الري.", "Heading and flowering are when wheat suffers most from thirst: do not let it go short of water."),
                new("filling", "امتلاء الحبوب", "grain filling", 120, 145, "امتلاء الحبوب محتاج مية كفاية لحد ما الحبة تكمل.", "Grain filling still needs enough water until the grain is full."),
                new("ripening", "النضج", "ripening", 145, 175, "القمح بيصفّر في النضج وده طبيعي. الري بيقف عادة قبل الحصاد بأسبوعين تقريبًا.", "Wheat turns yellow as it ripens; that is normal. Watering usually stops about two weeks before harvest."),
            ],
            "FAO-56 Table 12 (spring wheat Kc mid 1.15, end 0.25-0.4; cereals Kc ini 0.3) and Table 11 (wheat, California desert, December: 20/50/60/30 days)"),
        new("maize", "ذرة", "Maize", false, 0.3, 1.20, 0.35, [20, 35, 40, 30],
            [(0.20, 0.40), (0.55, 0.85), (0.60, 0.88), (0.30, 0.55)],
            [
                new("emergence", "الإنبات", "emergence", 0, 20),
                new("vegetative", "النمو الخضري", "vegetative growth", 20, 55),
                new("tasseling", "التزهير وظهور الحريرة", "tasseling and silking", 55, 80, "التزهير وظهور الحريرة أكتر وقت الذرة بتتأذي فيه من العطش: متأخرش الري.", "Tasseling and silking are when maize suffers most from thirst: do not let it go short of water."),
                new("filling", "امتلاء الحبوب", "grain filling", 80, 105),
                new("maturity", "النضج", "maturity", 105, 140),
            ],
            "FAO-56 Table 12 (maize, field, grain: Kc mid 1.20, end 0.60-0.35; cereals Kc ini 0.3) and Table 11 (maize grain, dry climate: 20/35/40/30 days)"),
        new("berseem", "برسيم", "Berseem clover", false, 0.40, 0.90, 0.85, [20, 30, 130, 20],
            [(0.20, 0.40), (0.50, 0.85), (0.45, 0.88), (0.45, 0.80)],
            [
                new("establishment", "الإنبات", "establishment", 0, 20),
                new("first-growth", "النمو لحد أول حشة", "growth to the first cut", 20, 55),
                new("cuts", "الحشّات", "cutting season", 55, 180, "بعد كل حشة الخضرة بتقل كام يوم وده طبيعي، وبعدين بترجع.", "After each cut the field looks less green for a few days; that is normal."),
                new("last-cut", "آخر حشة", "last cut", 180, 215),
            ],
            "FAO-56 Table 12 (berseem, averaged cutting effects: Kc 0.40/0.90/0.85). FAO-56 Table 11 has no berseem row: the 200-day season (October to May) was written for this tool",
            "البرسيم بيتحش كذا مرة، فالخضرة بتنزل وتطلع مع كل حشة.", "Berseem is cut several times, so the green goes down and up with each cut."),
        new("potato", "بطاطس", "Potato", false, 0.5, 1.15, 0.75, [25, 30, 45, 30],
            [(0.20, 0.40), (0.55, 0.85), (0.55, 0.85), (0.30, 0.60)],
            [
                new("sprouting", "الإنبات", "sprouting", 0, 25),
                new("vegetative", "النمو الخضري", "vegetative growth", 25, 55),
                new("bulking", "تكوين وتضخم الدرنات", "tuber set and bulking", 55, 100, "تكوين الدرنات محتاج رطوبة منتظمة: العطش أو الري الزيادة فجأة بيبوّظ الدرنات.", "Tuber set needs even moisture: a dry spell or a sudden flood harms the tubers."),
                new("maturity", "النضج", "maturity", 100, 140, "العرش بيصفّر قرب الحصاد وده طبيعي.", "The tops turn yellow near harvest; that is normal."),
            ],
            "FAO-56 Table 12 (potato: Kc mid 1.15, end 0.75; roots and tubers Kc ini 0.5) and Table 11 (potato, (semi) arid climate, January/November: 25/30/45/30 days)"),
        new("tomato", "طماطم", "Tomato", false, 0.6, 1.15, 0.80, [30, 40, 40, 25],
            [(0.18, 0.35), (0.45, 0.75), (0.50, 0.80), (0.35, 0.60)],
            [
                new("establishment", "بعد الشتل", "after transplanting", 0, 30),
                new("vegetative", "النمو الخضري", "vegetative growth", 30, 55),
                new("flowering", "التزهير وعقد الثمار", "flowering and fruit set", 55, 85, "التزهير والعقد محتاجين ري منتظم: العطش بيسقّط الورد ويعفّن طرف الثمرة.", "Flowering and fruit set need regular water: thirst drops flowers and causes blossom-end rot."),
                new("fruit", "نمو الثمار", "fruit growth", 85, 110),
                new("harvest", "الجمع", "harvest", 110, 150),
            ],
            "FAO-56 Table 12 (tomato: Kc mid 1.15, end 0.70-0.90; solanum group Kc ini 0.6) and Table 11 (tomato, arid region, January: 30/40/40/25 days)"),
        new("citrus", "موالح", "Citrus", true, 0.70, 0.65, 0.70, [],
            Monthly(0.45, 0.75),
            [
                new("winter", "راحة الشتا", "winter rest", 1, 2),
                new("flowering", "التزهير", "flowering", 3, 4, "التزهير محتاج ري منتظم: العطش دلوقتي بيقلل العقد.", "Flowering needs regular water: thirst now means less fruit set."),
                new("fruit-set", "العقد وتساقط يونيو", "fruit set and June drop", 5, 6, "العطش وقت العقد بيزوّد تساقط الثمار الصغيرة.", "Thirst during fruit set makes more young fruit drop."),
                new("fruit-growth", "نمو الثمار", "fruit growth", 7, 10, "الصيف هو أكتر وقت الشجر بيشرب فيه.", "Summer is when the trees drink most."),
                new("harvest", "النضج والجمع", "ripening and harvest", 11, 12),
            ],
            "FAO-56 Table 12 (citrus, no ground cover, about 70% canopy: Kc 0.70/0.65/0.70)",
            "خضرة البستان بتعتمد على قد إيه الشجر مغطي الأرض: الشجر الصغير أو المتباعد بيبان أقل خضرة.", "An orchard's green depends on how much ground the trees cover: young or widely spaced trees look less green."),
        new("olive", "زيتون", "Olive", true, 0.65, 0.70, 0.70, [],
            Monthly(0.30, 0.55),
            [
                new("rest", "راحة الشتا", "winter rest", 12, 2),
                new("budding", "خروج البراعم", "budding", 3, 3),
                new("flowering", "التزهير والعقد", "flowering and fruit set", 4, 5, "التزهير والعقد محتاجين مية كفاية: العطش دلوقتي بيقلل المحصول.", "Flowering and fruit set need enough water: thirst now means a smaller crop."),
                new("pit", "تصلّب النواة", "pit hardening", 6, 7),
                new("oil", "تكوين الزيت ونمو الثمار", "fruit growth and oil build-up", 8, 10, "نمو الثمار محتاج ري، خصوصًا في الحر.", "Fruit growth needs water, above all in the heat."),
                new("harvest", "الجمع", "harvest", 11, 11),
            ],
            "FAO-56 Table 12 (olives, 40-60% ground cover: Kc 0.65/0.70/0.70)",
            "شجر الزيتون متباعد، فالأرض بتبان أقل خضرة من الزرع العادي وده طبيعي.", "Olive trees are spaced apart, so the field looks less green than a field crop; that is normal."),
        new("date-palm", "نخيل", "Date palm", true, 0.90, 0.95, 0.95, [],
            Monthly(0.25, 0.50),
            [
                new("rest", "راحة الشتا", "winter rest", 11, 1),
                new("pollination", "التلقيح والعقد", "pollination and fruit set", 2, 4, "وقت التلقيح والعقد محتاج ري منتظم.", "Pollination and fruit set need regular water."),
                new("fruit", "نمو الثمار", "fruit growth", 5, 7, "نمو الثمار في الحر محتاج ري كفاية: العطش بيصغّر البلح.", "Fruit growth in the heat needs enough water: thirst makes small dates."),
                new("ripening", "النضج والجمع", "ripening and harvest", 8, 10),
            ],
            "FAO-56 Table 12 (date palms: Kc 0.90/0.95/0.95)",
            "النخل متباعد، فالأرض بتبان أقل خضرة من الزرع العادي وده طبيعي.", "Palms are spaced apart, so the field looks less green than a field crop; that is normal."),
    ];

    private static (double, double)[] Monthly(double low, double high) => Enumerable.Repeat((low, high), 12).ToArray();

    public static Crop? Find(string? key) => All.FirstOrDefault(c => string.Equals(c.Key, key?.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>Reads the crop and planting date a user sent. Returns null with no crop; throws ArgumentException when they don't make sense.</summary>
    public static CropPlan? Plan(string? crop, string? planted, DateOnly today)
    {
        if (string.IsNullOrWhiteSpace(crop)) return null;
        var c = Find(crop) ?? throw new ArgumentException($"Unknown crop '{crop}'. Known: {string.Join(", ", All.Select(x => x.Key))}.");
        if (c.Perennial) return new CropPlan(c, null);
        if (string.IsNullOrWhiteSpace(planted)) throw new ArgumentException($"Give the planting date of the {c.NameEn.ToLowerInvariant()} (planted, yyyy-MM-dd).");
        if (!DateOnly.TryParseExact(planted.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var p))
            throw new ArgumentException("The planting date must look like 2026-11-15.");
        if (p > today.AddDays(1)) throw new ArgumentException("The planting date is in the future.");
        if (p < today.AddDays(-400)) throw new ArgumentException("The planting date is more than 400 days ago.");
        return new CropPlan(c, p);
    }

    /// <summary>Where the crop stands on a date: phase, FAO-56 stage, Kc and the NDVI range of a healthy field.</summary>
    public static CropDay On(CropPlan plan, DateOnly date)
    {
        var c = plan.Crop;
        if (c.Perennial)
        {
            int m = date.Month;
            var phase = c.Phases.FirstOrDefault(p => InMonths(p, m));
            // FAO-56 for trees: Kc ini over the cool months, Kc mid through the summer, Kc end in autumn, in between in April.
            double kc = m is 12 or 1 or 2 or 3 ? c.KcIni : m is >= 5 and <= 9 ? c.KcMid : m is 10 or 11 ? c.KcEnd : (c.KcIni + c.KcMid) / 2;
            var (lo, hi) = c.Ndvi[m - 1];
            return new CropDay(date, null, phase, "season", Math.Round(kc, 3), lo, hi);
        }

        int age = date.DayNumber - plan.Planted!.Value.DayNumber;
        int[] L = c.Lengths;
        int e1 = L[0], e2 = e1 + L[1], e3 = e2 + L[2], e4 = e3 + L[3];
        var ph = c.Phases.FirstOrDefault(p => age >= p.From && age < p.To);
        if (age < 0) return new CropDay(date, age, null, "before", c.KcIni, Sown.Item1, Sown.Item2);
        if (age >= e4 + 30) return new CropDay(date, age, null, "over", c.KcEnd, c.Ndvi[3].Low * 0.6, c.Ndvi[3].High);

        string stage = age < e1 ? "initial" : age < e2 ? "development" : age < e3 ? "mid" : age < e4 ? "late" : "over";
        double kcDay = age < e1 ? c.KcIni
            : age < e2 ? c.KcIni + (c.KcMid - c.KcIni) * (age - e1) / (double)L[1]
            : age < e3 ? c.KcMid
            : age < e4 ? c.KcMid + (c.KcEnd - c.KcMid) * (age - e3) / (double)L[3]
            : c.KcEnd;
        // The NDVI range moves in straight lines from planting through the end of each stage.
        (double, double)[] anchors = [Sown, c.Ndvi[0], c.Ndvi[1], c.Ndvi[2], c.Ndvi[3]];
        int[] days = [0, e1, e2, e3, e4];
        int i = Math.Min(3, Enumerable.Range(0, 4).First(k => age < days[k + 1] || k == 3));
        double f = Math.Clamp((age - days[i]) / (double)(days[i + 1] - days[i]), 0, 1);
        double low = anchors[i].Item1 + (anchors[i + 1].Item1 - anchors[i].Item1) * f;
        double high = anchors[i].Item2 + (anchors[i + 1].Item2 - anchors[i].Item2) * f;
        return new CropDay(date, age, ph, stage, Math.Round(kcDay, 3), Math.Round(low, 3), Math.Round(high, 3));
    }

    private static bool InMonths(CropPhase p, int m) => p.From <= p.To ? m >= p.From && m <= p.To : m >= p.From || m <= p.To;

    /// <summary>The expected NDVI range day by day over a window, for drawing next to the field's own curve.</summary>
    public static IReadOnlyList<CropDay> Curve(CropPlan plan, DateOnly from, DateOnly to, int stepDays = 5)
    {
        var list = new List<CropDay>();
        for (var d = from; d <= to; d = d.AddDays(stepDays)) list.Add(On(plan, d));
        if (list.Count == 0 || list[^1].Date != to) list.Add(On(plan, to));
        return list;
    }
}
