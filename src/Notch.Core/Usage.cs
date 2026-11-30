using System.Globalization;
using System.Text.Json;

namespace Notch.Core;

public record QuotaWindow(string Key, string Group, string Label, double UsedPercent, long? DurationMinutes, DateTimeOffset? ResetsUtc)
{
    public double RemainingPercent => Math.Max(0, 100 - UsedPercent);
    public string ResetText(DateTimeOffset now)
    {
        if (ResetsUtc is null) return "Reset time unavailable";
        var remaining = ResetsUtc.Value - now;
        if (remaining <= TimeSpan.Zero) return "Reset reached · awaiting provider refresh";
        return $"Resets in {ResetCountdown(now)}";
    }
    public string ResetCountdown(DateTimeOffset now)
    {
        if (ResetsUtc is null) return "—";
        var remaining = ResetsUtc.Value - now;
        if (remaining <= TimeSpan.Zero) return "0m";
        if (remaining.TotalDays >= 1) return $"{(int)remaining.TotalDays}d {remaining.Hours}h";
        if (remaining.TotalHours >= 1) return $"{(int)remaining.TotalHours}h {remaining.Minutes}m";
        return $"{Math.Max(1, (int)Math.Ceiling(remaining.TotalMinutes))}m";
    }
}
public record DailyTokens(DateOnly Date, long Tokens);
public record TokenActivity(DailyTokens[]? Days, long? Lifetime, DateTimeOffset? FetchedUtc)
{
    public DailyTokens? Latest => Days?.OrderByDescending(x => x.Date).FirstOrDefault();
    public long? SevenDayTotal
    {
        get
        {
            if (Latest is not { } latest || Days is null) return null;
            var last = Days.Where(x => x.Date >= latest.Date.AddDays(-6) && x.Date <= latest.Date).ToArray();
            return last.Select(x => x.Date).Distinct().Count() == 7 ? last.Sum(x => x.Tokens) : null;
        }
    }
}
public record UsageSnapshot(string? AccountScope, string? Identity, QuotaWindow[] Windows, TokenActivity Tokens,
    DateTimeOffset? FetchedUtc, string Status, bool Connected)
{
    public static UsageSnapshot Empty(string status) => new(null, null, [], new(null, null, null), null, status, false);
    public bool IsFresh(DateTimeOffset now) => Connected && FetchedUtc is { } at && now >= at && now - at <= TimeSpan.FromMinutes(5);
    public QuotaWindow? MostConstrained => Windows.OrderByDescending(x => x.UsedPercent).FirstOrDefault();
}

