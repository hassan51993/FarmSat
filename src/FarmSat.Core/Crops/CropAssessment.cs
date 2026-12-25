using System.Globalization;
using FarmSat.Core.Analysis;

namespace FarmSat.Core.Crops;

/// <summary>The field set against what is normal for its crop at its age, in numbers and in plain words.</summary>
/// <param name="Status">normal, above, below (a little under the usual range), far-below, or unknown (before planting, season over,
/// image not clear).</param>
public sealed record CropAssessment(
    string Key,
    string NameAr,
    string NameEn,
    bool Perennial,
    DateOnly? Planted,
    DateOnly ImageDate,
    int? AgeDays,
    string Stage,
    string? PhaseAr,
    string? PhaseEn,
    double Kc,
    double ExpectedLow,
    double ExpectedHigh,
    double? Actual,
    string Status,
    IReadOnlyList<string> LinesAr,
    IReadOnlyList<string> LinesEn,
    string Source,
    string NoteAr,
    string NoteEn);

public static class CropAssessor
{
    public const string NoteAr = "المعدل الطبيعي للخضرة تقريبي: بيختلف حسب الصنف والكثافة والتربة. ومعاملات المية من دليل الفاو رقم 56.";
    public const string NoteEn = "The normal range of green is approximate: it varies with variety, plant density and soil. Water coefficients are from FAO-56.";

    /// <summary>How far under the usual range still counts as "a little" under it.</summary>
    public const double Slack = 0.03, Far = 0.10;

    /// <summary>A sensitive phase starting within this many days gets a heads-up.</summary>
    public const int AheadDays = 14;

    public static CropAssessment Assess(CropPlan plan, AnalysisResult r, DateOnly today)
    {
        var c = plan.Crop;
        var imageDate = DateOnly.FromDateTime(r.Scene.Datetime.UtcDateTime);
        var day = CropCatalog.On(plan, imageDate);
        double? actual = r.ValidFraction >= 0.5 && !double.IsNaN(r.Ndvi.Median) ? Math.Round(r.Ndvi.Median, 3) : null;
        string status = actual is not { } a || day.Stage is "before" or "over" ? "unknown"
            : a < day.NdviLow - Far ? "far-below"
            : a < day.NdviLow - Slack ? "below"
            : a > day.NdviHigh + 0.05 ? "above"
            : "normal";

        var ar = new List<string>();
        var en = new List<string>();

        if (day.Stage == "before")
        {
            ar.Add($"الصورة من {imageDate:yyyy-MM-dd}، قبل تاريخ الزراعة اللي كتبته.");
            en.Add($"The image is from {imageDate:yyyy-MM-dd}, before the planting date you gave.");
        }
        else if (day.Stage == "over")
        {
            ar.Add($"حسب تاريخ الزراعة، موسم ال{c.NameAr} المفروض يكون خلص. لو زرعت تاني، غيّر تاريخ الزراعة.");
            en.Add($"By the planting date, the {c.NameEn.ToLowerInvariant()} season should be over. If you planted again, change the date.");
        }
        else
        {
            string phaseAr = day.Phase?.NameAr ?? "آخر الموسم", phaseEn = day.Phase?.NameEn ?? "end of season";
            if (c.Perennial)
            {
                ar.Add($"ال{c.NameAr} دلوقتي في مرحلة {phaseAr}.");
                en.Add($"The {c.NameEn.ToLowerInvariant()} is now at {phaseEn}.");
            }
            else
            {
                ar.Add($"يوم الصورة كان عمر ال{c.NameAr} {day.AgeDays} يوم، في مرحلة {phaseAr}.");
                en.Add($"The {c.NameEn.ToLowerInvariant()} was {day.AgeDays} days old on the image date, at {phaseEn}.");
            }
            switch (status)
            {
                case "normal":
                    ar.Add($"الخضرة زي الطبيعي لل{c.NameAr} في المرحلة دي.");
                    en.Add($"The green is normal for {c.NameEn.ToLowerInvariant()} at this stage.");
                    break;
                case "above":
                    ar.Add($"الخضرة أعلى من المعتاد لل{c.NameAr} في المرحلة دي، وده غالبًا كويس. لو فيه حشائش كتير، ممكن تكون هي السبب.");
                    en.Add($"The green is above the usual for {c.NameEn.ToLowerInvariant()} at this stage. Usually good; weeds can do this too.");
                    break;
                case "below":
                    ar.Add($"الخضرة أقل شوية من الطبيعي لل{c.NameAr} في المرحلة دي.");
                    en.Add($"The green is a little under the usual for {c.NameEn.ToLowerInvariant()} at this stage.");
                    break;
                case "far-below":
                    ar.Add($"الخضرة أقل كتير من الطبيعي لل{c.NameAr} في المرحلة دي.");
                    en.Add($"The green is well under the usual for {c.NameEn.ToLowerInvariant()} at this stage.");
                    break;
            }
        }

        // What matters now, by today's date: the phase the crop is in today, or a sensitive one just ahead.
        var now = CropCatalog.On(plan, today);
        if (now.Stage is not ("before" or "over"))
        {
            if (now.Phase is { NoteAr: not null } p)
            {
                ar.Add(p.NoteAr);
                en.Add(p.NoteEn!);
            }
            else if (Next(plan, today) is { } next)
            {
                ar.Add($"خلال حوالي {next.Days} يوم هتبدأ مرحلة {next.Phase.NameAr}: {next.Phase.NoteAr}");
                en.Add($"In about {next.Days} days the {c.NameEn.ToLowerInvariant()} reaches {next.Phase.NameEn}: {next.Phase.NoteEn}");
            }
        }
        if (c.NoteAr is not null)
        {
            ar.Add(c.NoteAr);
            en.Add(c.NoteEn!);
        }

        return new CropAssessment(c.Key, c.NameAr, c.NameEn, c.Perennial, plan.Planted, imageDate, day.AgeDays, day.Stage,
            day.Phase?.NameAr, day.Phase?.NameEn, day.Kc, day.NdviLow, day.NdviHigh, actual, status, ar, en, c.Source, NoteAr, NoteEn);
    }

    /// <summary>The next phase with a note that starts within <see cref="AheadDays"/> days.</summary>
    private static (CropPhase Phase, int Days)? Next(CropPlan plan, DateOnly today)
    {
        var current = CropCatalog.On(plan, today).Phase;
        for (int d = 1; d <= AheadDays; d++)
        {
            var p = CropCatalog.On(plan, today.AddDays(d)).Phase;
            if (p is not null && p != current && p.NoteAr is not null) return (p, d);
        }
        return null;
    }
}
