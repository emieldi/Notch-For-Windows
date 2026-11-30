namespace Notch.Core;

public interface IClock { DateTimeOffset UtcNow { get; } }
public sealed class SystemClock : IClock { public DateTimeOffset UtcNow => DateTimeOffset.UtcNow; }
public record Note(Guid Id, string Title, string Text, bool Pinned, DateTimeOffset ModifiedUtc);
public record Todo(Guid Id, string Text, bool Completed, int Position, DateTimeOffset ModifiedUtc);
public record Snippet(Guid Id, string Title, string Value, string[] Tags, bool Pinned, DateTimeOffset ModifiedUtc);
public record ShelfItem(Guid Id, string Name, string StoredPath, long Size, DateTimeOffset AddedUtc);
public record Place(string Name, string Region, string Country, double Latitude, double Longitude, string TimeZone)
{ public string Label => string.Join(", ", new[] { Name, Region, Country }.Where(x => !string.IsNullOrWhiteSpace(x))); }
public record WeatherHour(DateTimeOffset Utc, double? Temperature, double? FeelsLike, double? RainProbability, double? Wind, int? Code, double? RainMm);
public record Forecast(Place Place, DateTimeOffset FetchedUtc, WeatherHour[] Hours)
{
    public TimeZoneInfo Zone => TimeZoneInfo.FindSystemTimeZoneById(Place.TimeZone);
    public DateTime LocalTime(WeatherHour hour) => TimeZoneInfo.ConvertTime(hour.Utc, Zone).DateTime;
    public WeatherHour[] ForDay(DateOnly date) => Hours.Where(h => DateOnly.FromDateTime(LocalTime(h)) == date).ToArray();
    public bool IsStale(DateTimeOffset now) => now - FetchedUtc > TimeSpan.FromHours(2);
}
public record MetricSample(DateTimeOffset AtUtc, double? Cpu, double? RamPercent, double? RamUsedGiB, double? RamTotalGiB,
    double? Gpu, double? DiskBytesPerSecond, double? NetworkBytesPerSecond, Temperature[] Temperatures);
public record Temperature(string Name, double Celsius, string Provider);

public sealed record AppSettings
{
    public string? Monitor { get; set; }
    public string ToggleShortcut { get; set; } = "Ctrl+Alt+Space";
    public string HideShortcut { get; set; } = "Ctrl+Alt+Backspace";
    public int SelectedTab { get; set; }
    public bool UsageEnabled { get; set; } = true;
    public string? CodexPath { get; set; }
    public bool WarningsEnabled { get; set; } = true;
    public double WarningThreshold { get; set; } = 75;
    public double CriticalThreshold { get; set; } = 90;
    public bool CompletionVerified { get; set; } // Never inferred from Stop or from an account connection.
    public bool LaunchAtLogin { get; set; }
    public MotionMode MotionMode { get; set; } = MotionMode.FollowWindows;
    public Place? WeatherPlace { get; set; }
    public WeatherLocationMode WeatherLocationMode { get; set; } = WeatherLocationMode.Automatic;
    public Place? DetectedWeatherPlace { get; set; }
    public bool LocationPermissionRequested { get; set; }
    public bool LocationPermissionGranted { get; set; }
    public int MusicSection { get; set; }
}

public enum WeatherLocationMode { Automatic, Manual }
public enum MotionMode { FollowWindows, On, Reduced }
public enum LocationState { Available, PermissionRequired, Denied, Unavailable }
public record LocationResult(LocationState State, Place? Place, string Message);
public interface ILocationProvider
{
    Task<LocationResult> LocateAsync(bool requestPermission, CancellationToken ct = default);
}

public static class WeatherLocationSelection
{
    public static async Task<LocationResult> ResolveAsync(AppSettings settings, ILocationProvider provider,
        bool requestPermission, CancellationToken ct = default)
    {
        if (settings.WeatherLocationMode == WeatherLocationMode.Manual)
            return new(settings.WeatherPlace is null ? LocationState.Unavailable : LocationState.Available,
                settings.WeatherPlace, settings.WeatherPlace is null ? "Choose a city." : "Manual location");
        var detected = await provider.LocateAsync(requestPermission, ct);
        return detected.Place is not null ? detected : detected with
        {
            Place = settings.DetectedWeatherPlace ?? settings.WeatherPlace,
            Message = detected.Message + (settings.DetectedWeatherPlace is not null || settings.WeatherPlace is not null ? " · Using saved location" : "")
        };
    }
}