public static class UsageParser
{
    public static QuotaWindow[] ParseLimits(JsonElement response)
    {
        var windows = new List<QuotaWindow>();
        if (response.TryGetProperty("rateLimitsByLimitId", out var groups) && groups.ValueKind == JsonValueKind.Object)
            foreach (var group in groups.EnumerateObject()) AddGroup(group.Name, group.Value, windows);
        else if (response.TryGetProperty("rateLimits", out var single) && single.ValueKind == JsonValueKind.Object)
            AddGroup(Text(single, "limitId") ?? "account", single, windows);
        return windows.OrderByDescending(x => x.UsedPercent).ToArray();
    }
    private static void AddGroup(string id, JsonElement group, List<QuotaWindow> output)
    {
        var name = Text(group, "limitName") ?? id;
        foreach (var slot in new[] { "primary", "secondary" })
        {
            if (!group.TryGetProperty(slot, out var window) || window.ValueKind != JsonValueKind.Object) continue;
            if (!window.TryGetProperty("usedPercent", out var p) || !p.TryGetDouble(out var percent) || !double.IsFinite(percent) || percent is < 0 or > 100) continue;
            var mins = Number(window, "windowDurationMins");
            var reset = Number(window, "resetsAt");
            DateTimeOffset? resetAt = null;
            if (reset is >= -62135596800 and <= 253402300799) resetAt = DateTimeOffset.FromUnixTimeSeconds(reset.Value);
            var duration = mins switch { null => slot, >= 1440 when mins % 1440 == 0 => $"{mins / 1440}-day", >= 60 when mins % 60 == 0 => $"{mins / 60}-hour", _ => $"{mins}-minute" };
            output.Add(new($"{id}/{slot}", name, duration, percent, mins, resetAt));
        }
    }
    public static TokenActivity ParseTokens(JsonElement response, DateTimeOffset now)
    {
        long? lifetime = null;
        if (response.TryGetProperty("summary", out var summary) && summary.ValueKind == JsonValueKind.Object) lifetime = Number(summary, "lifetimeTokens");
        DailyTokens[]? days = null;
        if (response.TryGetProperty("dailyUsageBuckets", out var buckets) && buckets.ValueKind == JsonValueKind.Array)
        {
            days = buckets.EnumerateArray().Select(b =>
            {
                if (DateOnly.TryParseExact(Text(b, "startDate"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                    && Number(b, "tokens") is >= 0 and var count) return new DailyTokens(date, count);
                return null;
            }).Where(x => x != null).Cast<DailyTokens>().GroupBy(x => x.Date).Select(g => g.First()).OrderBy(x => x.Date).ToArray();
        }
        return new(days, lifetime is >= 0 ? lifetime : null, now);
    }
    public static string? Text(JsonElement e, string key) => e.TryGetProperty(key, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;
    public static long? Number(JsonElement e, string key) => e.TryGetProperty(key, out var p) && p.TryGetInt64Safe(out var n) ? n : null;
    private static bool TryGetInt64Safe(this JsonElement element, out long value) { value = 0; return element.ValueKind == JsonValueKind.Number && element.TryGetInt64(out value); }
}

public sealed record WarningState
{
    public DateTimeOffset? ResetUtc { get; set; }
    public double LastUsed { get; set; }
    public bool Warned { get; set; }
    public bool Critical { get; set; }
    public DateTimeOffset LastFreshUtc { get; set; }
}
public record AllowanceWarning(string WindowKey, string Label, double UsedPercent, bool Critical, string ResetText);

public sealed class UsageWarningEvaluator : IUsageWarningEvaluator
{
    public IReadOnlyList<AllowanceWarning> Evaluate(UsageSnapshot snapshot, IDictionary<string, WarningState> states,
        DateTimeOffset now, double warning = 75, double critical = 90, bool suppressed = false)
    {
        if (!(0 < warning && warning < critical && critical < 100)) throw new ArgumentOutOfRangeException(nameof(warning));
        if (!snapshot.IsFresh(now) || snapshot.AccountScope is null) return [];
        var result = new List<AllowanceWarning>();
        foreach (var window in snapshot.Windows)
        {
            var key = snapshot.AccountScope + "/" + window.Key;
            if (!states.TryGetValue(key, out var state)) states[key] = state = new();
            if (snapshot.FetchedUtc <= state.LastFreshUtc) continue;
            // A timestamp correction before expiry is not a new window. A countdown alone never resets usage.
            var resetConfirmed = state.ResetUtc is { } old && old <= now && window.ResetsUtc is { } next && next > old && window.UsedPercent < warning && window.UsedPercent < state.LastUsed;
            if (resetConfirmed) { state.Warned = false; state.Critical = false; }
            if (!suppressed)
            {
                if (window.UsedPercent >= critical && !state.Critical)
                {
                    result.Add(new(window.Key, $"{window.Group} · {window.Label}", window.UsedPercent, true, window.ResetText(now)));
                    state.Warned = state.Critical = true;
                }
                else if (window.UsedPercent >= warning && !state.Warned)
                {
                    result.Add(new(window.Key, $"{window.Group} · {window.Label}", window.UsedPercent, false, window.ResetText(now)));
                    state.Warned = true;
                }
            }
            state.ResetUtc = window.ResetsUtc ?? state.ResetUtc;
            state.LastUsed = window.UsedPercent;
            state.LastFreshUtc = snapshot.FetchedUtc!.Value;
        }
        return result;
    }
}
