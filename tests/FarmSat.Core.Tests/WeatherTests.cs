using System.Net;
using FarmSat.Core.Weather;

namespace FarmSat.Core.Tests;

public class WeatherTests
{
    private static readonly DateOnly Today = new(2026, 12, 25);

    private static IReadOnlyList<WeatherDay> Fixture() => OpenMeteoWeatherSource.Parse(Samples.Fixture("open-meteo.json"), Today);

    [Fact]
    public void Open_meteo_days_split_into_the_past_and_the_forecast()
    {
        var days = Fixture();
        Assert.Equal(15, days.Count);
        Assert.Equal(new DateOnly(2026, 12, 18), days[0].Date);
        Assert.False(days.Single(d => d.Date == Today).Forecast);
        Assert.True(days.Single(d => d.Date == Today.AddDays(1)).Forecast);
        Assert.Equal(7.8, days.Single(d => d.Date == Today.AddDays(1)).RainMm);
        Assert.Null(days[^1].Et0Mm); // a missing value stays unknown, it is not a zero
        Assert.Equal(0, days[^1].RainMm);
    }

    [Fact]
    public void The_outlook_counts_rain_heat_cold_wind_and_water_need()
    {
        var o = WeatherOutlookBuilder.Build(Fixture());
        Assert.Equal(9.0, o.RainNext7Mm);
        Assert.Equal(new[] { new DateOnly(2026, 12, 28) }, o.HeatDays);
        Assert.Equal(new[] { new DateOnly(2026, 12, 27) }, o.ColdDays);
        Assert.Equal(new[] { new DateOnly(2026, 12, 28) }, o.WindyDays);
        Assert.Equal(3.67, o.Et0Next7PerDayMm); // the missing last day is left out of the average
        Assert.Equal(15.4, o.WaterM3PerFeddanPerDay);
        Assert.Equal(36.7, o.WaterM3PerHectarePerDay);

        Assert.Contains(o.LinesAr, l => l.StartsWith("متوقع مطر حوالي 9 مم") && l.Contains("26/12"));
        Assert.Contains(o.LinesAr, l => l.Contains("15.4 متر مكعب للفدان"));
        Assert.Contains(o.LinesAr, l => l.StartsWith("حر شديد يوم 28/12 (39.2°)"));
        Assert.Contains(o.LinesAr, l => l.StartsWith("برد شديد ليلة 27/12"));
        Assert.Contains(o.LinesAr, l => l.StartsWith("رياح شديدة يوم 28/12"));
        Assert.Equal(o.LinesAr.Count, o.LinesEn.Count);
    }

    [Fact]
    public void A_dry_mild_week_says_so_and_nothing_more()
    {
        var days = Enumerable.Range(-3, 10).Select(i => new WeatherDay(Today.AddDays(i), 25, 12, 0, 4, 15, i > 0)).ToList();
        var o = WeatherOutlookBuilder.Build(days);
        Assert.Equal(2, o.LinesAr.Count);
        Assert.StartsWith("مفيش مطر", o.LinesAr[0]);
        Assert.Empty(o.HeatDays);
        Assert.Empty(o.ColdDays);
    }

    [Fact]
    public async Task The_source_asks_for_the_right_place_and_days_with_no_key()
    {
        var handler = new FakeHandler(_ => FakeHandler.Text(Samples.Fixture("open-meteo.json")));
        var w = await new WeatherService(new OpenMeteoWeatherSource(new HttpClient(handler))).GetAsync(30.4071, 30.3908, Today);
        var url = handler.Requests.Single().Request.RequestUri!.ToString();
        Assert.StartsWith("https://api.open-meteo.com/v1/forecast?latitude=30.4071&longitude=30.3908&", url);
        Assert.Contains("et0_fao_evapotranspiration", url);
        Assert.Contains("past_days=7", url);
        Assert.DoesNotContain("key", url, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("open-meteo", w.Source);
        Assert.Contains("Open-Meteo", w.Attribution);
    }

    [Fact]
    public async Task A_server_error_is_an_http_error()
    {
        var handler = new FakeHandler(_ => FakeHandler.Text("busy", HttpStatusCode.TooManyRequests));
        await Assert.ThrowsAsync<HttpRequestException>(() => new OpenMeteoWeatherSource(new HttpClient(handler)).GetDaysAsync(30, 30, Today));
    }

    [Fact]
    public async Task Demo_weather_has_a_rainy_and_a_hot_day_ahead()
    {
        var w = await new WeatherService(new DemoWeatherSource()).GetAsync(30.4, 30.39, Today);
        Assert.Equal(14, w.Days.Count);
        Assert.NotEmpty(w.Outlook.HeatDays);
        Assert.True(w.Outlook.RainNext7Mm >= 5);
        Assert.StartsWith("Demo data", w.Attribution);
    }
}
