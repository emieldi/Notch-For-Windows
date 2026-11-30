# Integration evidence

## Current revision — 2026-11-30

- Release compilation passed with zero warnings/errors. The last full suite covered 87 tests: 49 core, 13 integration, and 25 app cases. The quota simplification passed 3 focused UI checks and all 16 usage checks. The latest weather cleanup passed 6 focused app checks.
- The clock is slightly larger: 11-DIP text in a 68 × 22 pill. Clock-fit and curved-edge checks cover four times at 100–300% rendering scale.
- The hover is 320 DIPs wide and 126, 142, or 178 DIPs tall for zero, one, or two reported allowance windows. Only 5-hour and 7-day are shown, ordered consistently, with percentages and time-only countdowns. Titles use 12-DIP text, percentages 13, and countdowns 11. The repeated Codex heading/group labels, activity row, "remaining", and "Resets in" are omitted. Missing reset times show an em dash; expired times show 0m while retaining the provider's percentage. Full reset/stale context is available in tooltips. Active playback adds 48 DIPs. Paused or absent players contribute no row, artwork placeholder, or playback controls. If the selected player is paused while another player is active, the hover shows and controls that active session by ID.
- The weather card is a single 36-DIP row containing a condition icon, location, and temperature. It shares the Codex section's quiet-button style: transparent normally, grey only while hovered. The condition subtitle and feels-like/high/low/rain detail row have been removed from the hover. Clicking the card opens the full forecast. Cached/offline forecasts remain labeled; old hourly readings cannot appear as current conditions. The displayed reading and cache age refresh while hovering, without opening location permissions.
- Regression coverage includes missing and paused playback, correct targeting when another media source is selected, live native resizing on play/pause in animated and reduced-motion modes, and all zero/one/two-allowance layouts. Weather checks cover local-day boundaries, expired readings, missing measurements, offline labels, long city names, and explicit navigation. Latest hover renders at 100%, 150%, and 200%: `artifacts/weather-hover-ui-review`.
- Portable update: `artifacts/Notch-motion-win-x64.zip`.

## Motion revision — 2026-11-30

- Release compilation passed with zero warnings/errors. All 83 tests pass: 49 core, 13 integration, and 21 WPF UI cases. The UI suite was rerun after adding deferred keyboard focus for animated opening.
- The idle clock uses 9.5-DIP text in a 60 × 18 pill. Glyph fit and curved-edge containment cover four clock strings and renders from 100% to 300% scale. Renders: `artifacts/motion-ui-review`.
- The shell draws its antialiased silhouette directly and clips only the content viewport, removing the full-tree opacity mask. Native window dimensions stay stable while the shape morphs. Attached-window alpha symmetry, corner click-through, and partially covered curve pixels remain covered.
- Opening and closing share one interruptible transition clock. Outgoing content fades before its layout changes; incoming content fades in as the shell settles. Page reveals no longer move text, and the completion check no longer overshoots. Keyboard focus requested during opening is applied after the transition.
- Animated and reduced-motion regressions verify invisible content swaps, outgoing layout retention, final keyboard focus, and explicit collapse under a stationary pointer. Hover stays closed after explicit collapse until the pointer exits and returns. Existing hover stability and rapid reversal tests pass.
- The self-contained release passed native smoke checks at 192 DPI with production animations enabled and no diagnostic motion override: 520 × 390 expanded, 60 × 18 compact, three rapid reversals, and matching native hit regions. No music browser initialized. Report and attached-window renders: `artifacts/motion-smoke.json`, `artifacts/motion-smoke.expanded.png`, `artifacts/motion-smoke.compact.png`.
- All seven native display snapshots passed centering, screen containment, expected dimensions, DPI agreement, and clock fit on the currently connected 200% display, including automatic selection and missing-monitor fallback. Report: `artifacts/motion-displays.json`. Windows display settings were not changed.
- Portable release: `artifacts/Notch-motion-win-x64.zip`.
- The previous `Notch-black-win-x64` app is still running and its tray controls are not exposed to Computer Use. The update is packaged separately; exit the old instance through its tray menu before launching the updated app.

## Previous revision — 2026-11-27