public static class SnippetCapture
{
    public static Snippet FromClipboard(string value, DateTimeOffset now)
    {
        // Only the generated title is shortened. The saved value is never normalized.
        var title = value.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim() ?? "Saved text";
        if (title.Length > 48) title = title[..48] + "…";
        return new(Guid.NewGuid(), title, value, [], false, now);
    }
}

public interface IContentRepository
{
    Task<IReadOnlyList<Note>> NotesAsync();
    Task SaveAsync(Note note);
    Task DeleteNoteAsync(Guid id);
    Task<IReadOnlyList<Todo>> TasksAsync();
    Task SaveAsync(Todo task);
    Task DeleteTaskAsync(Guid id);
    Task<IReadOnlyList<Snippet>> SnippetsAsync();
    Task SaveAsync(Snippet snippet);
    Task DeleteSnippetAsync(Guid id);
}

public interface IWeatherProvider
{
    Task<Place[]> SearchAsync(string text, CancellationToken ct = default);
    Task<Forecast> FetchAsync(Place place, CancellationToken ct = default);
}
public interface IPerformanceSampler : IDisposable { MetricSample Sample(); }
public interface ITemperatureProvider { Temperature[] Read(); }
public interface ICodexUsageClient : IAsyncDisposable
{
    UsageSnapshot Snapshot { get; }
    event Action<UsageSnapshot>? Changed;
    Task RefreshAsync(bool includeTokens = false, CancellationToken ct = default);
    Task<string?> ConnectAsync(CancellationToken ct = default);
}
public interface ICodexActivityProvider { IReadOnlyList<TurnActivity> Activities { get; } }
public interface IUsageWarningEvaluator
{
    IReadOnlyList<AllowanceWarning> Evaluate(UsageSnapshot snapshot, IDictionary<string, WarningState> states,
        DateTimeOffset now, double warning, double critical, bool suppressed = false);
}
public interface IOverlayPlacement { void Place(double width, double height); }
public interface IHotkeyRegistration : IDisposable { string? Register(string toggle, string hide); }
public record MediaItem(string Id, string Source, string Title, string Artist, bool Playing, DateTimeOffset? PausedAt,
    TimeSpan Position, TimeSpan Duration, bool CanPrevious, bool CanToggle, bool CanNext, bool CanSeek, byte[]? Artwork,
    DateTimeOffset? PositionUpdatedUtc = null)
{
    public bool IsSpotify => Source.Contains("spotify", StringComparison.OrdinalIgnoreCase);
    public string PlayPauseLabel => Playing ? "Pause" : "Play";
    public string PlayPauseGlyph => Playing ? "\uE769" : "\uE768";
    public string SourceName => IsSpotify ? "Spotify" : Source.Contains("chrome", StringComparison.OrdinalIgnoreCase) ? "Chrome" : Source.Contains("msedge", StringComparison.OrdinalIgnoreCase) ? "Edge" : Source.Contains("firefox", StringComparison.OrdinalIgnoreCase) ? "Firefox" : Source.Contains("soundcloud", StringComparison.OrdinalIgnoreCase) ? "SoundCloud" : "Media player";
    public string DisplayLabel => string.IsNullOrEmpty(Title) ? SourceName : $"{SourceName} · {Title}";
    public TimeSpan PositionAt(DateTimeOffset now)
    {
        var seconds = Position.TotalSeconds;
        if (Playing && PositionUpdatedUtc is { } at && now > at) seconds += (now - at).TotalSeconds;
        return TimeSpan.FromSeconds(Math.Clamp(seconds, 0, Duration > TimeSpan.Zero ? Duration.TotalSeconds : Math.Max(0,seconds)));
    }
}
public interface IMediaProvider : IAsyncDisposable
{
    event Action? Changed;
    IReadOnlyList<MediaItem> Sessions { get; }
    MediaItem? Selected { get; }
    string Status { get; }
    Task InitializeAsync();
    void Select(string id);
    Task ControlAsync(string action, TimeSpan? position = null, string? sessionId = null);
}
