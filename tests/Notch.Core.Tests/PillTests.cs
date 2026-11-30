using System.Text.Json;
using Notch.Core;
using Xunit;

namespace Notch.Core.Tests;

public class PillTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-11-08T12:00:00Z");
    private static TurnActivity Turn(TurnState state,ActivityPhase phase=ActivityPhase.Working,int age=0,string id="t")=>new("s",id,state,Now.AddSeconds(-83),Now.AddSeconds(-age),phase);
    [Fact] public void WorkingPillShowsPhaseAndElapsedWithoutInventingPercentages()
    {
        var pill=PillPresentation.Create([Turn(TurnState.Running,ActivityPhase.Editing)],null,Now);
        Assert.Equal("Codex · Editing",pill.Text); Assert.Equal("1m 23s",pill.Elapsed);
        Assert.True(pill.IsWorking);Assert.Equal(168,pill.Width);
    }
    [Fact] public void AttentionAndOtherRunningChatsTakePriorityOverCompletion()
    {
        var pill=PillPresentation.Create([Turn(TurnState.Ready),Turn(TurnState.Running,id:"other"),Turn(TurnState.NeedsAttention,id:"permission")],null,Now);
        Assert.True(pill.IsAttention);Assert.Equal("Codex · Needs you",pill.Text);
        Assert.True(PillPresentation.Create([Turn(TurnState.Ready),Turn(TurnState.Running,id:"other")],null,Now).IsWorking);
    }
    [Fact] public void MusicYieldsToEveryActiveCodexStateAndReturnsAfterFeedbackExpires()
    {
        var music = new MediaItem("m","Spotify","Song","Artist",true,null,TimeSpan.Zero,TimeSpan.Zero,false,false,false,false,null);
        foreach (var state in new[] {TurnState.Running,TurnState.Settling,TurnState.NeedsAttention})
        {
            var pill = PillPresentation.Create([Turn(TurnState.Ready),Turn(state,id:"active")],music,Now);
            Assert.Equal(state == TurnState.NeedsAttention ? PillKind.Attention : PillKind.Working,pill.Kind);
            Assert.StartsWith("Codex",pill.Text);
        }
        Assert.Equal(PillKind.Completed,PillPresentation.Create([Turn(TurnState.Ready)],music,Now).Kind);
        Assert.Equal(PillKind.Media,PillPresentation.Create([Turn(TurnState.Ready,age:4)],music,Now).Kind);
    }
    [Fact] public void DoneIsBriefAndProvisionalStopNeverShowsSuccess()
    {
        Assert.True(PillPresentation.Create([Turn(TurnState.Ready)],null,Now).IsCompleted);
        Assert.Equal(PillKind.Idle,PillPresentation.Create([Turn(TurnState.Ready,age:4)],null,Now).Kind);
        Assert.False(PillPresentation.Create([Turn(TurnState.Settling)],null,Now).IsCompleted);
        Assert.False(PillPresentation.Create([Turn(TurnState.Interrupted)],null,Now).IsCompleted);
    }
    [Fact] public void RepeatedCompletionDoesNotExtendSuccessDisplay()
    {
        var tracker=new ActivityTracker();
        var first=new CodexEvent(1,"a","codex-notify","s","t",Now,ActivityKind.ConfirmedCompletion);
        Assert.True(tracker.Apply(first,Now,true));
        Assert.False(tracker.Apply(first with {EventId="b",OccurredAtUtc=Now.AddSeconds(10)},Now.AddSeconds(10),true));
        Assert.Equal(Now,Assert.Single(tracker.Activities).UpdatedUtc);
        Assert.False(tracker.Apply(first with {EventId="late-hook",Source="codex-hook",OccurredAtUtc=Now.AddSeconds(11),EventKind=ActivityKind.Activity},Now.AddSeconds(11),true));
        Assert.Equal(TurnState.Ready,Assert.Single(tracker.Activities).State);
    }
    [Fact] public void ParserKeepsOnlyIdentifiersAndGenericPhase()
    {
        var parsed=CodexEventParser.Parse("""{"hook_event_name":"PreToolUse","session_id":"s","turn_id":"t","tool_name":"apply_patch","tool_input":{"patch":"PRIVATE FILE CONTENT"},"prompt":"SECRET PROMPT"}""",Now);
        Assert.NotNull(parsed);Assert.Equal(ActivityPhase.Editing,parsed.Phase);
        Assert.DoesNotContain("SECRET",JsonSerializer.Serialize(parsed));Assert.DoesNotContain("PRIVATE",JsonSerializer.Serialize(parsed));
        Assert.Null(CodexEventParser.Parse("""{"hook_event_name":"PreToolUse","session_id":"s","turn_id":"t","agent_id":"child"}""",Now));
        Assert.Null(CodexEventParser.Parse("""{"hook_event_name":"PreToolUse","session_id":"s"}""",Now));
        var done=CodexEventParser.Parse("""{"type":"agent-turn-complete","thread-id":"s","turn-id":"t","last-assistant-message":"SECRET"}""",Now);
        Assert.Equal(ActivityKind.ConfirmedCompletion,done!.EventKind);Assert.Equal("codex-notify",done.Source);
    }
    [Theory] [InlineData(68,22,1)] [InlineData(168,26,1.5)] [InlineData(520,390,2)]
    public void ProfileHasConcaveShouldersAndSymmetricRoundedBottom(double w,double h,double scale)
    {
        var points=NotchProfile.Outline(w*scale,h*scale,8*scale,18*scale);
        Assert.Equal(new ProfilePoint(0,0),points[0]);Assert.Equal(new ProfilePoint(w*scale,0),points[1]);
        Assert.All(points,p=> { Assert.InRange(p.X,-.0001,w*scale+.0001); Assert.InRange(p.Y,-.0001,h*scale+.0001); });
        Assert.Contains(points,p=>Math.Abs(p.X-(w-8)*scale)<.001 && Math.Abs(p.Y-8*scale)<.001);
        Assert.Contains(points,p=>Math.Abs(p.X-8*scale)<.001 && Math.Abs(p.Y-8*scale)<.001);
        Assert.All(points,p=>Assert.Contains(points,q=>Math.Abs(q.X-(w*scale-p.X))<.001 && Math.Abs(q.Y-p.Y)<.001));
    }
}
