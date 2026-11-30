using Notch.Core;
using Xunit;
namespace Notch.Core.Tests;
public class ActivityTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private static CodexEvent Event(ActivityKind kind, int seconds = 0, string turn = "turn", string source = "codex-hook", string? id = null) => new(1, id ?? Guid.NewGuid().ToString(), source, "session", turn, Now.AddSeconds(seconds), kind);
    [Fact] public void StopIsProvisionalAndContinuationCancelsIt()
    {
        var tracker = new ActivityTracker(); tracker.Apply(Event(ActivityKind.PromptSubmitted), Now);
        Assert.False(tracker.Apply(Event(ActivityKind.Stop,1), Now)); Assert.Equal(TurnState.Settling, tracker.Activities[0].State);
        tracker.Apply(Event(ActivityKind.Activity,2), Now); tracker.Tick(Now.AddSeconds(6)); Assert.Equal(TurnState.Running, tracker.Activities[0].State);
        tracker.Apply(Event(ActivityKind.Stop,7), Now); tracker.Tick(Now.AddSeconds(11)); Assert.Equal(TurnState.Stopped, tracker.Activities[0].State);
    }
    [Fact] public void DuplicateAndLateEventsDoNotRegressState()
    {
        var tracker = new ActivityTracker(); var e = Event(ActivityKind.PermissionRequest,2); tracker.Apply(e,Now);
        Assert.False(tracker.Apply(e,Now)); tracker.Apply(Event(ActivityKind.PromptSubmitted),Now); Assert.Equal(TurnState.NeedsAttention, tracker.Activities[0].State);
    }
    [Fact] public void InterruptedTurnCannotEmitSuccessFromLateCompletion()
    {
        var tracker = new ActivityTracker(); tracker.Apply(Event(ActivityKind.Interrupted),Now);
        Assert.False(tracker.Apply(Event(ActivityKind.ConfirmedCompletion,1,source:"codex-notify"),Now,true)); Assert.Equal(TurnState.Interrupted, tracker.Activities[0].State);
    }
    [Fact] public void CompletionRequiresVerifiedNotifyAndDoesNotFinishOtherTurns()
    {
        var tracker = new ActivityTracker(); tracker.Apply(Event(ActivityKind.PromptSubmitted,turn:"parent"),Now);
        Assert.False(tracker.Apply(Event(ActivityKind.ConfirmedCompletion,turn:"child",source:"codex-notify"),Now));
        Assert.Equal(TurnState.Running, tracker.Activities.Single(x=>x.TurnId=="parent").State);
        Assert.True(tracker.Apply(Event(ActivityKind.ConfirmedCompletion,1,turn:"parent",source:"codex-notify"),Now,true));
        Assert.False(tracker.Apply(Event(ActivityKind.ConfirmedCompletion,2,turn:"parent",source:"codex-notify"),Now,true));
    }
    [Fact] public void CompactPrioritizesAttentionThenActivityThenMediaThenClock()
    {
        var music = new MediaItem("m","source","title","artist",true,null,TimeSpan.Zero,TimeSpan.Zero,false,false,false,false,null);
        Assert.Equal("♫  Playing", ShellPriority.Compact([],music,Now));
        Assert.Equal("Codex · running",ShellPriority.Compact([new("s","t",TurnState.Running,Now,Now)],music,Now));
        Assert.Equal("Codex · attention",ShellPriority.Compact([new("s","t",TurnState.NeedsAttention,Now,Now)],music,Now));
        Assert.Equal(Now.ToLocalTime().ToString("HH:mm"), ShellPriority.Compact([],music with {Playing=false,PausedAt=Now.AddSeconds(-16)},Now));
    }
}