- `scripts/build.ps1 -Locked` passed with zero build warnings/errors and 79 tests: 49 core, 13 integration, and 17 WPF UI tests.
- Idle clock: 72 × 22 DIPs, 10.5-DIP text. Clock renders cover 100–300%; all seven tabs and hover states cover 100%, 150%, and 200%. Current renders: `artifacts/ui-revision`.
- Hover is 320 × 240 and always exposes Codex activity/setup status and up to two reported allowance windows. Checked working, attention, stale, offline, and unavailable states, remaining percentages, countdown refresh, explicit navigation, and playback controls.
- Codex activity wins over concurrent music. Atomic inbox events update the actual WPF view model; completion and attention retain their existing rules. Ctrl+8 and invalid saved Files-tab selections are covered.
- Removed the Files UI and import/recovery service. Existing shelf copies, including unindexed copies, survive backup/restore.
- Found a live routing mismatch: the installed bridge pointed at the old packaged-AppData directory while the running app used normal LocalAppData. Startup now atomically repairs an installed pointer inside its data root and backs it up, without changing hook configuration or replaying old queued events.
- Packaged bridge/installer checks passed: existing callback preservation, idempotent installation, actual PowerShell hook execution, sanitized events, configured destination, and rejection of unsupported configuration.
- Packaged native smoke test passed at 200% DPI: 520 × 390 expanded, 72 × 22 compact, correct native hit profiles, and interrupted animation reversals. Report: `artifacts/compact-smoke-data/smoke.json`.
- Portable release: `artifacts/Notch-compact-win-x64.zip`. The previously running overlay has no closeable window through the available controls and remains running; exit it from the tray before starting this release. The installed bridge pointer was corrected separately for current live activity.

Earlier verification entries below describe previous releases.


## Primary displays, readable clock, and Codex logo — 2026-11-12

