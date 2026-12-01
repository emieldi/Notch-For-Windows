using Notch.Core;

namespace Notch.App;

public enum NotificationKind { Ready, Allowance, Input }

public sealed record IslandNotification(string Key, string Title, string Detail, NotificationKind Kind,
    bool Critical = false, double? RemainingPercent = null)
{
    public int Priority => Kind == NotificationKind.Input ? 3 : Kind == NotificationKind.Allowance ? 2 : 1;
    public TimeSpan Duration => TimeSpan.FromSeconds(Kind == NotificationKind.Ready ? 5 : 10);
    public double Height => Kind == NotificationKind.Allowance ? 112 : 88;
    public static IslandNotification Allowance(AllowanceWarning warning) => new(
        "allowance/" + warning.WindowKey,
        warning.UsedPercent >= 100 ? "Codex limit reached" : warning.Critical ? "Codex limit almost reached" : "Codex allowance running low",
        $"{warning.Label} · {Math.Max(0, 100 - warning.UsedPercent):0}% remaining\n{warning.ResetText}",
        NotificationKind.Allowance, warning.Critical, Math.Max(0, 100 - warning.UsedPercent));
}
