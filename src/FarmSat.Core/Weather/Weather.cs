using System.Globalization;
using System.Text.Json;
using FarmSat.Core.Crops;

namespace FarmSat.Core.Weather;

/// <summary>One day of weather at the field. <see cref="Et0Mm"/> is the FAO-56 reference evapotranspiration:
/// how much water a well-watered grass crop would lose that day, in millimetres (1 mm = 1 litre per m²); null when unknown.</summary>
public sealed record WeatherDay(DateOnly Date, double? TMaxC, double? TMinC, double RainMm, double? Et0Mm, double WindMaxKmh, bool Forecast);

public sealed record WeatherOutlook(
    double RainPast7Mm,
    double RainNext7Mm,
    double Et0Next7PerDayMm,
    /// <summary>Water a crop that covers the whole field would need per day, from ET0 alone: m³ per feddan (4,200 m²).</summary>
    double WaterM3PerFeddanPerDay,
    double WaterM3PerHectarePerDay,
    IReadOnlyList<DateOnly> HeatDays,
    IReadOnlyList<DateOnly> ColdDays,
    IReadOnlyList<DateOnly> WindyDays,
    IReadOnlyList<string> LinesAr,
    IReadOnlyList<string> LinesEn,
    /// <summary>With a crop: its FAO-56 Kc today, and the water the crop itself draws per day (ET0 × Kc).</summary>
    CropWater? Crop = null);

/// <summary>The water one crop draws per day this week: FAO-56 crop evapotranspiration, ETc = Kc × ET0, before rain and
/// before the losses of the irrigation method.</summary>
public sealed record CropWater(string Key, string NameAr, string NameEn, string? PhaseAr, string? PhaseEn, double Kc,
    double EtcPerDayMm, double M3PerFeddanPerDay, double M3PerHectarePerDay);

public sealed record WeatherReport(double Lat, double Lon, string Source, IReadOnlyList<WeatherDay> Days, WeatherOutlook Outlook, string Attribution);

public interface IWeatherSource
{
    string Name { get; }
    Task<IReadOnlyList<WeatherDay>> GetDaysAsync(double lat, double lon, DateOnly today, CancellationToken ct = default);
}

public static class WeatherOutlookBuilder
{
    public const double HeatC = 38, ColdC = 3, WindyKmh = 45, RainyMm = 2;
    public const double FeddanM2 = 4200;

    public static WeatherOutlook Build(IReadOnlyList<WeatherDay> days, CropPlan? crop = null, DateOnly? today = null)
    {
        var past = days.Where(d => !d.Forecast).TakeLast(7).ToList();
        var next = days.Where(d => d.Forecast).Take(7).ToList();
        double rainPast = past.Sum(d => d.RainMm), rainNext = next.Sum(d => d.RainMm);
        var et0Days = (next.Any(d => d.Et0Mm is not null) ? next : past).Where(d => d.Et0Mm is not null).ToList();
        double et0 = et0Days.Count > 0 ? et0Days.Average(d => d.Et0Mm!.Value) : 0;
        var heat = next.Where(d => d.TMaxC >= HeatC).ToList();
        var cold = next.Where(d => d.TMinC <= ColdC).ToList();
        var windy = next.Where(d => d.WindMaxKmh >= WindyKmh).ToList();
        var ar = new List<string>();
        var en = new List<string>();
        static string D(DateOnly d) => d.ToString("d/M", CultureInfo.InvariantCulture);
        static string N(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);

        if (rainNext >= 5)
        {
            var top = next.MaxBy(d => d.RainMm)!;
            ar.Add($"متوقع مطر حوالي {N(rainNext)} مم الأسبوع الجاي، وأكتر يوم {D(top.Date)}. ممكن تقلل الري الأيام دي.");
            en.Add($"About {N(rainNext)} mm of rain is forecast this week, most on {D(top.Date)}. You may be able to water less.");
        }
        else if (next.Count > 0)
        {
            ar.Add("مفيش مطر يُذكر متوقع الأسبوع الجاي، فالري عليك.");
            en.Add("No rain worth counting is forecast this week, so watering is up to you.");
        }
        CropWater? cw = null;
        if (crop is not null && et0 > 0 && today is { } t && CropCatalog.On(crop, t) is { Stage: not ("before" or "over") } cd)
        {
            double etc = et0 * cd.Kc;
            cw = new CropWater(crop.Crop.Key, crop.Crop.NameAr, crop.Crop.NameEn, cd.Phase?.NameAr, cd.Phase?.NameEn, cd.Kc,
                Math.Round(etc, 2), Math.Round(etc * FeddanM2 / 1000, 1), Math.Round(etc * 10, 1));
            string phase = cd.Phase is { } p ? $" في مرحلة {p.NameAr}" : "";
            string phaseEn = cd.Phase is { } pe ? $" at {pe.NameEn}" : "";
            ar.Add($"ال{crop.Crop.NameAr}{phase} بيشرب حوالي {N(cw.M3PerFeddanPerDay)} متر مكعب للفدان في اليوم الأسبوع ده. ده اللي الزرع بيشربه، ومية الري الفعلية بتبقى أكتر حسب طريقة الري.");
            en.Add($"The {crop.Crop.NameEn.ToLowerInvariant()}{phaseEn} draws about {N(cw.M3PerHectarePerDay)} m³ per hectare a day this week ({N(etc)} mm, Kc {cd.Kc.ToString("0.00", CultureInfo.InvariantCulture)} × ET0). That is what the crop uses; the water you pump is more, by how you irrigate.");
        }
        else if (et0 > 0)
        {
            ar.Add($"الجو هيسحب حوالي {N(et0)} مم مية في اليوم، يعني حوالي {N(et0 * FeddanM2 / 1000)} متر مكعب للفدان في اليوم لزرع مغطي الأرض كلها. الزرع الصغير بيحتاج أقل.");
            en.Add($"The weather will draw about {N(et0)} mm of water a day: about {N(et0 * 10)} m³ per hectare a day for a crop that covers the whole field. Young crops need less.");
        }
        if (heat.Count > 0)
        {
            var h = heat.MaxBy(d => d.TMaxC)!;
            ar.Add($"حر شديد يوم {D(h.Date)} ({N(h.TMaxC!.Value)}°): خلي الري بدري الصبح أو بالليل.");
            en.Add($"Strong heat on {D(h.Date)} ({N(h.TMaxC!.Value)}°C): water early in the morning or at night.");
        }
        if (cold.Count > 0)
        {
            var c = cold.MinBy(d => d.TMinC)!;
            ar.Add($"برد شديد ليلة {D(c.Date)} ({N(c.TMinC!.Value)}°): خلي بالك من الصقيع على الزرع الصغير.");
            en.Add($"A cold night on {D(c.Date)} ({N(c.TMinC!.Value)}°C): watch young plants for frost.");
        }
        if (windy.Count > 0)
        {
            var w = windy.MaxBy(d => d.WindMaxKmh)!;
            ar.Add($"رياح شديدة يوم {D(w.Date)}: ممكن تراب أو رمل يغطي الزرع.");
            en.Add($"Strong wind on {D(w.Date)}: dust or sand may settle on the crop.");
        }
        return new WeatherOutlook(Math.Round(rainPast, 1), Math.Round(rainNext, 1), Math.Round(et0, 2),
            Math.Round(et0 * FeddanM2 / 1000, 1), Math.Round(et0 * 10, 1),
            heat.Select(d => d.Date).ToList(), cold.Select(d => d.Date).ToList(), windy.Select(d => d.Date).ToList(), ar, en, cw);
    }
}

