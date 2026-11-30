using System.Text.Json;

namespace Notch.Core;

public static class CodexEventParser
{
    public static CodexEvent? Parse(string payload, DateTimeOffset now)
    {
        if(string.IsNullOrWhiteSpace(payload)||payload.Length>1024*1024) return null;
        using var document=JsonDocument.Parse(payload); var root=document.RootElement;
        string? Text(string key)=>root.TryGetProperty(key,out var value)&&value.ValueKind==JsonValueKind.String?value.GetString():null;
        var hook=Text("hook_event_name"); var type=Text("type");
        if(Text("agent_id") is not null || hook?.StartsWith("Subagent",StringComparison.Ordinal)==true) return null;
        var session=Text("session_id")??Text("thread-id"); var turn=Text("turn_id")??Text("turn-id");
        if(string.IsNullOrWhiteSpace(session)||string.IsNullOrWhiteSpace(turn)||session.Length>256||turn.Length>256) return null;
        ActivityKind? kind=hook switch
        {
            "UserPromptSubmit"=>ActivityKind.PromptSubmitted, "PermissionRequest"=>ActivityKind.PermissionRequest,
            "PreToolUse" or "PostToolUse" or "PreModelRequest" or "PostModelRequest" or "PreCompact" or "PostCompact"=>ActivityKind.Activity,
            "Stop"=>ActivityKind.Stop,"Interrupt"=>ActivityKind.Interrupted,
            _=>type=="agent-turn-complete"?ActivityKind.ConfirmedCompletion:null
        };
        if(kind is null) return null;
        var tool=Text("tool_name")??"";
        var phase=hook switch
        {
            "UserPromptSubmit" or "PreModelRequest" or "PostCompact"=>ActivityPhase.Thinking,
            "PreCompact"=>ActivityPhase.Compacting,"Stop"=>ActivityPhase.Reviewing,
            "PreToolUse" when tool.Contains("apply_patch",StringComparison.OrdinalIgnoreCase)||tool is "Edit" or "Write"=>ActivityPhase.Editing,
            "PreToolUse" when tool.Contains("search",StringComparison.OrdinalIgnoreCase)||tool.Contains("web",StringComparison.OrdinalIgnoreCase)=>ActivityPhase.Searching,
            "PreToolUse"=>ActivityPhase.Tool,_=>ActivityPhase.Working
        };
        // Prompts, arguments, responses, and file paths never enter the normalized event.
        return new(1,Guid.NewGuid().ToString("N"),type=="agent-turn-complete"?"codex-notify":"codex-hook",session,turn,now,kind.Value,phase);
    }
}
