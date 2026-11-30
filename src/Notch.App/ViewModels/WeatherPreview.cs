using System.Globalization;
using Notch.Core;
using Notch.Infrastructure.Windows;

namespace Notch.App.ViewModels;

public sealed record WeatherPreview(string Location, string Temperature, string Conditions, string Icon, string Detail, string Status, bool IsCached)
{
    public static WeatherPreview Empty { get; } = new("Choose a location","—°","Choose a location","☁","Open weather to get started","Open local weather",false);
    public string LocationLabel => IsCached ? $"{Location} · cached" : Location;
    public string Description => $"{Location} · {Temperature} · {Conditions}. {Detail}. {Status}";

    public static WeatherPreview Create(Forecast forecast, DateTimeOffset now, bool offline = false)
    {
        // Keep the current reading tied to the current hour; yesterday's final
        // reading must not masquerade as today's temperature in an expired cache.
        var current = forecast.Hours.Where(h => h.Utc <= now && h.Utc > now.AddMinutes(-90)).MaxBy(h => h.Utc);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now,forecast.Zone).DateTime);
        var temperatures = forecast.ForDay(today).Where(h => h.Temperature is { } t && double.IsFinite(t)).Select(h => h.Temperature!.Value).ToArray();
        var detail = new List<string>();
        static string Degrees(double value) => value.ToString("0",CultureInfo.CurrentCulture)+"°";
        if (current?.FeelsLike is { } feels && double.IsFinite(feels)) detail.Add($"Feels {Degrees(feels)}");
        if (temperatures.Length > 0) detail.Add($"H {Degrees(temperatures.Max())} · L {Degrees(temperatures.Min())}");
        if (current?.RainProbability is { } rain && double.IsFinite(rain)) detail.Add($"Rain {Math.Clamp(rain,0,100):0}%");
        var cached = offline || forecast.IsStale(now);
        var status = offline ? "Offline · cached forecast" : cached ? "Cached forecast" : $"Updated {Math.Max(0,(now-forecast.FetchedUtc).TotalMinutes):0}m ago";
        if (current is null) status = "Current conditions unavailable · "+status;
        return new(forecast.Place.Name,
            current?.Temperature is { } temperature && double.IsFinite(temperature) ? Degrees(temperature) : "—°",
            current is null ? "Forecast unavailable" : WeatherProvider.Condition(current.Code),
            current?.Code switch
            {
                0 => "☀", 1 or 2 => "⛅", >= 51 and <= 67 or >= 80 and <= 82 => "☂",
                >= 71 and <= 77 or 85 or 86 => "❄", >= 95 => "ϟ", 45 or 48 => "≋", _ => "☁"
            },
            detail.Count > 0 ? string.Join(" · ",detail) : "Open weather to refresh",status,cached);
    }
}
