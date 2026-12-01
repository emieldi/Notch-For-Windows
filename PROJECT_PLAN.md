# Windows Notch — Complete Development Blueprint

Current revision: seven tools; see the final section dated 2026-11-27. Earlier feature specifications below are historical where superseded.

## 1. Summary and confirmed requirements

Create a sleek Windows desktop notch inspired by [AWNA](https://www.reddit.com/r/windowsapps/comments/1wox22m/i_made_a_minimalist_windows_notch_app_with_a_file/), with a small footprint, smooth expansion, and local productivity tools.

This blueprint replaces the earlier version and includes the new **Codex overview, token activity, reset countdowns, and allowance warnings**.

**Canonical document:** `C:\Users\Emiel\Documents\notch\PROJECT_PLAN.md`. Saved from the supplied `PLAN.md` on 2026-11-06. The original supplied file is retained.

| Area | Confirmed behavior |
|---|---|
| Position | Top center of the selected monitor |
| Closed notch | Very small; shows only the time when nothing is active |
| Browser overlap | Small overlap accepted; provide an immediate hide shortcut |
| Opening | Hover preview; click or shortcut opens the full panel |
| Notes | Local notes and an Open Sticky Notes shortcut |
| Tasks | Simple persistent to-do list |
| Music | Spotify current track, SoundCloud browsing, and other Windows playback controls |
| Codex | Desktop activity, completion popups, permanent overview tab, and usage warnings |
| Weather | Automatic Windows location, cached hourly forecast, manual city fallback |
| Performance | CPU, RAM, GPU, disk, network, and available temperatures |
| Plakbord | Manually saved text and numbers organized with tags |
| Files | Temporary shelf containing independent local file copies |
| Administrator access | No elevation prompts, privileged helper, or driver installation |
| Language | English |
| Storage | Local content; external requests for weather, Codex account usage, and embedded music services |
| Usage alerts | At 75% and 90% of allowance used; no fast-usage alerts |

The expanded panel contains eight permanent tabs:

**Notes · Tasks · Music · Codex · Weather · Performance · Plakbord · Files**

Exclude calendars, timers, screenshots, voice input, app launchers, cloud synchronization, ChatGPT monitoring, and Antigravity monitoring from version one.

## 2. Interface and feature specifications

### 2.1 Appearance

Use a restrained dark interface. Current shared theme values:

| Element | Default |
|---|---|
| Shell | Near-black `#111318` |
| Inner surfaces | `#1B1F27` |
| Primary text | `#F2F3F6` |
| Secondary text | `#9DA6B7` |
| Borders | White at approximately 8% opacity |
| Accent | Muted blue |
| Warning | Soft amber |
| Critical | Muted red |
| Success | Soft green |
| Font | Segoe UI Variable, falling back to Segoe UI |
| Icons | Consistent monochrome vectors |

Use an opaque shell, subtle shadows, rounded corners, and short transitions. Avoid decorative continuous animations, bright gradients, and excessive cards.

### 2.2 Notch states and dimensions

Measurements are device-independent pixels.

| State | Initial dimensions | Content |
|---|---|---|
| Idle | 72 × 22 | Local time |
| Active | Approximately 96 × 24; maximum 132 × 24 | Activity indicator |
| Hover preview | 320 × 168 | Music controls, weather, active Codex status, and quick actions |
| Expanded | 520 × 390 | Eight tabs across the top |
| Music browsing, opt-in | 760 × 560 | Larger embedded service view; resets on collapse or leaving Music |
| Notification | Maximum 300 × 72 | Completion or allowance warning |

Anchor the notch to the top center of the selected monitor. Expand downward without moving its horizontal center.

Use one top row of eight equal-width icon tabs, with accessible names, tooltips, visible selection, and keyboard shortcuts. Show the selected tool title below. Keep main content scrollable. The shell is opaque and uses native rounded clipping so standard WebView2 can render within it.

Default to the primary monitor. Remember monitor selection and fall back to the primary monitor if the selected display disappears.

Do not reserve screen space or resize maximized applications.

### 2.3 Interaction

- Show the preview after a 300 ms hover.
- Close it 350 ms after leaving the notch and preview.
- Preview and notification windows never take keyboard focus.
- Click or press `Ctrl+Alt+Space` to open the full panel.
- Clicking outside collapses it.
- `Esc` dismisses menus or dialogs before collapsing.
- Preserve editor contents and the selected tab.
- Keep the panel stable during editing, selection, and dragging.
- Use approximately 180 ms expansion and 140 ms collapse transitions.
- Respect reduced-motion settings.

Shortcuts:

| Shortcut | Action |
|---|---|
| `Ctrl+Alt+Space` | Open or collapse |
| `Ctrl+Alt+Backspace` | Hide or restore |
| `Ctrl+1` through `Ctrl+8` | Select a tab while expanded |

Allow shortcut changes and report registration conflicts.

Closed-state priority:

1. Codex needs attention.
2. Codex is running.
3. Music is playing.
4. Idle clock.

When Codex and music are active together, show the Codex indicator and a small media dot. Expose both in the preview.

Paused music stops counting as active after 15 seconds.

Usage bars belong in the Codex tab. Hover prioritizes actionable music/weather and active Codex status. Usage details do not enlarge the closed notch. Allowance warnings appear as temporary popups.

### 2.4 Notes

Use a searchable list leading to a full-width editor. New notes focus their title. Keep pinning available and put Delete/Open Sticky Notes in an overflow menu.

Provide:

- Create, rename, edit, pin, search, and delete.
- Plain-text multiline editing.
- Pinned-first sorting, followed by most recently edited.
- Autosave after 350 ms of inactivity.
- Save flushing when switching notes, collapsing, or exiting.
- Visible save failures with editor contents retained.
- Confirmation before deletion.

Include **Open Sticky Notes**. Discover its installed Windows application registration; handle absence with a clear message and Microsoft Store link.

Local notes remain independent of Windows Sticky Notes. Do not modify its private database or imply synchronization. Microsoft documents Sticky Notes’ own synchronization separately. [Microsoft documentation](https://support.microsoft.com/en-us/windows/apps/stickynotes/see-your-sticky-notes-on-other-devices-and-the-web)

### 2.5 Tasks

Keep a persistent quick-add field, readable inline-editable rows, and a collapsed completed section with a count. Put ordering and deletion in each row menu.

Support:

- Add with Enter.
- Edit text.
- Complete or reopen.
- Reorder active tasks.
- Collapse completed tasks.
- Delete individual tasks.
- Confirmed Clear completed.

Exclude reminders, recurrence, subtasks, and external task accounts.

### 2.6 Music

Music contains Spotify, SoundCloud, and All players sections. Remember the selected section.

Spotify is now-playing only: show the current track, artist, artwork, playing/paused state, previous/play-pause/next, and a draggable progress bar. Read Windows media sessions; never create a Spotify browser. Prefer an actual Spotify session. Do not guess that generic Chrome/Edge audio is Spotify; offer an explicit browser source picker when no native Spotify source exists. Keep a chosen browser source across metadata updates and clear it when removed.

Playback controls target the displayed session ID, independent of Windows' currently selected player. Unsupported actions are disabled. Estimate timeline movement from the last reported update while playing and clamp to duration. Commit seeks on release/key completion; if the selected session disappeared or changed during dragging, cancel the seek. Spotify and All players stay at 520 × 390.

SoundCloud retains its signed-in website in standard WPF WebView2 with a separate persistent profile. Initialize it only when SoundCloud is actually opened, keep playing audio alive across collapse, suspend inactive nonplaying pages and dispose at exit. Exclude Browser profiles from backups. Retain owned sign-in popups, 760 × 560 opt-in browsing, and Open SoundCloud in browser as fallback. Leaving SoundCloud restores the compact panel. Do not create a streaming backend or developer-account flow.

All players exposes other Windows media sessions with friendly source/track labels. Hover keeps native playback controls. Control support depends on the source application's Windows integration.

### 2.7 Codex: permanent overview and hover preview

The **Codex tab is always present** in the expanded navigation. It remains useful when no prompt is running.

Default to a small connection row, the two most constrained allowance windows (remaining percentage and reset), and up to three active or attention-needed chats. Place all other quota windows and the following detailed information inside a collapsed Details section:

| Area | Contents |
|---|---|
| Header | Connection state, account/workspace identity when available, last successful sync |
| Allowances | One progress row per available quota window, used/remaining percentage, reset countdown |
| Token activity | Reported daily activity, seven-day chart, available lifetime total |
| Activity | Running chats, elapsed time, needs-attention states, recent completions |

Use compact typography, thin progress bars, and restrained warning colors.

#### Token activity and allowance are distinct

Raw token activity describes consumption. Plan allowance describes how close the account is to a usage limit.

Do not derive “tokens remaining” by multiplying a percentage by a guessed token budget.

The official app-server documentation provides account usage summaries, optional daily token buckets, and quota windows with reset timestamps. These capabilities must be verified against the installed Codex version and account. [Official OpenAI documentation](https://learn.chatgpt.com/docs/app-server)

Display:

- Latest reported daily token count, with its date.
- Seven-day token activity chart when daily buckets are available.
- Seven-day total only when the required buckets are present.
- Lifetime tokens when provided.
- Explicit Unavailable or Not reported states for missing metrics.

Keep account totals labeled **Account usage**. Do not imply they measure desktop-only activity or the currently running chat.

Use the provider’s reported calendar dates for daily buckets. Do not silently reinterpret date-only records into a different time zone.

#### Allowance overview

For each available quota window, show:

- Provider label, or a label derived from the returned duration.
- Percentage used.
- Percentage remaining.
- A progress bar.
- Relative reset time, such as `Resets in 2h 18m`.
- Absolute reset time on hover or in a detail row.

Show common five-hour or weekly windows only when the returned data actually identifies them. Do not hardcode those durations.

Support multiple quota groups, with the most constrained group first.

If a percentage is present but reset time is missing, show the percentage and **Reset time unavailable**.

When a reset countdown reaches zero, refresh the provider. Do not assume the allowance has replenished until a fresh response confirms it.

#### Hover preview

Show a 320 × 168 nonactivating panel after 300 ms. Include cached local weather, now-playing information and supported previous/play-pause/next controls, plus Codex running or needs-attention status only when active.

Quick actions: New task opens Tasks and focuses its input; New note opens Notes, creates a note and focuses its title; Copy saved opens a menu containing up to five pinned snippets. Copy and media actions must not expand the notch or take keyboard focus. Weather and music links explicitly open their matching tabs. There is no whole-preview click handler.

Keep the preview open while its snippet menu is open; close 350 ms after leaving both. Hover must never request location permission, start music browser processes, or make new network requests.

#### Allowance warnings

Use two configurable thresholds, initially:

| Threshold | Severity | Example |
|---|---|---|
| 75% used | Warning | “Codex allowance: 75% used. Resets in 2h 18m.” |
| 90% used | Critical | “Codex allowance nearly used: 10% remaining. Resets at 23:40.” |

Rules:

- Trigger on fresh provider data.
- Notify once per threshold per quota window.
- Persist notification state across app restarts.
- If usage jumps directly above 90%, show only the critical popup and mark both thresholds handled.
- Group simultaneous window warnings into one popup.
- Keep the stronger warning visible in the Codex tab while applicable.
- Use approximately six seconds for warning popups.
- Do not take focus or make a sound by default.
- Clicking a warning opens the Codex tab.
- Do not interrupt or stop Codex work.
- Do not alert from stale cached data.
- A reset-time correction must not cause repeated warnings for the same window.
- Rearm thresholds after a confirmed new quota window.
- During fullscreen or lock, defer popups; refresh before presenting any pending warning.
- Provide a warnings on/off setting and threshold controls.
- Require `0 < warning threshold < critical threshold < 100`.

No fast-consumption warnings, token-per-minute alarms, spending estimates, or automatic limit resets are included.

### 2.8 Codex integration implementation

Keep activity detection separate from account usage retrieval.

#### Activity adapter

Use a headless executable, **Notch.CodexBridge**, to receive lifecycle events and emit sanitized local status events.

Official hooks include prompt submission, approval requests, stopping, and interruption. A Stop hook can be followed by continuation, so it is not definitive proof of completion. [Official hook documentation](https://learn.chatgpt.com/docs/hooks)

Verify the desktop build’s external turn-completion notification support before using it as the final signal. [Official notification documentation](https://learn.chatgpt.com/docs/config-file/config-advanced)

Normalized event fields:

```text
schemaVersion
eventId
source
sessionId
turnId
occurredAtUtc
eventKind
```

Write one event per file using atomic finalization. Consume events idempotently.

Do not retain prompts, assistant responses, tool arguments, credentials, or transcript contents.

State mapping:

| Event | Result |
|---|---|
| Prompt submitted | Running |
| Model/tool activity | Running; cancel provisional stop |
| Permission request | Needs attention |
| Confirmed completion | Ready; one popup |
| Stop alone | Settling |
| Interrupt | Interrupted; no success popup |
| Unexpected disconnection | Unknown |
| Missing/untrusted hooks | Setup required |

Track sessions and turns independently. Do not let subagent completion finish the parent chat.

If definitive desktop completion cannot be observed, use the explicit limited-mode message **“Codex stopped — check app”** rather than inventing success.

#### Usage adapter

Create a separate **Codex account usage client** using the documented app-server interface.

Implementation requirements:

- Discover the supported local Codex executable, with a user-selectable path if discovery fails.
- Start one headless stdio connection while usage monitoring is enabled.
- Initialize the connection and check account availability.
- Delegate credential management to Codex.
- Never parse or copy authentication files into the notch.
- Use documented account information, allowance, and usage reads.
- Do not create, resume, steer, or run chats.
- Do not invoke credit consumption or account-changing methods.
- A separate account client must not be assumed to receive the desktop app’s live thread events.

Reuse an available managed login where supported. Otherwise show **Connect Codex usage** and use the supported sign-in flow. Do not require an API key for subscription allowance monitoring.

Keep activity monitoring usable when account usage is unavailable.

Refresh policy:

| Data | Refresh |
|---|---|
| Quota windows | Every 60 seconds while monitoring is enabled |
| Token activity | Every five minutes |
| Opening Codex tab | Refresh if cached quota data is older than 30 seconds |
| Reset reached | Request a fresh allowance snapshot |
| Manual refresh | Debounced to avoid repeated requests |

Use a short request timeout and bounded retry backoff. Show cached values with timestamps during temporary failures. Mark allowance data stale after five minutes without a successful refresh.

Account changes must clear the visible previous account’s data and switch to separately scoped caches and alert state.

### 2.9 Weather

Default to automatic location through Windows.Devices.Geolocation. Request Windows permission only while the expanded app is foregrounded, never from hover or a background poll. Keep the panel stable during the permission request. After consent, locate at startup, resume, and the existing 30-minute refresh interval. Use a one-shot fix with bounded timeout; no continuous GPS tracking or IP-geolocation service.

Retain the saved manual city and last successfully fetched automatic location as fallbacks. Keep cached weather visible when offline and label failures/stale values. If location is denied or unavailable, offer Use my location, Windows location settings, and city search behind Change location. Selecting a city explicitly switches to manual mode.

Open-Meteo resolves the automatic coordinates' timezone; persist its returned IANA timezone rather than assuming the PC's timezone. Display Current location, temperature, conditions, feels-like temperature, rain probability, wind, the next six hours, and selectable dates through the next six days. Preserve provider-local dates across daylight saving.

Defaults remain Celsius, km/h, millimeters, and 24-hour time. Forecasts refresh every 30 minutes and become stale after two hours. Retain Open-Meteo/GeoNames attribution.

### 2.10 Performance and temperatures

Show CPU, RAM, GPU, disk throughput, network throughput, and available temperatures.

- Sample once per second while the Performance tab is visible.
- Keep 60 seconds of history in memory.
- Stop sampling when the tab is hidden.
- Reset baselines after sleep or counter recreation.
- Use language-neutral Windows counter access. [Microsoft PDH documentation](https://learn.microsoft.com/en-us/windows/win32/api/pdh/nf-pdh-pdhaddenglishcounterw)
- Aggregate GPU process counters per adapter and engine; display the busiest engine rather than adding unrelated engine percentages.

Temperature provider order:

1. Existing LibreHardwareMonitor WMI provider.
2. Supported NVIDIA GPU temperature through installed NVML.
3. Unavailable.

No sensor-driver installation, administrator prompt, or elevated helper is allowed.

Some sensors require privileges, so complete temperature coverage is not guaranteed. [LibreHardwareMonitor documentation](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor), [NVIDIA NVML documentation](https://developer.nvidia.com/management-library-nvml)

Do not substitute a generic ACPI thermal zone for CPU package temperature. Missing data must never appear as zero.

### 2.11 Plakbord

Use full-width searchable rows with a primary Copy button and exact-value preview. Save clipboard creates a separate snippet directly, without changing an existing value. Editing opens a full-width editor; tags/filter controls are optional expanders. Pinning makes snippets available in hover.

Store snippets with title, text value, tags, pinned state, and timestamps.

Support creation, editing, explicit paste, tag management, search, tag filters, copying, pinning, and deletion.

Preserve values exactly, including leading zeroes, spaces, punctuation, and line breaks. All values are strings.

Sort pinned entries first, then recently modified.

Do not monitor clipboard history automatically.

### 2.12 File shelf

Copy dropped real files into app-owned storage.

Support multiple files, progress, cancellation, file icons, size, opening, revealing, copying, outward dragging, removal, and confirmed clearing.

Defaults:

- 512 MiB per file.
- 2 GiB total.
- 200 entries.
- No automatic expiry.

Files survive app restarts and deletion of their originals.

Use unique storage directories so identical filenames remain independent. Finalize database entries only after successful copies. Clean up partial imports after failure or cancellation.

Outward dragging copies the shelved file and retains the shelf item.

Reject folders and unsupported virtual attachments clearly in version one. Removing a shelf item must never delete its original.

## 3. Architecture, setup, and persistence

### 3.1 Technology

Use **C#, .NET 10 LTS, WPF, and MVVM**. [WPF documentation](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/overview/), [.NET support information](https://learn.microsoft.com/en-us/dotnet/core/releases-and-support)

| Concern | Choice |
|---|---|
| UI | WPF and custom XAML styles |
| View models | CommunityToolkit.Mvvm |
| Database | Microsoft.Data.Sqlite |
| Windows APIs | WinRT and narrow Win32 interop |
| HTTP/JSON | HttpClient and System.Text.Json |
| WMI | System.Management |
| Tray | Windows Forms NotifyIcon |
| Tests | xUnit |
| Release | Self-contained Windows x64 folder packaged as ZIP |

Target Windows 11 24H2 or newer, x64.

Use `net10.0` for independent logic and `net10.0-windows10.0.26100.0` for Windows projects.

Inspection found an empty Git repository, an x64 Windows build 26300 system, an Intel i7-12700H, Git, and .NET runtimes. No .NET SDK was installed.

### 3.2 Prerequisites

1. Install a serviced .NET 10 x64 SDK.
2. Verify it with `dotnet --info`.
3. Use Visual Studio with the .NET desktop workload or a C# editor and SDK.
4. Verify Windows targeting references and NuGet restoration.
5. Verify the installed Codex desktop and app-server capabilities.
6. Keep the requested media services available for compatibility testing.
7. Pin the working SDK, stable package versions, and dependency locks.

No web frontend framework, hosted backend, Python runtime, or streaming-service developer account is required.

### 3.3 Solution structure

```text
notch/
  PROJECT_PLAN.md
  README.md
  Notch.sln
  global.json
  Directory.Build.props
  Directory.Packages.props
  src/
    Notch.App/
    Notch.Core/
    Notch.Infrastructure.Windows/
    Notch.CodexBridge/
  tests/
    Notch.Core.Tests/
    Notch.Integration.Tests/
  docs/
    decisions/
    validation/
  scripts/
    build.ps1
    publish.ps1
```

Responsibilities:

- **App:** UI, view models, navigation, theme, composition.
- **Core:** models, state transitions, warning rules, contracts.
- **Infrastructure.Windows:** storage, Windows integrations, media, weather, metrics, Codex account transport.
- **CodexBridge:** sanitized activity events.

Views must not directly perform SQL, HTTP, native calls, or app-server requests.

### 3.4 Internal interfaces

Include focused contracts for:

- Media sessions.
- Codex activity.
- Codex account usage.
- Usage-warning evaluation.
- Weather and location search.
- Performance sampling.
- Temperature providers.
- File shelf.
- Content repositories.
- Overlay placement and hotkeys.
- A controllable clock.

The normalized Codex usage snapshot contains account scope, available quota windows, reported token activity, successful-fetch timestamps, and availability.

Keep usage alerts independently testable from the transport and UI.

No public network API is needed. Local Codex activity events use a versioned schema.

### 3.5 Windows behavior

- Normal-user `asInvoker` manifest.
- Borderless topmost notch without a taskbar button.
- Actual window bounds closely match the visible interface.
- Transparent regions do not intercept clicks in other apps.
- Per-monitor DPI awareness.
- Support negative monitor coordinates and display reconnection.
- Hide over fullscreen video, games, and presentations.
- Keep ordinary maximized Chrome visible beneath the notch.
- Suspend UI notifications and metrics while locked.
- Restore cleanly after sleep.
- One instance per Windows user.

Tray menu: Open, Hide/Show, Settings, Exit.

Launch at login is disabled initially; enabling it uses a current-user startup shortcut.

### 3.6 Local data

Store data under `%LocalAppData%\Notch`:

```text
notch.db
settings.json
Shelf/
CodexEvents/
Backups/
Logs/
```

Database entities:

- Notes.
- Tasks.
- Snippets, tags, and associations.
- Shelf metadata.
- Weather cache.
- Consumed Codex event IDs.
- Account-scoped usage cache.
- Account-scoped allowance-warning state.

Use GUID identifiers, UTC timestamps, parameterized SQL, foreign keys, WAL, serialized writes, and transactional numbered migrations.

Write settings atomically.

Persist warning state so restarting the app does not repeat an already delivered allowance warning.

Keep migration backups and seven daily database backups. Provide manual export/import including shelf contents.

Logs must omit note contents, snippet values, clipboard contents, credentials, and Codex conversation text.

## 4. Development sequence

### Milestone 0 — Save the specification

- Save this complete blueprint as `PROJECT_PLAN.md`.
- Create `codex/windows-notch`.
- Add README, ignore rules, SDK pinning, and package configuration.
- Record all accepted defaults and exclusions.

**Exit:** the repository contains a clear implementation reference.

### Milestone 1 — Validate integrations

Build small diagnostic components to verify:

- Overlay placement, Chrome overlap, and DPI.
- Media compatibility.
- Non-admin performance counters and temperature availability.
- Codex lifecycle and confirmed completion.
- Account allowance and token activity access.
- File drag-in and drag-out.

Record actual versions and limitations.

**Exit:** every integration has a demonstrated path or the explicit unavailable/limited behavior defined above.

### Milestone 2 — Application foundation

- Create production and test projects.
- Add dependency injection, lifecycle, manifests, tray, shortcuts, and single-instance handling.
- Implement settings, storage, and migrations.

**Exit:** reliable startup, exit, restart, and settings restoration.

### Milestone 3 — Notch shell

- Implement compact, preview, expanded, and popup states.
- Add eight-tab navigation.
- Implement focus rules, hover timing, animations, and reduced motion.
- Add monitor selection and fullscreen handling.

**Exit:** the shell already feels smooth and unobtrusive.

### Milestone 4 — Local tools

- Notes and autosave.
- Sticky Notes shortcut.
- Tasks.
- Plakbord.
- Persistence failures and export/import.

**Exit:** local content survives restart without formatting loss.

### Milestone 5 — File shelf

- Drag preview.
- Copy progress and cancellation.
- Storage limits and duplicate names.
- Outward dragging.
- Recovery and cleanup.

**Exit:** shelved copies remain usable independently of originals.

### Milestone 6 — Music

- Session discovery.
- Selection and controls.
- Metadata and artwork.
- Compact and hover states.
- Subscription/resource cleanup.

**Exit:** controls reliably target the chosen session.

### Milestone 7 — Codex activity

- Bridge and event consumption.
- Session/turn tracking.
- Reversible hook setup.
- Completion and attention notifications.
- Limited-mode diagnostics.

**Exit:** real desktop work is observed without false success notifications.

### Milestone 8 — Codex overview and warnings

- Implement account transport and capability checks.
- Add allowance cards and reset countdowns.
- Add reported token totals and seven-day chart.
- Add activity list and preview summary.
- Implement 75% and 90% warnings.
- Persist deduplication and reset handling.
- Add refresh, stale, disconnected, and account-switch states.

**Exit:** real account data is displayed accurately, warnings fire once per window, and the small closed notch is preserved.

### Milestone 9 — Weather and performance

- City search and forecasts.
- Day selection and caching.
- Resource collectors and graphs.
- Temperature provider chain.
- Sampling suspension and resume.

**Exit:** correct dates, honest availability states, and low background overhead.

### Milestone 10 — Polish and release

- Audit typography, spacing, accessibility, and empty states.
- Run automated and manual acceptance checks.
- Measure CPU and memory.
- Publish the app and bridge.
- Package a complete self-contained x64 ZIP.
- Document setup, Codex connection, backups, limitations, and removal.

Initial updates use manual replacement of the application folder. Automatic updating and signed installers require a separate distribution plan.

Verification commands after scaffolding:

```powershell
dotnet restore Notch.sln
dotnet build Notch.sln -c Release --no-restore
dotnet test Notch.sln -c Release --no-build
dotnet run --project src/Notch.App/Notch.App.csproj
```

Publish without trimming or single-file bundling initially:

```powershell
dotnet publish src/Notch.App/Notch.App.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -p:PublishTrimmed=false -o artifacts/win-x64
```

Publish and include the bridge alongside the application.

## 5. Tests, acceptance, and defaults

### Automated tests

| Area | Required scenarios |
|---|---|
| Shell | Activity priorities, hover cancellation, focus, popup expiry |
| Activity | Duplicate and late events, simultaneous chats, interruption, continuation |
| Usage | Missing metrics, multiple windows, account switch, stale data, malformed responses |
| Warnings | Crossing 75%, crossing 90%, jumping above both, restart deduplication, grouped warnings |
| Resets | Confirmed reset, corrected reset timestamp, countdown expiry without fresh data |
| Storage | Migrations, failed saves, restart recovery |
| Snippets | Leading zeroes, Unicode, multiline values, tags |
| Files | Failed/cancelled copies, duplicate names, limits, partial cleanup |
| Weather | Midnight, selected day, daylight saving, offline cache |
| Metrics | Initial samples, counter resets, missing providers, resume |
| Media | Session removal, unsupported controls, metadata replacement |

Use fake providers and a controllable clock for business logic. Keep real Windows integration checks separate.

### Manual acceptance

- [ ] Idle notch shows only time.
- [ ] Hide shortcut restores access to covered Chrome content.
- [ ] Hover never steals focus.
- [ ] Eight permanent tabs are accessible.
- [ ] Codex overview remains present when no chat is running.
- [ ] Hover preview provides explicit playback, weather, Codex activity and quick-action controls without stealing focus.
- [ ] Account token totals are not labeled as desktop-only or current-chat totals.
- [ ] Missing token counts and reset times are shown honestly.
- [ ] Both relative and absolute reset times are correct.
- [ ] 75% and 90% warnings appear once per applicable window.
- [ ] Restarting does not repeat handled warnings.
- [ ] Stale data cannot trigger new warnings.
- [ ] Reset expiry does not fabricate replenished allowance.
- [ ] Codex interruption and continuation cannot produce false completion.
- [ ] Local content survives restart.
- [ ] Shelved files remain usable after original deletion.
- [ ] Removing shelf entries preserves originals.
- [ ] Requested media services have documented compatibility results.
- [ ] Weather follows the selected city and date.
- [ ] Unsupported sensors display Unavailable.
- [ ] No administrator prompt appears.
- [ ] Fullscreen, lock, resume, and mixed-DPI monitors work.
- [ ] Packaged release runs without a separately installed .NET runtime.

### Performance targets

Measure a Release build on the user’s PC:

- Idle notch CPU below 0.5% of total system CPU over five minutes.
- Target native notch-process working set below 180 MiB; report lazily started WebView2 processes separately. Embedded browsing adds memory beyond this native target.
- Measure and report the connected Codex helper’s memory separately and in the combined total.
- No performance sampling while its tab is hidden.
- No continuous idle animation.
- No HTTP, file, sensor, or account requests on the UI thread.
- No duplicate Codex account processes.
- Cached navigation should feel immediate.

### Completion and handoff

Deliver:

- Saved and updated Markdown blueprint.
- Complete source solution.
- Build and publish scripts.
- Self-contained x64 release ZIP.
- Setup and troubleshooting instructions.
- Media and Codex compatibility records.
- Performance measurements.
- Explicit temperature and integration limitations.

Defaults remain: local storage, no admin access, independent notes, copied shelf files with manual removal, account-scoped Codex metrics, 75%/90% allowance alerts, and no fast-usage warnings.

## 6. Implementation record (2026-11-06)

The repository was empty except for the supplied PLAN.md. No applicable AGENTS.md was found. Branch: codex/windows-notch.

User clarification: occasional one-time administrator approval during setup is acceptable; repeated startup prompts are not. Runtime remains asInvoker. No privileged helper or sensor driver has been added.

- Milestone 0: complete. Full canonical blueprint saved, README, SDK pin, central packages, dependency locks, solution and build script added.
- Milestone 1: in progress. Installed workspace-local official .NET SDK 10.0.403 without a machine-wide install. Read-only app-server probe succeeded against installed Codex 0.166.0-alpha.6 with managed ChatGPT login. Quota windows, daily token buckets and lifetime totals are available. Installed schemas and current official docs checked. Desktop hook delivery and definitive desktop completion remain unverified and are explicitly limited. Windows executable diagnostics and UI checks are next.
- Milestones 2–9: implementation underway. The first full build compiles the WPF app, bridge and Windows integrations. SQLite uses serviced packages; the initial vulnerable transitive dependency was replaced. No release/acceptance milestone is claimed yet.
- Validation evidence: docs/validation/INTEGRATIONS.md. Automated and real Windows results will be added as they are observed.

## 7. UI redesign revision (2026-11-08)

This revision supersedes the earlier navigation, preview, manual-weather, and external-only music decisions.

- Standard expanded panel: 520 × 390; eight equal top tabs; optional 760 × 560 Music view.
- Notes: searchable list to a full-width autosaving editor. Pin stays visible; delete and Sticky Notes move to overflow.
- Tasks: persistent Enter-to-add field, readable inline editing, completed count/expander, row menu for ordering and deletion.
- Plakbord: full-width searchable snippet list, one-click Copy, Save clipboard creates a separate exact-value snippet, optional tag filters/editor, pin for hover access.
- Codex: limits and active work by default; token activity, history, additional windows and setup under Details. Existing allowance warnings and limited-mode semantics remain.
- Location: new ILocationProvider and automatic/manual settings; no SQLite schema changes. Older settings adopt automatic mode while retaining their saved city.
- Music: standard WebView2 with isolated persistent profiles under Browser, lazy startup, owned login popups and external fallback. Browser state is excluded from backup exports.
- Shared WPF theme and new STA layout/action tests. Validation status and remaining live checks are recorded in docs/validation/INTEGRATIONS.md.


UI revision verification: 39 automated checks pass; all tabs have 100%/150%/200% layout renders. Native smoke testing confirmed compact/expanded/music sizes, zero browser initialization before Music, and HTTP 200 loading for both public music sites. Full signed-in playback and real location consent remain live acceptance checks. See the integration evidence for measured memory and remaining limitations.


## 8. Intuitive controls revision (2026-11-08)

This revision supersedes the previous embedded Spotify choice. Spotify now shows only the current track using Windows playback sessions; SoundCloud browsing remains.

- Eight top tabs now include readable labels, including To-do, System, and Saved text. Each tool has a short purpose hint and a clear primary action.
- Notes and saved text have clear-search buttons, useful no-results states, and Ctrl+N/Ctrl+F/Ctrl+S shortcuts. Copying gives immediate Copied! feedback. Task menus disable invalid move actions.
- Spotify uses source-specific transport controls, live timeline updates and seek-on-release; it never initializes WebView2. A browser source is chosen explicitly instead of being guessed.
- Codex allowance bars now fill according to the remaining percentage shown beside them.
- Weather separates location, temperature, conditions, and details; city results are selected in one click and empty forecast selectors stay hidden until data exists.
- Files have an obvious drop area, Add files/Open actions and secondary actions in a consistent menu. Technical storage limits remain available on hover.
- Settings use grouped sections, readable monitor labels, optional advanced connection controls, and a validated Save and close action.
- Existing SQLite content, saved settings and shelf copies are retained. Earlier Spotify browser profile data is left untouched but is no longer opened.

## 9. Motion, screen-edge profile, and compact Codex activity (2026-11-08)

- Expansion/collapse uses interruptible 220/170 ms eased transitions; tab and editor changes reveal with a 150 ms fade and 4 px movement. Buttons have small hover/press feedback. Windows reduced-animation and high-contrast settings disable motion.
- Concave 8-DIP shoulder fillets connect the notch to the screen edge. WPF drawing and native window hit regions share one profile, including at different DPI scales. Standard 520 × 390, hover 320 × 168, and idle 72 × 22 sizes remain unchanged.
- Active Codex turns use a compact 168 × 26 pill showing generic phase, attention state, and elapsed time. No prompts, file names, tool arguments, or response text are displayed or retained.
- A definitive native agent-turn-complete notification produces a 4-second Done state and a small, nonactivating check animation. Provisional Stop and interruption never produce success; another active/attention-needed chat keeps priority. Duplicate completion cannot repeat the animation or prolong Done.
- Activity setup merges documented hooks and wraps the existing notify callback without discarding it. Configuration backups are made. Codex's one-time hook trust review remains a user action; the integration never bypasses it. Account usage is independent of activity delivery.
- Focused tests cover phase sanitization, elapsed/priority/expiry rules, duplicates, exact editor preservation, completion action routing, and symmetric shoulder geometry. Existing local content schemas are retained.

Motion preference: Settings offers Follow Windows (the compatibility default), On, and Reduced. This user's requested animation setup uses On for Notch, retaining the Windows-wide preference and a Reduced option. A diagnostic-only smoke flag can exercise animated transitions without modifying Windows settings.

## Continuous morphs and integrated alerts (2026-11-30)

- Pill, hover, panel, and notification shapes share an interruptible, critically damped spring. Content overlaps during the morph, with a single captured outgoing blend on reversal and no empty fade interval. Snapshots are released when the transition settles.
- The existing one-second shell tick recovers hover from the actual cursor when native resizing loses a routed mouse event. Dwell, leave tolerance, and explicit-collapse suppression still apply.
- Temporary notices now live inside the notch rather than in a separate popup window. Verified completion says “Codex is ready”; a new permission request says “Codex needs your input.” Duplicate, suppressed, and historical events do not replay alerts.
- Usage warnings name the limit, show the percentage remaining and reset time, and distinguish low allowance, almost reached, and reached. Input requests preempt warnings; queued notices resume when the request resolves. Hover pauses expiry, × dismisses, and clicking opens the Codex overview. An already expanded panel retains its size and receives a temporary banner.
- Reduced motion and high contrast show the final state immediately. The portable build is `artifacts/Notch-island-win-x64.zip`.
- Stale activity recovery: each chat has one current turn; a newer turn retires the previous one, and delayed callbacks cannot reopen a superseded turn. Five minutes without running activity changes it to unconfirmed rather than keeping the busy pill for four hours. Silence never produces a success notification; fresh hooks can resume the current turn.

## Compact clock, Codex hover overview, and Files removal (2026-11-27)

This revision supersedes the earlier eight-tool and file-shelf requirements. The current tools are Notes, To-do, Music, Codex, Weather, Performance, and Saved text, with Ctrl+1 through Ctrl+7. A saved Files-tab selection falls back to Notes.

- Idle clock restored to 72 × 22 DIPs, with 10.5-DIP tabular text.
- Hover preview is 320 × 240 DIPs and always includes Codex activity/setup status plus up to two reported account allowance windows. Remaining percentages, reset countdowns, freshness, and connection states use the existing usage provider. The overview opens the Codex tab.
- Active Codex work and attention requests take priority over music. Simultaneous playback is indicated by a small dot; transport controls remain in hover. Completion and interruption retain their existing verified-event rules.
- Files navigation, imports, drag-and-drop, commands, icons, service, and startup recovery are removed. Existing stored copies and legacy backup compatibility are retained. No shelf cleanup runs at startup.
- The workspace SDK helper sets DOTNET_ROOT and DOTNET_ROOT_X64 so compiler and test apphosts use the bundled runtime.

Activity routing follow-up: startup aligns the installed bridge destination with the running app data root, with an atomic replacement and backup. This repairs the observed old packaged-AppData route without changing hook commands or replaying the old event backlog. Interrupted shell transitions retain the native window dimensions until the transition completes.