- Automatic placement resolves the current Windows primary display afresh. Display/DPI events are coalesced after WPF processes its DPI change, with a topology check for missed events. Moving to a monitor precedes querying its window DPI and applying centered pixel bounds. Placement follows [GetDpiForWindow](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-getdpiforwindow) and [WM_DPICHANGED](https://learn.microsoft.com/en-us/windows/win32/hidpi/wm-dpichanged); the older monitor-DPI query remains only in read-only diagnostic metadata.
- Smaller viewports uniformly scale the fixed panel content to fit the available logical display area. Six geometry regressions cover HD, 4K, portrait, and high-DPI displays. Normal panels keep their original dimensions when space permits.
- The idle pill is 100 × 32 with a 14-DIP semibold, tabular clock. All digits fit inside its curved silhouette; renders cover 100%, 125%, 150%, 175%, 200%, 250%, and 300%. The Codex navigation icon now uses the installed Codex logo asset, and tab padding keeps every label visible.
- Validation passes: 48 Core, 8 Windows/storage, and 15 WPF app tests (71 total). Lifecycle UI checks wait for inbox consumption and dispatch rather than relying on a fixed sleep. Renders: `artifacts/display-ui-review`.
- An isolated native test moved the window between the connected 3072 × 1920 / 200% display at negative coordinates and the 1920 × 1080 / 100% primary display. All nine expanded/clock snapshots passed DPI agreement, expected size, centering, containment, and clock-fit checks, including a missing-monitor fallback and restoring automatic primary mode. Report: `artifacts/display-smoke.json`. Windows' primary-monitor setting was not changed.

## Stable hover preview — 2026-11-11

- Hover dismissal now follows the pointer's screen coordinates instead of WPF `IsMouseOver`, which can change while the HWND resizes or preview children appear. The open preview retains its destination-sized hover area with a small edge tolerance; brief exits cancel correctly on return. Polling runs only during hover and stops when the pointer leaves, the panel opens, or Notch is hidden/suppressed.
- The content and shell layout are synchronized before applying a resized outline, and the controller owns corner interpolation during transitions. The expanded/compact content layout still stays fixed throughout the animation.
- All 14 WPF app regressions pass. New animated and reduced-motion cases hold an injected screen pointer over a real window through repeated enter/leave events and the one-second activity refresh, cross preview controls and edges, leave briefly and return, dismiss after a sustained exit, hover again, and open Tasks explicitly. These tests do not move the user's mouse.
- The published native smoke run at 200% DPI also passed three rapid outline reversals, final 520 × 390 / 72 × 22 sizing, corner click-through, and attached-window rendering checks. No browser was initialized. Report and native renders: `artifacts/hover-smoke.json`, `artifacts/hover-smoke.expanded.png`, and `artifacts/hover-smoke.compact.png`.

## Collapsed outline correction — 2026-11-10

- Reproduced the user's one-sided idle pill after a native expand/collapse at 200% DPI. Detached control renders had missed it: the opacity brush's relative viewport stretched with descendant drawing bounds even though the shell and geometry dimensions were correct.
- Both mask rectangles now use absolute local coordinates. The attached-window regression compares mirrored alpha coverage after real resizing at 100%, 150%, and 200% rendering scale. The native before/after renders are `artifacts/profile-before.compact.png` and `artifacts/profile-after.compact.png`; their smoke reports confirm identical 72 × 22 layout and 192 DPI, with the distorted outline corrected.
- Smoke diagnostics now save expanded and compact window renders and their layout metrics so future native-shape checks include the painted output as well as hit testing. All 12 WPF app regressions pass, including draft retention, popup removal, and playback action updates.

## Near-black shell and pill-only activity — 2026-11-10

- Release compilation completed with zero warnings/errors. All 61 tests pass: 41 Core, 8 Windows/storage, and 12 WPF app tests.
- The shell uses a near-black palette with the Windows high-contrast override retained. Its transparent HWND and painted curved opacity mask preserve antialiased edge coverage instead of clipping to an integer Win32 region. Tests verify transparent corners, partially covered curve pixels at 100%, 150%, and 200%, centered animation, rapid reversal, final sizes, and native click-through outside the pill.
- The separate activity popup has been removed. An isolated filesystem-inbox regression confirms working, editing, attention, completion, expand/collapse, and hide/show update the pill without creating a notification window.
- Hover Tasks and Notes navigate to their lists without creating entries. Tests also confirm opening Notes flushes and retains the existing draft. The hover playback glyph, tooltip, and accessible action now follow the selected session; Spotify and All players labels follow their respective sessions through playing, paused, and disconnected states.
- All eight tabs, note editors, hover controls, and activity pills were rendered and inspected at 100%, 150%, and 200%. Renders: `artifacts/black-ui-review`.
- SoundCloud uses the visual-hosted WebView2 control required by the transparent shell, following [Microsoft's WPF hosting guidance](https://learn.microsoft.com/en-us/microsoft-edge/webview2/platforms/wpf). Its profile and sign-in popup behavior are retained. Live user-account login and full-track playback remain outside these automated checks.
- The published self-contained app's isolated native smoke run at 200% DPI confirmed click-through corners in both sizes, three rapid reversals, 520 × 390 expanded / 72 × 22 compact bounds, and 760 × 560 SoundCloud browsing. No browser initialized before Music or after Spotify; SoundCloud initialized one view and loaded HTTP 200. Report: `artifacts/black-smoke.json`. Live desktop screenshot capture was unavailable because Computer Use app approval timed out; the WPF renders above were inspected directly.
- The exploratory 20-second idle sample after startup and rapid morphing measured 0.21% total-system CPU and 469 MiB app working set, higher than the preceding opaque shell's short sample. SoundCloud used another 615 MiB in browser helpers. These are short samples rather than a five-minute benchmark; the prior memory target remains unmet.

## Taskbar theme, responsive motion, and activity popup — 2026-11-09

- Locked build passes with zero warnings/errors; 41 Core, 8 Windows/storage, and 11 WPF tests pass (60 total).
- Native regression checks verify a fixed HWND size during outline interpolation, reversal while moving, and final compact bounds. The published smoke run at 200% DPI confirms concave hit regions, three rapid reversals, final 72 × 22 bounds, and no music browser initialization. Report: `artifacts/taskbar-smoke.json`.
- The activity popup remains open past six seconds, updates its existing window, does not activate, hides when expanded/hidden, returns when collapsed, and closes on confirmed completion.
- All tabs and hover content rendered at 100%, 150%, and 200%. The neutral taskbar palette, settings, and two-button hover row were visually inspected. Renders: `artifacts/taskbar-ui-review`.
- The bridge accepts an installed event destination to handle Windows package AppData redirection. The running updated app consumed synthetic events sent through its actual installed bridge; synthetic work was interrupted afterward. Live desktop hook delivery remains pending user review of the corrected hook definitions.
- Installer tests invoke the exact generated command through PowerShell, migrate the old quoted-path command in place, preserve other handlers and notify arguments, preserve an outer notification wrapper without a forwarding loop, and reject unsupported TOML before writing. Codex trust records were left unchanged.

Validated on Windows x64 10.0.26300, .NET SDK 10.0.403, installed `codex-cli 0.166.0-alpha.6`.

## Codex account

`scripts/probe-codex.ps1` ran against the installed executable with a private stdio connection. Initialization, `account/read`, `account/rateLimits/read`, and `account/usage/read` succeeded using its existing managed ChatGPT login. Daily token buckets and lifetime tokens were reported. No raw account response or authentication file was saved. No chat was created or resumed.

The installed executable's generated JSON schemas were inspected, including nullable metrics, per-group quota windows, Unix reset timestamps, optional account IDs and the daily date-only records. Generated schemas are reproducible and ignored in Git.

The sandbox prevented app-server startup; the successful test ran outside the sandbox at normal user privilege. This is a development sandbox distinction, not a requirement for Windows administrator access.

## Codex desktop activity

The documented hooks and external `notify` signal are implemented by the headless bridge. A separate account connection does not see desktop turns. Desktop hook delivery and definitive external completion are not yet demonstrated; production defaults to limited mode and never treats `Stop` as success. Hook installation is opt-in and reversible. Subagent payloads are rejected; raw contents are discarded.

## Official references checked

- [OpenAI app-server](https://learn.chatgpt.com/docs/app-server): handshake and read-only account methods.
- [OpenAI hooks](https://learn.chatgpt.com/docs/hooks): lifecycle payloads, subagent identifiers and Stop continuation.
- [OpenAI notify](https://learn.chatgpt.com/docs/config-file/config-advanced#notifications): external turn notifications.
- [Microsoft media sessions](https://learn.microsoft.com/en-us/uwp/api/windows.media.control.globalsystemmediatransportcontrolssessionmanager.requestasync): session discovery and capabilities.
- [Microsoft PDH](https://learn.microsoft.com/en-us/windows/win32/api/pdh/nf-pdh-pdhaddenglishcounterw) and [wildcard arrays](https://learn.microsoft.com/en-us/windows/win32/api/pdh/nf-pdh-pdhgetformattedcounterarrayw): language-neutral resource counters.
- [Microsoft DPI](https://learn.microsoft.com/en-us/windows/win32/hidpi/high-dpi-desktop-application-development-on-windows): per-monitor positioning.
- [Open-Meteo forecast](https://open-meteo.com/en/docs) and [geocoding](https://open-meteo.com/en/docs/geocoding-api): hourly Unix timestamps and selected-location time zones.
- [NVIDIA NVML](https://docs.nvidia.com/deploy/nvml-api/latest/api/group__nvmlDeviceQueries.html): existing installed GPU temperature API only.

Real Windows diagnostic and UI acceptance results are appended during release validation. Unexercised integrations are not counted as passing.

## UI redesign validation — 2026-11-08

- Release builds completed with zero compiler warnings/errors. The previous app was running and locking its original output; validation and publishing used separate artifact directories, without terminating that app.
- Automated regression results: 28 Core, 8 Windows/storage integration, and 3 WPF app tests pass (39 total). Coverage includes older settings adopting automatic location while retaining a saved city, denied/unavailable location fallback without prompting, returned weather timezone handling, exact clipboard values, browser-profile exclusion from backup, explicit hover action routing, full-width editor save flushing, and lazy browser creation.
- WPF layout renders were generated for all eight tabs at 100%, 150%, and 200%, plus hover and the note editor. Visual review corrected navigation scrollbars, a missing weather glyph, and doubled textbox padding that clipped the title. Render files are under `artifacts/ui-review` (ignored build artifacts).
- Native smoke execution on the installed 200% DPI display confirmed 520 × 390 expanded bounds, 72 × 22 idle bounds, and 760 × 560 opt-in Music bounds.
- No WebView2 views/processes were initialized before opening Music. Both Spotify and SoundCloud public pages then loaded with HTTP 200 using WebView2 Runtime 157.0.4341.42, with separate persistent service profiles.
- SoundCloud's initial direct-to-library URL returned unauthorized. The app now opens its public home page so sign-in can happen before library navigation. Reload/redirect handling retains the current page on canceled navigation and restores a browser after a failed load.
- In the latest isolated smoke run, after 10 seconds of warm-up, a 20-second sample measured approximately 0.11% total-system CPU and 235 MiB native process working set. Browser helpers used approximately 1,005 MiB after both full websites had been initialized. These are short exploratory measurements, not the original five-minute benchmark. The earlier 180 MiB native working-set target was not met.
- The smoke harness suppresses outside-focus/fullscreen dismissal only for its isolated diagnostic run, so another desktop app cannot invalidate size or loading checks. Production outside-click/fullscreen behavior remains enabled. Global shortcuts were already registered by the older running app and were not independently validated in this run.

### Remaining live acceptance

User-account login, private playlists, full-track playback, continued audio across collapse, login popups, native hover focus behavior, and actual mixed-monitor DPI transitions remain unverified. The automated scale renders do not replace those live checks. Windows location consent, a real location fix, and permission revocation need a live check; automated tests cover fallback policy and forecast parsing. No credentials were entered and no Windows privacy settings were changed during validation.

External service opening and Windows media-session controls remain available when an embedded service does not support the requested behavior. Browser profiles are intentionally excluded from backups; exports contain local content, shelf copies, and settings.

### Portable release check

The self-contained `artifacts/Notch-redesign-win-x64/Notch.exe` started successfully with an isolated data root and without DOTNET_ROOT. Its smoke run confirmed 520 × 390 expanded and 72 × 22 idle bounds, and zero browser initialization while Music was unused. The portable ZIP includes the app, bridge, .NET/WPF runtime, README, and integration/setup notes; it contains no database, settings, browser profiles, or test data.

The final `scripts/build.ps1 -Locked` workflow completed with zero warnings/errors and all 39 tests passing. Declaring the supported `win-x64` runtime identifier keeps normal development restoration and self-contained publication compatible with the same checked-in dependency locks.

## Intuitive UI and Spotify now-playing revision — 2026-11-08

This revision supersedes the earlier embedded Spotify integration. Spotify is a native now-playing view showing only track information, artwork, playback controls and progress from Windows media sessions. SoundCloud retains its optional browser.

- Final locked build: zero warnings/errors; 33 Core, 8 Windows/storage and 6 WPF app tests pass (47 total).
- New playback tests verify Spotify controls target Spotify even when Windows has selected another player, missing Spotify does not silently become unrelated audio, a browser source requires explicit selection and survives metadata refresh, and a seek is canceled when its source disappears. Timeline tests cover playing/paused state, future or missing update timestamps and duration limits.
- All eight tools were rendered at 100%, 150%, and 200%, including a playing-track Spotify fixture. Notes, hover and grouped settings were also rendered. Visual checks fixed dropdown display labels, empty-state contrast, needless empty-weather controls and inconsistent playback sliders.
- Native smoke testing at 200% DPI confirmed 520 × 390 regular bounds, 72 × 22 idle bounds and 760 × 560 SoundCloud browsing bounds. WebView2 count stayed zero after opening Spotify. SoundCloud then initialized exactly one browser and loaded HTTP 200.
- The short smoke sample measured approximately 0.05% total-system idle CPU and 239 MiB native working set; the SoundCloud browser used approximately 572 MiB after opening. These remain exploratory 20-second samples rather than the five-minute benchmark.
- Navigation now has visible text labels; main actions, search clearing, contextual no-results messages, Copy/Copied! feedback, file drop guidance, task menus, one-click city selection, remaining-allowance bars, keyboard shortcuts and grouped settings follow consistent patterns.
- Real Spotify transport operation depends on its Windows media-session support. Tests use controlled media sessions; live SoundCloud sign-in/playback, Windows location consent and mixed-monitor transitions retain the earlier unverified status. Existing content and old browser profiles are retained.

## Smooth shell and compact Codex activity — 2026-11-08

- Locked build succeeds with zero warnings/errors. 41 Core, 8 Windows/storage, and 9 WPF app tests pass (58 total).
- All eight tabs, note editors, and hover controls rendered at 100%, 150%, and 200%. Running, attention-needed, and completed pill states also rendered at all three scales. Visual review confirmed readable pill labels and the concave screen-edge shoulders.
- New tests cover generic-phase sanitization (no prompt or tool-input retention), priority across simultaneous chats, elapsed time, four-second success expiry, duplicate completion, exact draft/editor preservation, and shared symmetric profile geometry. An actual isolated filesystem inbox test confirms provisional Stop produces no success, definitive completion requests exactly one small animation, and no completion popup is requested.
- Desktop shared app-server proxy was unavailable in a read-only probe. Documented hooks/notify setup is supplied instead, with required user trust review and preservation of the existing notify handler. Actual desktop turn delivery remains a live acceptance check.
- Native Windows verification at 200% DPI confirmed the 520 × 390 expanded shell, 72 × 22 closed shell, matching native shoulder hit regions, and three rapid reversals. Intermediate widths of approximately 318, 289 and 241 DIP confirmed actual interpolation; the final bounds settled correctly. This run used the production On setting without a diagnostic override.
- The system animation preference was off. A separate native run confirmed the reduced-motion path. Settings now offers Follow Windows / On / Reduced; choosing On changes Notch only, and high contrast still suppresses motion.
- The isolated rapid-transition smoke run initialized zero browsers. Its exploratory 20-second idle sample measured about 0.68% total-system CPU and 332 MiB native working set after repeatedly expanding the full WPF tree. This is higher than the preceding short sample and is not a five-minute benchmark; the earlier memory target remains unmet.
- Portable bridge/installer checks passed using synthetic data: preserving an existing notify command and its argument list, merging existing hooks, idempotent reinstall, settings retention, sanitized events, harmless Stop output, callback forwarding, and refusing unfamiliar TOML before any changes.
