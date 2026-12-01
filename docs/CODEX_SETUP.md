# Codex activity setup

Account usage connects independently through the installed Codex app-server. Activity delivery uses documented lifecycle hooks and the native notify callback, rather than inferring work from an open Codex window.

From the portable release directory, close Notch and run:

```powershell
./install-codex-activity.ps1 -ReleaseFolder (Get-Location).Path
```

Use `-Preview` to inspect affected paths without writing. The installer copies the bridge into `%LocalAppData%/Notch/CodexBridge`, merges its handlers into the user `~/.codex/hooks.json`, and wraps the existing `notify` command while preserving its exact argument list. Changed configuration files receive adjacent `.notch-<id>.bak` backups. Existing hooks and other Codex configuration are retained. An unfamiliar notify syntax is rejected before writing; it needs manual adaptation.

**Required once:** in Codex, select **Review hooks** in the composer, or open **Settings > Hooks**, and review the Notch handlers. Restart Codex if the new hooks are not listed. The CLI equivalent is `/hooks`. Codex skips untrusted hooks; Notch does not change trust records or bypass review. Existing open turns may require a new turn or an app restart before they emit the configured events.

Start Notch again after setup. While working, its closed pill and hover overview show a generic phase (Thinking, Editing, Using tools, Searching, Organizing, or Finishing) and elapsed time. Hover also shows account allowances while idle; clicking the Codex overview opens the full Codex tab. Music remains controllable in hover, while active Codex work takes priority in the closed pill. PermissionRequest shows Needs you. A native `agent-turn-complete` event shows Done for four seconds and a small check animation. Stop is provisional; interruption and provisional stops never produce a success check. Active or attention-needed chats retain priority over a completion from another chat.

The bridge accepts JSON on stdin (hooks) or as a command-line argument (notify). It writes only versioned event identifiers, session/turn identifiers, receipt timestamps, event kinds, and a generic phase to `%LocalAppData%/Notch/CodexEvents`. Prompt text, tool arguments, file paths, transcripts, and assistant messages are never stored. The previous notify handler still receives its original payload in memory, as before. Subagent events are ignored.

Each chat contributes at most one current turn to the active count. A new turn supersedes older turns from that chat, including ones whose stop callback was missed; delayed callbacks from those turns are ignored. Five minutes without a running activity signal changes that turn to “Activity not confirmed” and releases the busy pill. A fresh signal from the same current turn resumes it. This fallback does not claim that work succeeded, and a long task stays active while fresh hooks arrive. Pending input requests retain their separate attention timeout.

The installer saves the event destination in `CodexBridge/event-directory.txt`. This keeps the bridge and Notch on the same folder when Windows redirects a packaged parent's AppData. At startup, Notch repairs an installed bridge destination inside its data folder to match its current CodexEvents directory, keeping the previous destination in event-directory.txt.notch.bak. Old queued events in the previous directory are left untouched. `NOTCH_EVENT_DIRECTORY` remains available as a per-process override. For an existing redirected installation, point this file to the existing Notch data folder's `CodexEvents` directory and keep the bridge executable accessible at the path already registered in the hooks.

Windows hook commands use PowerShell's call operator (`& "C:\...\Notch.CodexBridge.exe"`). A quoted executable path by itself only prints that path and never runs the bridge. The installer upgrades that older command in place; Codex requires a fresh review of the changed hook definitions.

CompletionVerified enables only the documented definitive notify signal. It does not imply that the desktop has delivered an event: until the first event arrives, the UI continues to show setup required. If this Codex build does not deliver hooks/notify, activity remains unavailable while account allowance monitoring continues independently. The read-only `scripts/probe-codex-activity.ps1` can check whether an existing shared app-server supports a connection; it never starts a chat or reads transcripts.

References: [Codex hooks and trust](https://learn.chatgpt.com/docs/hooks), [native notify contract](https://learn.chatgpt.com/docs/config-file/config-advanced#notifications).
