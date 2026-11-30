using System.Globalization;
using System.Text.Json;
using Notch.Core;
namespace Notch.Infrastructure.Windows;

public sealed class WeatherProvider(HttpClient http, LocalStore store) : IWeatherProvider
{
    public async Task<Place[]> SearchAsync(string text, CancellationToken ct = default)
    {
        if (text.Trim().Length < 2) return [];
        using var response = await http.GetAsync("https://geocoding-api.open-meteo.com/v1/search?count=8&language=en&format=json&name=" + Uri.EscapeDataString(text.Trim()), ct);
        response.EnsureSuccessStatusCode(); using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        if (!json.RootElement.TryGetProperty("results", out var results)) return [];
        return results.EnumerateArray().Where(x => x.TryGetProperty("latitude", out _) && x.TryGetProperty("longitude", out _)).Select(x => new Place(
            UsageParser.Text(x, "name") ?? "", UsageParser.Text(x, "admin1") ?? "", UsageParser.Text(x, "country") ?? "", x.GetProperty("latitude").GetDouble(), x.GetProperty("longitude").GetDouble(), UsageParser.Text(x, "timezone") ?? "UTC")).ToArray();
    }
    private static string CacheKey(Place place) => FormattableString.Invariant($"{place.Latitude:R},{place.Longitude:R}/{place.TimeZone}");
    public async Task<Forecast?> CachedAsync(Place place)
    {
        var json = await store.GetCacheAsync("weather_cache", CacheKey(place));
        try { return json is null ? null : JsonSerializer.Deserialize<Forecast>(json); } catch (JsonException) { return null; }
    }
    public async Task<Forecast> FetchAsync(Place place, CancellationToken ct = default)
    {
        var url = FormattableString.Invariant($"https://api.open-meteo.com/v1/forecast?latitude={place.Latitude:R}&longitude={place.Longitude:R}&timezone={Uri.EscapeDataString(place.TimeZone)}&timeformat=unixtime&forecast_days=7&hourly=temperature_2m,apparent_temperature,precipitation_probability,wind_speed_10m,weather_code,precipitation&wind_speed_unit=kmh&temperature_unit=celsius&precipitation_unit=mm");
        using var response = await http.GetAsync(url, ct); response.EnsureSuccessStatusCode();
        using var doc = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        var forecast = Parse(place, doc.RootElement, DateTimeOffset.UtcNow);
        await store.SetCacheAsync("weather_cache", CacheKey(forecast.Place), JsonSerializer.Serialize(forecast));
        return forecast;
    }
    public static Forecast Parse(Place place, JsonElement root, DateTimeOffset now)
    {
        if (root.TryGetProperty("timezone", out var timezone) && timezone.GetString() is { Length: > 0 } zone)
            place = place with { TimeZone = zone };
        if (place.TimeZone == "auto") throw new JsonException("Forecast timezone was not returned.");
        try { _ = TimeZoneInfo.FindSystemTimeZoneById(place.TimeZone); }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        { throw new JsonException("Forecast timezone is invalid.", ex); }
        var hourly = root.GetProperty("hourly"); var times = hourly.GetProperty("time").EnumerateArray().Select(x => x.GetInt64()).ToArray();
        double?[] Values(string name) => hourly.TryGetProperty(name, out var p) ? p.EnumerateArray().Select(x => x.ValueKind == JsonValueKind.Number && x.TryGetDouble(out var n) ? (double?)n : null).ToArray() : [];
        var temp = Values("temperature_2m"); var feels = Values("apparent_temperature"); var rain = Values("precipitation_probability"); var wind = Values("wind_speed_10m"); var codes = Values("weather_code"); var mm = Values("precipitation");
        var hours = times.Select((unix, i) => new WeatherHour(DateTimeOffset.FromUnixTimeSeconds(unix), temp.ElementAtOrDefault(i), feels.ElementAtOrDefault(i), rain.ElementAtOrDefault(i), wind.ElementAtOrDefault(i), codes.ElementAtOrDefault(i) is { } code ? (int?)code : null, mm.ElementAtOrDefault(i))).ToArray();
        return new(place, now, hours);
    }
    public static string Condition(int? code) => code switch { 0 => "Clear", 1 or 2 => "Partly cloudy", 3 => "Overcast", 45 or 48 => "Fog", >= 51 and <= 57 => "Drizzle", >= 61 and <= 67 => "Rain", >= 71 and <= 77 => "Snow", >= 80 and <= 82 => "Rain showers", 85 or 86 => "Snow showers", >= 95 => "Thunderstorm", _ => "Conditions unavailable" };
}
