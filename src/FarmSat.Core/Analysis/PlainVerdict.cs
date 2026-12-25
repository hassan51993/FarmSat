namespace FarmSat.Core.Analysis;

/// <summary>
/// The result in words a land owner who is not an expert can act on: a traffic light, one thing to do this week,
/// and where to look. No index names. It is a hint from satellite images, not an agronomist's advice.
/// </summary>
/// <param name="Light">green (looks fine), yellow (keep an eye on it), red (needs action), grey (can't tell yet).</param>
public sealed record PlainVerdict(
    string Light,
    string TitleAr,
    string TitleEn,
    IReadOnlyList<string> DoAr,
    IReadOnlyList<string> DoEn,
    string? SpotAr,
    string? SpotEn,
    int ImageAgeDays,
    string NoteAr,
    string NoteEn);

public static class PlainVerdictBuilder
{
    public const string NoteAr = "ده تلميح من صور القمر الصناعي، مش رأي مهندس زراعي. لو فيه حاجة مقلقاك، انزل اكشف على الأرض بنفسك.";
    public const string NoteEn = "This is a hint from satellite images, not an agronomist's advice. If something worries you, go and look at the field.";

    // Egyptian directions: north is "بحري" and south is "قبلي".
    internal static readonly (string Ar, string En)[,] Spots =
    {
        { ("الركن البحري الغربي", "north-west corner"), ("الناحية البحري", "north side"), ("الركن البحري الشرقي", "north-east corner") },
        { ("الناحية الغربية", "west side"), ("نص الأرض", "middle"), ("الناحية الشرقية", "east side") },
        { ("الركن القبلي الغربي", "south-west corner"), ("الناحية القبلي", "south side"), ("الركن القبلي الشرقي", "south-east corner") },
    };

    public static PlainVerdict Build(AnalysisResult r, DateOnly today)
    {
        int age = Math.Max(0, today.DayNumber - DateOnly.FromDateTime(r.Scene.Datetime.UtcDateTime).DayNumber);
        double Share(string key) => r.Classes.FirstOrDefault(c => c.Key == key)?.Share ?? 0;
        double bare = Share("bare"), weak = Share("weak");
        var doAr = new List<string>();
        var doEn = new List<string>();
        (string Ar, string En)? spot = HealthSummaryBuilder.WeakestCell(r.NdviGrid, r.ImageWidth, r.ImageHeight) is { } c
            ? Spots[c.Row, c.Col] : null;

        string light, titleAr, titleEn;
        if (r.ValidFraction < 0.5)
        {
            light = "grey";
            titleAr = "الصورة مش واضحة كفاية";
            titleEn = "The image is not clear enough";
            doAr.Add("استنى صورة أوضح: القمر بيعدّي على الأرض كل كام يوم.");
            doEn.Add("Wait for a clearer image: the satellite passes every few days.");
            spot = null;
        }
        else if (r.Summary.Status == "bare")
        {
            light = "grey";
            titleAr = "الأرض شكلها مش مزروعة دلوقتي";
            titleEn = "The field does not look planted now";
            doAr.Add("لو لسه زارع، الزرع الصغير ممكن ميبانش من القمر. بص تاني بعد أسبوعين.");
            doEn.Add("If you planted recently, young plants may not show yet. Look again in two weeks.");
            spot = null;
        }
        else
        {
            double problem = weak + bare;
            bool dry = r.Ndmi is { } m && m.Median < 0.0;
            if (r.Summary.Status == "weak" || problem >= 0.45)
            {
                light = "red";
                titleAr = "محتاج تدخل";
                titleEn = "Needs action";
            }
            else if (r.Summary.Status == "good" && problem < 0.2 && !dry)
            {
                light = "green";
                titleAr = "الأرض كويسة";
                titleEn = "The field looks fine";
            }
            else
            {
                light = "yellow";
                titleAr = "محتاج متابعة";
                titleEn = "Keep an eye on it";
            }

            if (dry)
            {
                doAr.Add("الورق شكله عطشان: راجع الري الأسبوع ده.");
                doEn.Add("The leaves look thirsty: check the irrigation this week.");
            }
            if (spot is { } s && light != "green")
            {
                doAr.Add($"انزل بص على {s.Ar} من الأرض: الزرع هناك أضعف من الباقي.");
                doEn.Add($"Go and look at the {s.En} of the field: the crop there is weaker than the rest.");
            }
            if (light == "red")
            {
                doAr.Add("اكشف على الأرض الأسبوع ده: الري والسماد والآفات. ولو محتار، اسأل مهندس زراعي.");
                doEn.Add("Check the field this week: water, fertiliser and pests. If unsure, ask an agronomist.");
            }
            if (r.WaterShare is { } w && w >= 0.05)
            {
                doAr.Add($"فيه مية واقفة على حوالي {Pct.Of(w)} من الأرض: اتأكد إن الصرف كويس.");
                doEn.Add($"Standing water covers about {Pct.Of(w)} of the field: check the drainage.");
            }
            if (doAr.Count == 0)
            {
                if (light == "green")
                {
                    doAr.Add("مفيش حاجة مستعجلة. بص تاني بعد أسبوع.");
                    doEn.Add("Nothing urgent. Look again in a week.");
                }
                else
                {
                    doAr.Add("الزرع متوسط: تابع الري والسماد، وبص تاني بعد أسبوع.");
                    doEn.Add("The crop is middling: keep up water and fertiliser, and look again in a week.");
                }
            }
            if (light == "green") spot = null;
        }

        if (age > 14)
        {
            doAr.Add($"الصورة دي من {age} يوم، والحال ممكن يكون اتغيّر.");
            doEn.Add($"This image is {age} days old; things may have changed.");
        }
        return new PlainVerdict(light, titleAr, titleEn, doAr, doEn, spot?.Ar, spot?.En, age, NoteAr, NoteEn);
    }

    /// <summary>
    /// A coarse map of the field for "tap a spot to see what it is": one letter per cell, row by row from the north-west.
    /// b = bare, w = weak, m = moderate, h = healthy, . = outside the field or under cloud.
    /// </summary>
    public static ClassCells Cells(AnalysisResult r, int maxSide = 64)
    {
        int w = r.ImageWidth, h = r.ImageHeight;
        double step = Math.Max(1.0, Math.Max(w, h) / (double)maxSide);
        int cw = Math.Max(1, (int)Math.Round(w / step)), ch = Math.Max(1, (int)Math.Round(h / step));
        var sb = new System.Text.StringBuilder(cw * ch);
        for (int y = 0; y < ch; y++)
        for (int x = 0; x < cw; x++)
        {
            int px = Math.Min(w - 1, (int)((x + 0.5) * w / cw)), py = Math.Min(h - 1, (int)((y + 0.5) * h / ch));
            float v = r.NdviGrid[py * w + px];
            sb.Append(float.IsNaN(v) ? '.' : v < 0.15 ? 'b' : v < 0.30 ? 'w' : v < 0.50 ? 'm' : 'h');
        }
        return new ClassCells(cw, ch, sb.ToString());
    }
}

public sealed record ClassCells(int Width, int Height, string Cells);
