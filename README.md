# Windows Notch

A small native Windows 11 overlay with seven permanent tools. The agreed specification and implementation record are in [PROJECT_PLAN.md](PROJECT_PLAN.md).

Requires Windows 11 24H2 or newer, x64. Releases are self-contained and run as a normal user. No driver or administrator helper is installed.

Development: install .NET 10 SDK (pinned in `global.json`), then run `./scripts/build.ps1`. A workspace-local SDK in `.tools/dotnet` is detected automatically. Run `./scripts/publish.ps1` to create the portable x64 release.

The build script uses `artifacts/build`, so a running older build does not lock the new output. The portable release is `artifacts/Notch-island-win-x64.zip`; extract the whole folder, quit the existing Notch from its tray menu, and launch the new `Notch.exe`.

The automatic display setting follows Windows' current primary monitor after docking, reconnecting, changing resolution, or changing scale. Panels fit within smaller displays. The idle clock uses 11-DIP text in a 68 × 22 pill, and the Codex tab uses the Codex logo.

The normal panel is 520 × 390 with seven labeled top tabs. The 320-wide hover preview fits its contents: 126–178 DIPs tall without playback, plus 48 DIPs while a player is actively playing. Paused or absent music leaves no empty row. The allowance section shows only 5-hour and 7-day, remaining percentages, countdowns, and progress bars in larger text. Repeated Codex labels, activity metadata, and the countdown prefix are omitted. Shortcuts open your task and note lists. Its weather card is a single row with a condition icon, location, and temperature; click it for the full forecast. Cached forecasts are labeled. The full Codex overview remains available by clicking the allowance section, and activity remains in the closed pill. Spotify shows only the current track, artwork, playback controls and a draggable progress bar from Windows media sessions. Start a song in the Spotify app; no Spotify browser or service login is needed in Notch. For Spotify in a browser, explicitly choose that player under the source picker. SoundCloud retains its browser view and optional larger browsing mode. Microsoft Edge WebView2 Runtime is required only for SoundCloud browsing.

Weather uses Windows location after permission is requested from the expanded app. Change location provides a manual city fallback. Browser cookies and sessions stay in the app-owned `Browser` folder and are excluded from Notch backup exports.

Shortcuts: Ctrl+Alt+Space opens/collapses; Ctrl+Alt+Backspace hides/restores; Ctrl+1…7 selects tabs; Escape collapses. Right-click the tray icon for settings or exit. Startup at login is opt-in.

All content lives in `%LocalAppData%/Notch`. Notes do not synchronize with Sticky Notes. The Files tool has been removed. Existing shelf copies remain in the data folder and continue to round-trip through backups. Account usage belongs to the connected Codex account, not a specific chat. Missing integrations are labeled unavailable.

Quick actions: Ctrl+N creates a note/snippet, or focuses task entry in the current tool. Ctrl+F searches notes/saved text, and Ctrl+S flushes local edits. Tasks that exceed one line show an Open full task button for a wrapping editor with autosave; the task actions menu also offers Open full task. Search fields have a clear button. Saved text shows Copied! after copying. Settings are grouped and Save and close validates edited fields.


The near-black shell morphs between the pill, hover preview, expanded panel, and notifications with a damped spring and overlapping content transitions. Rapid reversals continue from the visible shape. Hover recovers automatically if a native resize loses a mouse event. Hover offers Tasks and Notes shortcuts without creating entries. Playback buttons show Pause while playing and Play while paused. Windows reduced-motion and high-contrast settings are respected. Codex activity shows its current phase and elapsed time in the closed pill. Codex activity takes priority over music; a small music dot indicates concurrent playback. Verified completion and input requests morph into temporary notices within the notch. Allowance warnings identify the limit, remaining percentage, and reset time; critical warnings say “limit almost reached.” Click a notice to open the Codex overview, or dismiss it with ×. Notices pause while hovered, and input requests take priority over allowance warnings. See [Codex activity setup](docs/CODEX_SETUP.md) for the one-time hook review.

The Animations setting offers Follow Windows, On, and Reduced. New installations follow Windows; On enables motion for Notch alone without changing the system setting. High contrast still suppresses movement.

Codex counts the current turn of each chat. A new turn retires an older turn even if its stop callback was missed, and delayed callbacks cannot reactivate it. Running status expires to unconfirmed after five minutes without a fresh activity signal; this never produces a success notification. Actual stop and completion callbacks clear running status normally.
