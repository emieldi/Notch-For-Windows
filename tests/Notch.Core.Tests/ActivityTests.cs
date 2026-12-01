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
    [Fact] public void ANewTurnRetiresThePreviousTurnWithoutFinishingAnotherChat()
    {
        var tracker = new ActivityTracker();
        tracker.Apply(Event(ActivityKind.PromptSubmitted,turn:"old"),Now);
        tracker.Apply(Event(ActivityKind.Activity,turn:"other") with {SessionId="another-chat"},Now);
        var later=Now.AddHours(2).AddMinutes(41);
        tracker.Apply(Event(ActivityKind.PromptSubmitted,turn:"new") with {OccurredAtUtc=later},later);
        Assert.Equal(TurnState.Unknown,tracker.Activities.Single(x=>x.TurnId=="old").State);
        Assert.Equal(TurnState.Running,tracker.Activities.Single(x=>x.SessionId=="another-chat").State);
        Assert.Single(tracker.Activities,x=>x.SessionId=="session" && x.State==TurnState.Running);
        var pill=PillPresentation.Create(tracker.Activities.Where(x=>x.SessionId=="session").ToArray(),null,later);
        Assert.DoesNotContain("2 active",pill.Text);Assert.Equal("0s",pill.Elapsed);
        tracker.Apply(Event(ActivityKind.Stop,turn:"new") with {OccurredAtUtc=later.AddSeconds(1)},later.AddSeconds(1));
        tracker.Tick(later.AddSeconds(5));
        Assert.DoesNotContain(tracker.Activities,x=>x.SessionId=="session" && x.State is TurnState.Running or TurnState.NeedsAttention or TurnState.Settling);
    }
    [Fact] public void DelayedHooksCannotResurrectASupersededTurn()
    {
        var tracker=new ActivityTracker();
        tracker.Apply(Event(ActivityKind.PromptSubmitted,turn:"old"),Now);
        tracker.Apply(Event(ActivityKind.PromptSubmitted,1,turn:"new"),Now.AddSeconds(1));
        tracker.Apply(Event(ActivityKind.Activity,2,turn:"old"),Now.AddSeconds(2));
        tracker.Apply(Event(ActivityKind.PermissionRequest,3,turn:"old"),Now.AddSeconds(3));
        Assert.False(tracker.Apply(Event(ActivityKind.ConfirmedCompletion,4,turn:"old",source:"codex-notify"),Now.AddSeconds(4),true));
        Assert.Equal(TurnState.Unknown,tracker.Activities.Single(x=>x.TurnId=="old").State);
        Assert.True(tracker.Apply(Event(ActivityKind.ConfirmedCompletion,5,turn:"new",source:"codex-notify"),Now.AddSeconds(5),true));
        Assert.True(PillPresentation.Create(tracker.Activities,null,Now.AddSeconds(5)).IsCompleted);
    }
    [Fact] public void OutOfOrderHistoricalStartsCannotDisplaceTheCurrentTurn()
    {
        var tracker=new ActivityTracker();
        tracker.Apply(Event(ActivityKind.PromptSubmitted,30,turn:"current"),Now.AddSeconds(30));
        tracker.Apply(Event(ActivityKind.PromptSubmitted,turn:"historical"),Now.AddSeconds(30));
        tracker.Apply(Event(ActivityKind.Activity,31,turn:"historical"),Now.AddSeconds(31));
        Assert.Equal("current",Assert.Single(tracker.Activities).TurnId);
    }
    [Fact] public void SilentRunningTurnsBecomeUnknownWithoutInventingCompletion()
    {
        var tracker=new ActivityTracker();tracker.Apply(Event(ActivityKind.PromptSubmitted),Now);
        tracker.Tick(Now+ActivityTracker.RunningSignalTimeout);
        Assert.Equal(TurnState.Running,Assert.Single(tracker.Activities).State);
        tracker.Tick(Now+ActivityTracker.RunningSignalTimeout+TimeSpan.FromSeconds(1));
        Assert.Equal(TurnState.Unknown,Assert.Single(tracker.Activities).State);
        Assert.True(PillPresentation.Create(tracker.Activities,null,Now.AddMinutes(6)).IsIdle);
        Assert.False(tracker.Apply(Event(ActivityKind.Activity) with {OccurredAtUtc=Now.AddMinutes(6)},Now.AddMinutes(6)));
        Assert.Equal(TurnState.Running,Assert.Single(tracker.Activities).State);
    }
    [Fact] public void FreshSignalsKeepALongRunningTurnActive()
    {
        var tracker=new ActivityTracker();tracker.Apply(Event(ActivityKind.PromptSubmitted),Now);
        for(var minute=4;minute<=164;minute+=4)
        {
            var at=Now.AddMinutes(minute);
            tracker.Apply(Event(ActivityKind.Activity) with {OccurredAtUtc=at},at);
            tracker.Tick(at.AddSeconds(1));
            Assert.Equal(TurnState.Running,Assert.Single(tracker.Activities).State);
        }
        Assert.StartsWith("2h",PillPresentation.Create(tracker.Activities,null,Now.AddMinutes(164)).Elapsed);
    }
}
