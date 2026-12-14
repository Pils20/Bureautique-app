using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;

namespace BureautiqueApp;

public sealed record WeatherHour(DateTime Time, double Temp, double Feels, int RainChance, double RainMm, int Code,
                                 double Wind, double Gust, int Humidity, bool IsDay);

public sealed record WeatherDay(DateTime Date, int Code, double Max, double Min, int RainChance, double RainMm,
                                double WindMax, DateTime Sunrise, DateTime Sunset, double UvMax);

public sealed record WeatherNow(double Temp, double Feels, int Code, double Wind, double Gust, int Humidity, bool IsDay, double Pressure);

public sealed record WeatherForecast(string Place, WeatherNow Now, IReadOnlyList<WeatherDay> Days, IReadOnlyList<WeatherHour> Hours, DateTime Updated);

/// <summary>
/// Prévisions sur 7 jours, heure par heure, avec Open-Meteo (gratuit, sans compte, données Météo-France incluses).
/// </summary>
public static class WeatherService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };

    /// <summary>Prévisions pour la ville choisie. Le fuseau horaire est celui de la ville (« auto »).</summary>
    public static async Task<WeatherForecast?> GetAsync(string name, double lat, double lon)
    {
        try
        {
            string url = string.Format(CultureInfo.InvariantCulture,
                "https://api.open-meteo.com/v1/forecast?latitude={0}&longitude={1}&timezone=auto&forecast_days=7" +
                "&current=temperature_2m,apparent_temperature,weather_code,wind_speed_10m,wind_gusts_10m,relative_humidity_2m,is_day,pressure_msl" +
                "&hourly=temperature_2m,apparent_temperature,precipitation_probability,precipitation,weather_code,wind_speed_10m,wind_gusts_10m,relative_humidity_2m,is_day" +
                "&daily=weather_code,temperature_2m_max,temperature_2m_min,precipitation_probability_max,precipitation_sum,wind_speed_10m_max,sunrise,sunset,uv_index_max",
                lat, lon);
            using var doc = JsonDocument.Parse(await Http.GetStringAsync(url));
            var root = doc.RootElement;

            var c = root.GetProperty("current");
            var now = new WeatherNow(D(c, "temperature_2m"), D(c, "apparent_temperature"), I(c, "weather_code"), D(c, "wind_speed_10m"),
                                     D(c, "wind_gusts_10m"), I(c, "relative_humidity_2m"), I(c, "is_day") == 1, D(c, "pressure_msl"));

            var h = root.GetProperty("hourly");
            var times = h.GetProperty("time").EnumerateArray().Select(t => DateTime.Parse(t.GetString()!, CultureInfo.InvariantCulture)).ToList();
            var hours = new List<WeatherHour>();
            for (int i = 0; i < times.Count; i++)
            {
                hours.Add(new WeatherHour(times[i], A(h, "temperature_2m", i), A(h, "apparent_temperature", i), (int)A(h, "precipitation_probability", i),
                    A(h, "precipitation", i), (int)A(h, "weather_code", i), A(h, "wind_speed_10m", i), A(h, "wind_gusts_10m", i),
                    (int)A(h, "relative_humidity_2m", i), A(h, "is_day", i) == 1));
            }

            var d = root.GetProperty("daily");
            var dates = d.GetProperty("time").EnumerateArray().Select(t => DateTime.Parse(t.GetString()!, CultureInfo.InvariantCulture)).ToList();
            var days = new List<WeatherDay>();
            for (int i = 0; i < dates.Count; i++)
            {
                days.Add(new WeatherDay(dates[i], (int)A(d, "weather_code", i), A(d, "temperature_2m_max", i), A(d, "temperature_2m_min", i),
                    (int)A(d, "precipitation_probability_max", i), A(d, "precipitation_sum", i), A(d, "wind_speed_10m_max", i),
                    S(d, "sunrise", i), S(d, "sunset", i), A(d, "uv_index_max", i)));
            }
            return new WeatherForecast(name, now, days, hours, DateTime.Now);
        }
        catch
        {
            return null;
        }
    }


    private static double D(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : 0;
    private static int I(JsonElement e, string name) => (int)Math.Round(D(e, name));

    private static double A(JsonElement e, string name, int i)
    {
        if (!e.TryGetProperty(name, out var arr) || i >= arr.GetArrayLength()) return 0;
        var v = arr[i];
        return v.ValueKind == JsonValueKind.Number ? v.GetDouble() : 0;
    }

    private static DateTime S(JsonElement e, string name, int i)
    {
        if (!e.TryGetProperty(name, out var arr) || i >= arr.GetArrayLength()) return DateTime.MinValue;
        return DateTime.TryParse(arr[i].GetString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t : DateTime.MinValue;
    }

    /// <summary>Code météo (WMO) → symbole, couleur et texte.</summary>
    public static (string Glyph, string Color, string Label) Describe(int code, bool day) => code switch
    {
        0 => (day ? "☀" : "☾", day ? "#FACC15" : "#CBD5E1", day ? "Ensoleillé" : "Ciel dégagé"),
        1 => (day ? "☀" : "☾", day ? "#FDE047" : "#CBD5E1", "Plutôt dégagé"),
        2 => ("⛅", "#E2E8F0", "Partiellement nuageux"),
        3 => ("☁", "#94A3B8", "Couvert"),
        45 or 48 => ("≋", "#94A3B8", "Brouillard"),
        >= 51 and <= 57 => ("☂", "#7DD3FC", "Bruine"),
        >= 61 and <= 65 => ("☂", "#38BDF8", code >= 65 ? "Forte pluie" : "Pluie"),
        66 or 67 => ("☂", "#A5F3FC", "Pluie verglaçante"),
        >= 71 and <= 77 => ("❄", "#F1F5F9", "Neige"),
        >= 80 and <= 82 => ("☂", "#38BDF8", "Averses"),
        85 or 86 => ("❄", "#F1F5F9", "Averses de neige"),
        >= 95 => ("⚡", "#FBBF24", "Orage"),
        _ => ("☁", "#94A3B8", "Nuageux")
    };
}