/// <summary>Open-Meteo: free weather forecasts with no account or key (CC BY 4.0). One call gives the last 7 days and the next 7.</summary>
public sealed class OpenMeteoWeatherSource(HttpClient http, string baseUrl = "https://api.open-meteo.com/v1/forecast") : IWeatherSource
{
    public string Name => "open-meteo";

    public async Task<IReadOnlyList<WeatherDay>> GetDaysAsync(double lat, double lon, DateOnly today, CancellationToken ct = default)
    {
        string url = string.Create(CultureInfo.InvariantCulture,
            $"{baseUrl}?latitude={lat:0.####}&longitude={lon:0.####}&daily=temperature_2m_max,temperature_2m_min,precipitation_sum,et0_fao_evapotranspiration,wind_speed_10m_max&past_days=7&forecast_days=8&timezone=auto");
        using var resp = await http.GetAsync(url, ct);
        resp.EnsureSuccessStatusCode();
        return Parse(await resp.Content.ReadAsStringAsync(ct), today);
    }

    public static IReadOnlyList<WeatherDay> Parse(string json, DateOnly today)
    {
        using var doc = JsonDocument.Parse(json);
        var daily = doc.RootElement.GetProperty("daily");
        var time = daily.GetProperty("time").EnumerateArray().Select(e => DateOnly.Parse(e.GetString()!, CultureInfo.InvariantCulture)).ToList();
        double[] Col(string name) => daily.TryGetProperty(name, out var a)
            ? a.EnumerateArray().Select(e => e.ValueKind == JsonValueKind.Number ? e.GetDouble() : double.NaN).ToArray()
            : Enumerable.Repeat(double.NaN, time.Count).ToArray();
        var tmax = Col("temperature_2m_max");
        var tmin = Col("temperature_2m_min");
        var rain = Col("precipitation_sum");
        var et0 = Col("et0_fao_evapotranspiration");
        var wind = Col("wind_speed_10m_max");
        static double Z(double v) => double.IsNaN(v) ? 0 : v;
        static double? U(double v) => double.IsNaN(v) ? null : v;
        return time.Select((d, i) => new WeatherDay(d, U(tmax[i]), U(tmin[i]), Z(rain[i]), U(et0[i]), Z(wind[i]), d > today)).ToList();
    }
}

/// <summary>Made-up weather for the offline demo and tests: a warm dry week with one rainy day and one hot day.</summary>
public sealed class DemoWeatherSource : IWeatherSource
{
    public string Name => "demo";

    public Task<IReadOnlyList<WeatherDay>> GetDaysAsync(double lat, double lon, DateOnly today, CancellationToken ct = default)
    {
        var days = new List<WeatherDay>();
        for (int i = -6; i <= 7; i++)
        {
            var d = today.AddDays(i);
            days.Add(new WeatherDay(d, i == 3 ? 39 : 24 + (i % 3), 11 + (i % 2), i == 2 ? 6.5 : 0, 3.4 + 0.1 * (i % 3), i == 5 ? 48 : 18, i > 0));
        }
        return Task.FromResult<IReadOnlyList<WeatherDay>>(days);
    }
}

public sealed class WeatherService(IWeatherSource source)
{
    public const string Attribution = "Weather data by Open-Meteo.com (CC BY 4.0)";

    public async Task<WeatherReport> GetAsync(double lat, double lon, DateOnly today, CancellationToken ct = default, CropPlan? crop = null)
    {
        var days = await source.GetDaysAsync(lat, lon, today, ct);
        return new WeatherReport(lat, lon, source.Name, days, WeatherOutlookBuilder.Build(days, crop, today),
            source.Name == "demo" ? "Demo data: made-up weather, not a forecast." : Attribution);
    }
}
