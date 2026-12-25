using System.Globalization;

namespace FarmSat.Core.Analysis;

/// <summary>
/// Simple rules that compare the newest clear image with the ones before it. A drop is not always a problem
/// (harvest, a pause in irrigation, a new planting), so every message says so and asks for a look at the field.
/// </summary>
public static class TrendAlerts
{
    private const string CheckAr = "ممكن يكون حصاد أو وقف ري أو زرعة جديدة، بس الأحسن تبص على الأرض.";
    private const string CheckEn = "It may be harvest, a pause in irrigation or a new planting; worth a look at the field.";

    public static IReadOnlyList<HealthAlert> Detect(IReadOnlyList<TrendPoint> points, DateOnly to, AlertThresholds? t = null)
    {
        t ??= new AlertThresholds();
        var alerts = new List<HealthAlert>();
        if (points.Count == 0) return alerts;

        var ordered = points.OrderBy(p => p.Date).ToList();
        var last = ordered[^1];
        int staleDays = to.DayNumber - last.Date.DayNumber;
        if (staleDays > t.StaleDays)
            alerts.Add(new("stale", "info", last.Date,
                $"آخر صورة واضحة للأرض من {staleDays} يوم ({D(last.Date)}). الصور اللي بعدها كان فيها سحاب.",
                $"The last clear image is {staleDays} days old ({D(last.Date)}); later images were cloudy.", staleDays));

        if (ordered.Count < 2) return alerts;
        var prev = ordered[^2];

        double drop = prev.NdviMedian - last.NdviMedian;
        bool dropped = drop >= t.NdviDrop;
        if (dropped)
            alerts.Add(new("ndvi-drop", drop >= t.NdviDropHigh ? "high" : "warning", last.Date,
                $"صحة الزرع نزلت: متوسط NDVI بقى {N(last.NdviMedian)} بعد ما كان {N(prev.NdviMedian)} في {D(prev.Date)}. {CheckAr}",
                $"Crop health fell: median NDVI is {N(last.NdviMedian)}, down from {N(prev.NdviMedian)} on {D(prev.Date)}. {CheckEn}",
                Math.Round(drop, 3)));

        if (last.NdmiMedian is { } wetNow && prev.NdmiMedian is { } wetBefore && wetBefore - wetNow >= t.NdmiDrop)
            alerts.Add(new("ndmi-drop", "warning", last.Date,
                $"رطوبة الزرع قلّت: NDMI بقى {N(wetNow)} بعد ما كان {N(wetBefore)} في {D(prev.Date)}. ممكن الأرض محتاجة ري، أو الزرع بيتحصد. الأحسن تبص على الأرض.",
                $"Crop moisture fell: median NDMI is {N(wetNow)}, down from {N(wetBefore)} on {D(prev.Date)}. The field may need water, or it is being harvested; worth a look.",
                Math.Round(wetBefore - wetNow, 3)));

        if (last.WaterShare is { } waterNow && prev.WaterShare is { } waterBefore)
        {
            double change = waterNow - waterBefore;
            if (change >= t.WaterChange)
                alerts.Add(new("water-up", "warning", last.Date,
                    $"الميه المكشوفة على الأرض زادت من {P(waterBefore)} لـ {P(waterNow)}. ممكن ري زيادة أو تسريب أو مطر. الأحسن تبص على الأرض.",
                    $"Open water on the field grew from {P(waterBefore)} to {P(waterNow)}. It may be over-irrigation, a leak or rain; worth a look.",
                    Math.Round(change, 3)));
            else if (-change >= t.WaterChange)
                alerts.Add(new("water-down", "info", last.Date,
                    $"الميه المكشوفة على الأرض قلّت من {P(waterBefore)} لـ {P(waterNow)}. لو فيه خزان أو بركة، ممكن تكون بتفضى.",
                    $"Open water on the field fell from {P(waterBefore)} to {P(waterNow)}. If there is a reservoir or pond, it may be emptying.",
                    Math.Round(-change, 3)));
        }

        double rise = last.LowShare - prev.LowShare;
        if (rise >= t.LowShareRise)
            alerts.Add(new("low-area-up", "warning", last.Date,
                $"الجزء الضعيف أو المكشوف من الأرض زاد من {P(prev.LowShare)} لـ {P(last.LowShare)}. شوف الجزء ده على الخريطة.",
                $"The weak or bare part of the field grew from {P(prev.LowShare)} to {P(last.LowShare)}. Check where on the map.",
                Math.Round(rise, 3)));

        if (!dropped)
        {
            var window = ordered.Take(ordered.Count - 1).Where(p => last.Date.DayNumber - p.Date.DayNumber <= t.PeakWindowDays).ToList();
            if (window.Count > 0)
            {
                var peak = window.MaxBy(p => p.NdviMedian)!;
                double below = peak.NdviMedian - last.NdviMedian;
                if (below >= t.BelowPeak)
                    alerts.Add(new("below-peak", "warning", last.Date,
                        $"صحة الزرع أقل من أحسن قراءة في آخر {t.PeakWindowDays} يوم: {N(last.NdviMedian)} دلوقتي و{N(peak.NdviMedian)} في {D(peak.Date)}. {CheckAr}",
                        $"Crop health is below its best of the last {t.PeakWindowDays} days: {N(last.NdviMedian)} now, {N(peak.NdviMedian)} on {D(peak.Date)}. {CheckEn}",
                        Math.Round(below, 3)));
            }
        }
        return alerts;
    }

    private static string N(double v) => v.ToString("0.00", CultureInfo.InvariantCulture);
    private static string P(double v) => Pct.Of(v);
    private static string D(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
