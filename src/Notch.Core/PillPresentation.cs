namespace Notch.Core;

public enum PillKind { Idle, Media, Working, Attention, Completed, Stopped }
public record PillPresentation(string Text, string Elapsed, PillKind Kind, double Width, double Height)
{
    public bool IsCodex => Kind is PillKind.Working or PillKind.Attention or PillKind.Completed or PillKind.Stopped;
    public bool IsIdle => Kind == PillKind.Idle;
    public bool IsWorking => Kind == PillKind.Working;
    public bool IsCompleted => Kind == PillKind.Completed;
    public bool IsAttention => Kind == PillKind.Attention;
    public static PillPresentation Create(IReadOnlyList<TurnActivity> activity, MediaItem? music, DateTimeOffset now)
    {
        var active=activity.Where(x=>x.State is TurnState.Running or TurnState.NeedsAttention or TurnState.Settling).ToArray();
        if(active.Length>0)
        {
            var attention=active.Any(x=>x.State==TurnState.NeedsAttention);
            var current=active.OrderByDescending(x=>x.UpdatedUtc).First();
            var label=attention?"Needs you":active.Length>1?$"{active.Length} active":current.Phase switch
            {
                ActivityPhase.Thinking=>"Thinking", ActivityPhase.Editing=>"Editing", ActivityPhase.Tool=>"Using tools",
                ActivityPhase.Searching=>"Searching", ActivityPhase.Compacting=>"Organizing", ActivityPhase.Reviewing=>"Finishing", _=>"Working"
            };
            var age=now-active.Min(x=>x.StartedUtc); var seconds=Math.Max(0,(int)age.TotalSeconds);
            var elapsed=seconds>=3600?$"{seconds/3600}h {seconds%3600/60}m":seconds>=60?$"{seconds/60}m {seconds%60:00}s":$"{seconds}s";
            return new($"Codex · {label}",elapsed,attention?PillKind.Attention:PillKind.Working,168,26);
        }
        var recent=activity.Where(x=>x.UpdatedUtc<=now && now-x.UpdatedUtc<TimeSpan.FromSeconds(4)).OrderByDescending(x=>x.UpdatedUtc).FirstOrDefault();
        if(recent?.State==TurnState.Ready) return new("Codex · Done","",PillKind.Completed,124,24);
        if(recent?.State is TurnState.Stopped or TurnState.Interrupted) return new("Codex · Stopped","",PillKind.Stopped,140,24);
        var text=ShellPriority.Compact(activity,music,now);
        var hasMusic=text.Contains('♫');
        return new(text,"",hasMusic?PillKind.Media:PillKind.Idle,hasMusic?124:68,hasMusic?24:22);
    }
}
