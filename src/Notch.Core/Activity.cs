namespace Notch.Core;

public enum ActivityKind { PromptSubmitted, Activity, PermissionRequest, Stop, Interrupted, ConfirmedCompletion, CompletionReported, Disconnected }
public enum TurnState { Running, NeedsAttention, Settling, Stopped, Interrupted, Ready, Unknown }
public enum ActivityPhase { Working, Thinking, Editing, Tool, Searching, Compacting, Reviewing }
public record CodexEvent(int SchemaVersion, string EventId, string Source, string SessionId, string TurnId, DateTimeOffset OccurredAtUtc, ActivityKind EventKind, ActivityPhase Phase = ActivityPhase.Working);
public record TurnActivity(string SessionId, string TurnId, TurnState State, DateTimeOffset StartedUtc, DateTimeOffset UpdatedUtc, ActivityPhase Phase = ActivityPhase.Working)
{
    public string Label => State switch { TurnState.NeedsAttention => "Needs attention", TurnState.Settling => "Settling", TurnState.Stopped => "Codex stopped — check app", TurnState.Ready => "Ready", TurnState.Unknown => "Activity not confirmed", _ => State.ToString() };
}
public sealed class ActivityTracker : ICodexActivityProvider
{
    private readonly Dictionary<string, TurnActivity> turns = [];
    private readonly HashSet<string> consumed = [];
    private readonly HashSet<string> superseded = [];
    public static readonly TimeSpan RunningSignalTimeout = TimeSpan.FromMinutes(5);
    public IReadOnlyList<TurnActivity> Activities => turns.Values.OrderByDescending(x => x.UpdatedUtc).ToArray();
    public bool Apply(CodexEvent e, DateTimeOffset now, bool completionVerified = false)
    {
        if (e.SchemaVersion != 1 || string.IsNullOrEmpty(e.EventId) || string.IsNullOrEmpty(e.SessionId) || string.IsNullOrEmpty(e.TurnId)
            || e.Source != "codex-hook" && e.Source != "codex-notify" || e.OccurredAtUtc > now.AddMinutes(2) || !consumed.Add(e.EventId)) return false;
        var key = e.SessionId + "/" + e.TurnId;
        // A chat has one current turn. Delayed hook processes from its previous
        // turn must never bring that turn back into the active count.
        if (superseded.Contains(key)) return false;
        turns.TryGetValue(key, out var prior);
        if (prior is not null && prior.UpdatedUtc > e.OccurredAtUtc) return false;
        if (turns.Values.Any(x => x.SessionId == e.SessionId && x.TurnId != e.TurnId && x.StartedUtc > e.OccurredAtUtc))
        { superseded.Add(key); return false; }
        var state = e.EventKind switch
        {
            ActivityKind.PromptSubmitted or ActivityKind.Activity => TurnState.Running,
            ActivityKind.PermissionRequest => TurnState.NeedsAttention,
            ActivityKind.Stop => TurnState.Settling,
            ActivityKind.Interrupted => TurnState.Interrupted,
            ActivityKind.ConfirmedCompletion when completionVerified && e.Source == "codex-notify" => TurnState.Ready,
            ActivityKind.ConfirmedCompletion or ActivityKind.CompletionReported => TurnState.Stopped,
            _ => TurnState.Unknown
        };
        // Completion received late must not turn an interruption into a success.
        if (prior?.State == TurnState.Interrupted && state == TurnState.Ready) return false;
        // A confirmed terminal turn cannot be reopened by a delayed hook process.
        if (prior?.State == TurnState.Ready) return false;
        if (state is TurnState.Running or TurnState.NeedsAttention)
        {
            foreach (var previous in turns.Where(x => x.Value.SessionId == e.SessionId && x.Key != key
                && x.Value.UpdatedUtc <= e.OccurredAtUtc).ToArray())
            {
                superseded.Add(previous.Key);
                if (previous.Value.State is TurnState.Running or TurnState.NeedsAttention or TurnState.Settling)
                    turns[previous.Key] = previous.Value with { State = TurnState.Unknown };
            }
        }
        turns[key] = new(e.SessionId, e.TurnId, state, prior?.StartedUtc ?? e.OccurredAtUtc, e.OccurredAtUtc,
            e.EventKind == ActivityKind.PromptSubmitted ? ActivityPhase.Thinking : e.EventKind == ActivityKind.Stop ? ActivityPhase.Reviewing : e.Phase);
        foreach (var old in turns.Where(x => now - x.Value.UpdatedUtc > TimeSpan.FromDays(1)).Select(x => x.Key).ToArray())
        { turns.Remove(old); superseded.Remove(old); }
        return state == TurnState.Ready && prior?.State != TurnState.Ready;
    }
    public void Tick(DateTimeOffset now)
    {
        foreach (var pair in turns.ToArray())
        {
            var age = now - pair.Value.UpdatedUtc;
            if (pair.Value.State == TurnState.Settling && age > TimeSpan.FromSeconds(3)) turns[pair.Key] = pair.Value with { State = TurnState.Stopped };
            else if (pair.Value.State == TurnState.Running && age > RunningSignalTimeout
                || pair.Value.State == TurnState.NeedsAttention && age > TimeSpan.FromHours(4))
                turns[pair.Key] = pair.Value with { State = TurnState.Unknown };
        }
    }
}
public static class ShellPriority
{
    public static string Compact(IReadOnlyList<TurnActivity> activity, MediaItem? music, DateTimeOffset now)
    {
        if (activity.Any(x => x.State == TurnState.NeedsAttention)) return "Codex · attention";
        if (activity.Any(x => x.State is TurnState.Running or TurnState.Settling)) return "Codex · running";
        if (music is not null && (music.Playing || music.PausedAt is { } at && now - at < TimeSpan.FromSeconds(15))) return music.Playing ? "♫  Playing" : "♫  Paused";
        return now.ToLocalTime().ToString("HH:mm");
    }
}
