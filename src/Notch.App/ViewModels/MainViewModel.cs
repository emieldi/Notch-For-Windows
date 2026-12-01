using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Notch.Core;
using Notch.Infrastructure.Windows;

namespace Notch.App.ViewModels;

public record TabItem(string Name, string Glyph, string Shortcut, string Label, string Description)
{
    public bool IsCodex => Name == "Codex";
}
public record QuotaRow(string Title, double Percent, string Amount, string Reset, string Absolute, Brush Color);
public record TokenBar(string Date, string Amount, double Height, bool Reported);
public record HourRow(string Time, string Conditions, string Temperature, string Details);
public record MetricRow(string Name, string Value, double?[] Points, double Max);
public partial class MainViewModel : ObservableObject, IAsyncDisposable
{
    private readonly LocalStore store;
    private readonly SettingsStore settings;
    private readonly IMediaProvider media;
    private readonly ICodexUsageClient usage;
    private readonly CodexActivityInbox inbox;
    private readonly ActivityTracker tracker;
    private readonly WeatherProvider weather;
    private readonly ILocationProvider location;
    private readonly IUserInteraction interaction;
    private readonly UsageWarningEvaluator warnings = new();
    private Dictionary<string, WarningState> warningState = [];
    private readonly CancellationTokenSource lifetime = new();
    private readonly List<NoteEditor> notes = [];
    private readonly List<SnippetEditor> snippets = [];
    private readonly List<TaskEditor> todos = [];
    private readonly Queue<MetricSample> history = new();
    private PerformanceSampler? sampler;
    private bool previewOpen;
    private bool metricBusy;
    private DateTimeOffset lastResetRequest;
    private DateTimeOffset nextUsage;
    private DateTimeOffset nextWeather;
    private int failures;
    private bool disposed;
    private string? warningScope;
    public AppSettings Settings => settings.Value;
    public string CurrentTabTitle => Tabs.ElementAtOrDefault(SelectedTab)?.Name ?? "Notes";
    public string CurrentTabDescription => Tabs.ElementAtOrDefault(SelectedTab)?.Description ?? "";
    public ObservableCollection<TabItem> Tabs { get; } = [
        new("Notes", "\uE70B", "Ctrl+1", "Notes", "Write something down. Your changes save automatically."),
        new("To-do", "\uE73E", "Ctrl+2", "To-do", "Add with Enter. Tick a task when it is done."),
        new("Music", "\uE8D6", "Ctrl+3", "Music", "Your current song, always within reach."),
        new("Codex", "", "Ctrl+4", "Codex", "Your remaining allowance and work in progress."),
        new("Weather", "\uE706", "Ctrl+5", "Weather", "Your local forecast, now and for the days ahead."),
        new("Performance", "\uE9D9", "Ctrl+6", "System", "See how your computer is running."),
        new("Plakbord", "\uE77F", "Ctrl+7", "Saved text", "Keep useful text here. Copy it with one click.")];
    [ObservableProperty] private int selectedTab;
    [ObservableProperty] private string status = "";
    [ObservableProperty] private bool expanded;
    [ObservableProperty] private bool suppressed;
    [ObservableProperty] private string compactText = DateTime.Now.ToString("HH:mm");
    [ObservableProperty] private PillPresentation pill = PillPresentation.Create([], null, DateTimeOffset.UtcNow);
    [ObservableProperty] private bool mediaDot;
    [ObservableProperty] private string previewTitle = "Your workspace, close at hand";
    [ObservableProperty] private string previewDetail = "Seven small tools. Click to open.";
    [ObservableProperty] private string previewUsage = "Connecting Codex usage…";
    [ObservableProperty] private double previewPercent;
    [ObservableProperty] private string noteSearch = "";
    [ObservableProperty] private NoteEditor? selectedNote;
    [ObservableProperty] private NoteEditor[] visibleNotes = [];
    [ObservableProperty] private string newTaskText = "";
    [ObservableProperty] private bool showCompleted;
    [ObservableProperty] private TaskEditor[] visibleTasks = [];
    [ObservableProperty] private string snippetSearch = "";
    [ObservableProperty] private string tagFilter = "";
    [ObservableProperty] private SnippetEditor? selectedSnippet;
    [ObservableProperty] private SnippetEditor[] visibleSnippets = [];
    [ObservableProperty] private string[] availableTags = [];
    [ObservableProperty] private MediaItem[] mediaSessions = [];
    [ObservableProperty] private MediaItem? selectedMedia;
    [ObservableProperty] private ImageSource? artwork;
    [ObservableProperty] private string mediaStatus = "Discovering media…";
    [ObservableProperty] private double seekSeconds;
    [ObservableProperty] private string playbackTime = "Position unavailable";
    [ObservableProperty] private QuotaRow[] quotas = [];
    [ObservableProperty] private string codexStatus = "Connecting…";
    [ObservableProperty] private string codexIdentity = "Account usage";
    [ObservableProperty] private string codexSync = "No successful sync";
    [ObservableProperty] private string tokenSummary = "Token activity · Not reported";
    [ObservableProperty] private string tokenTotals = "Seven-day total · Not reported\nLifetime · Not reported";
    [ObservableProperty] private TokenBar[] tokenBars = [];
    [ObservableProperty] private string activityStatus = "Setup required · lifecycle hooks are independent of account usage";
    [ObservableProperty] private string[] activityRows = [];
    [ObservableProperty] private string citySearch = "";
    [ObservableProperty] private Place[] places = [];
    [ObservableProperty] private Place? selectedPlace;
    [ObservableProperty] private string weatherStatus = "";
    [ObservableProperty] private string weatherHeadline = "Your local forecast";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasForecast))] private DateOnly[] forecastDays = [];
    public bool HasForecast => ForecastDays.Length > 0;
    [ObservableProperty] private DateOnly selectedDay;
    [ObservableProperty] private HourRow[] weatherHours = [];
    [ObservableProperty] private MetricRow[] metrics = [];
    [ObservableProperty, NotifyPropertyChangedFor(nameof(TemperatureSummary))] private string temperatureText = "Temperatures · Unavailable";
    public string TemperatureSummary => TemperatureText.StartsWith("Temperatures · Unavailable") ? "Temperature readings aren't available on this PC." : TemperatureText.StartsWith("Performance provider unavailable") ? "System readings are unavailable. Try reopening this tab." : TemperatureText;
    private Forecast? forecast;
    public event Action<IslandNotification>? PopupRequested;
    public event Action? SettingsRequested;
    public event Action? SettingsChanged;
    public event Action? CompletionAnimationRequested;
    public MainViewModel(LocalStore store, SettingsStore settings, IMediaProvider media, ICodexUsageClient usage,
        CodexActivityInbox inbox, ActivityTracker tracker, WeatherProvider weather, IUserInteraction interaction, ILocationProvider location)
    {
        this.store = store; this.settings = settings; this.media = media; this.usage = usage; this.inbox = inbox; this.tracker = tracker; this.weather = weather; this.interaction = interaction; this.location = location;
        media.Changed += MediaChanged;
        usage.Changed += UsageChanged;
        inbox.Changed += InboxChanged;
        inbox.Completed += Completed;
    }
    private static void UI(Action action) { if (Application.Current.Dispatcher.CheckAccess()) action(); else Application.Current.Dispatcher.BeginInvoke(action); }
    public async Task InitializeAsync()
    {
        SelectedTab = Settings.SelectedTab >= 0 && Settings.SelectedTab < Tabs.Count ? Settings.SelectedTab : 0;
        MusicSection = Math.Clamp(Settings.MusicSection, 0, 2);
        foreach (var note in await store.NotesAsync()) AddNoteEditor(note);
        foreach (var task in await store.TasksAsync()) AddTaskEditor(task);
        foreach (var snippet in await store.SnippetsAsync()) AddSnippetEditor(snippet);
        FilterNotes(); FilterSnippets(); FilterTasks(); SelectedNote = VisibleNotes.FirstOrDefault(); SelectedSnippet = VisibleSnippets.FirstOrDefault();
        Status = settings.LoadWarning ?? "";
        inbox.Start(); _ = media.InitializeAsync();
        var cachedPlace = Settings.WeatherLocationMode == WeatherLocationMode.Automatic ? Settings.DetectedWeatherPlace ?? Settings.WeatherPlace : Settings.WeatherPlace;
        if (cachedPlace is { TimeZone: not "auto" } place) { forecast = await weather.CachedAsync(place); UpdateWeather(); }
        _ = PollAsync();
    }
    partial void OnSelectedTabChanged(int value)
    {
        OnPropertyChanged(nameof(CurrentTabTitle));
        OnPropertyChanged(nameof(CurrentTabDescription));
        Settings.SelectedTab = value; _ = SaveSettingsQuietly();
        if (value == 3 && (usage.Snapshot.FetchedUtc is null || DateTimeOffset.UtcNow - usage.Snapshot.FetchedUtc > TimeSpan.FromSeconds(30))) _ = usage.RefreshAsync();
        if (value != 5) StopMetrics();
        if (value != 2) MusicExpanded = false;
    }
    partial void OnExpandedChanged(bool value) { if (!value) { StopMetrics(); MusicExpanded = false; } }
    partial void OnSuppressedChanged(bool value) { if (value) StopMetrics(); else { nextUsage = DateTimeOffset.MinValue; } }
    partial void OnNoteSearchChanged(string value) => FilterNotes();
    partial void OnSnippetSearchChanged(string value) => FilterSnippets();
    partial void OnTagFilterChanged(string value) => FilterSnippets();
    partial void OnShowCompletedChanged(bool value) => FilterTasks();
    partial void OnSelectedNoteChanging(NoteEditor? value) { if (SelectedNote is not null) _ = SelectedNote.FlushAsync(); }
    partial void OnSelectedSnippetChanging(SnippetEditor? value) { if (SelectedSnippet is not null) _ = SelectedSnippet.FlushAsync(); }
    partial void OnSelectedMediaChanged(MediaItem? value) { if (value is not null && media.Selected?.Id != value.Id) media.Select(value.Id); }
    partial void OnSelectedDayChanged(DateOnly value) => UpdateWeather();
    private void AddNoteEditor(Note note) { var editor = new NoteEditor(store, note); editor.PropertyChanged += EditorChanged; editor.Saved += () => UI(FilterNotes); notes.Add(editor); }
    private void AddTaskEditor(Todo task) { var editor = new TaskEditor(store, task); editor.PropertyChanged += EditorChanged; editor.CompletionChanged += () => UI(FilterTasks); todos.Add(editor); }
    private void AddSnippetEditor(Snippet snippet) { var editor = new SnippetEditor(store, snippet); editor.PropertyChanged += EditorChanged; editor.Saved += () => UI(FilterSnippets); snippets.Add(editor); }
    private void FilterNotes()
    {
        VisibleNotes = notes.Where(x => x.Title.Contains(NoteSearch, StringComparison.OrdinalIgnoreCase) || x.Text.Contains(NoteSearch, StringComparison.OrdinalIgnoreCase)).OrderByDescending(x => x.Pinned).ThenByDescending(x => x.ModifiedUtc).ToArray();
        OnPropertyChanged(nameof(NotesEmptyTitle)); OnPropertyChanged(nameof(NotesEmptyDetail));
        OnPropertyChanged(nameof(HasNoteSearch));
    }
    private void FilterSnippets()
    {
        VisibleSnippets = snippets.Where(x => (x.Title + "\n" + x.Value + "\n" + x.Tags).Contains(SnippetSearch, StringComparison.OrdinalIgnoreCase) && (string.IsNullOrWhiteSpace(TagFilter) || x.Tags.Split(',').Any(t => t.Trim().Equals(TagFilter.Trim(), StringComparison.OrdinalIgnoreCase)))).OrderByDescending(x => x.Pinned).ThenByDescending(x => x.ModifiedUtc).ToArray();
        AvailableTags = snippets.SelectMany(x => x.Tags.Split(',')).Select(x => x.Trim()).Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Order().ToArray();
        PinnedSnippets = snippets.Where(x => x.Pinned).OrderByDescending(x => x.ModifiedUtc).Take(5).ToArray();
        OnPropertyChanged(nameof(SnippetsEmptyTitle)); OnPropertyChanged(nameof(SnippetsEmptyDetail));
        OnPropertyChanged(nameof(HasSnippetSearch));
    }
    private void FilterTasks()
    {
        VisibleTasks = todos.Where(x => !x.Completed).OrderBy(x => x.Position).ToArray();
        CompletedTasks = todos.Where(x => x.Completed).OrderBy(x => x.Position).ToArray();
        CompletedLabel = $"Completed · {CompletedTasks.Length}";
    }
    private async Task SaveSettingsQuietly() { try { await settings.SaveAsync(); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Status = "Settings save failed · current settings retained in memory"; } }
    public async Task<bool> FlushAsync()
    {
        var saved = true;
        foreach (var editor in notes.Cast<AutosaveEditor>().Concat(snippets).Concat(todos)) saved &= await editor.FlushAsync();
        SaveFailed = !saved;
        if (!saved) Status = "Some content could not be saved. It remains in the editor; retry before exiting.";
        return saved;
    }
    [RelayCommand] private async Task NewNote()
    {
        await Guard(async () => { var note = new Note(Guid.NewGuid(), "Untitled note", "", false, DateTimeOffset.UtcNow); await store.SaveAsync(note); AddNoteEditor(note); NoteSearch = ""; FilterNotes(); SelectedNote = notes.Last(); IsEditingNote = true; FocusRequested?.Invoke("note"); });
    }
    [RelayCommand] private async Task DeleteNote()
    {
        if (SelectedNote is not { } note || !interaction.Confirm($"Delete ‘{note.Title}’?")) return;
        await Guard(async () => { if (!await note.FlushAsync()) return; await store.DeleteNoteAsync(note.Id); notes.Remove(note); FilterNotes(); SelectedNote = VisibleNotes.FirstOrDefault(); IsEditingNote = false; });
    }
    [RelayCommand] private async Task RetrySave() => await FlushAsync();
    [RelayCommand] private void StickyNotes()
    {
        try { if (!interaction.StickyNotes()) { Status = "Windows Sticky Notes is not installed. Local notes remain independent."; if (interaction.Confirm("Open the Microsoft Store page for Sticky Notes?")) interaction.Open("ms-windows-store://pdp/?ProductId=9NBLGGH4QGHW"); } }
        catch (Exception ex) { Status = "Sticky Notes could not be opened: " + ex.Message; }
    }
    [RelayCommand] private async Task AddTask()
    {
        if (string.IsNullOrWhiteSpace(NewTaskText)) return;
        var text = NewTaskText;
        await Guard(async () => { var task = new Todo(Guid.NewGuid(), text, false, todos.Count == 0 ? 0 : todos.Max(x => x.Position) + 1, DateTimeOffset.UtcNow); await store.SaveAsync(task); AddTaskEditor(task); NewTaskText = ""; FilterTasks(); FocusRequested?.Invoke("task"); });
    }
    [RelayCommand] private async Task DeleteTask(TaskEditor? task) { if (task is null) return; await Guard(async () => { if (!await task.FlushAsync()) return; await store.DeleteTaskAsync(task.Id); todos.Remove(task); FilterTasks(); }); }
    [RelayCommand] private void MoveTaskUp(TaskEditor? task) => Reorder(task, -1);
    [RelayCommand] private void MoveTaskDown(TaskEditor? task) => Reorder(task, 1);
    private void Reorder(TaskEditor? task, int delta)
    {
        if (task is null || task.Completed) return;
        var active = todos.Where(x => !x.Completed).OrderBy(x => x.Position).ToList(); var index = active.IndexOf(task); var target = index + delta;
        if (target < 0 || target >= active.Count) return;
        (active[index], active[target]) = (active[target], active[index]);
        for (var i = 0; i < active.Count; i++) { active[i].Position = i; active[i].SavePosition(); } FilterTasks();
    }
    [RelayCommand] private async Task ClearCompleted()
    {
        if (!todos.Any(x => x.Completed) || !interaction.Confirm("Delete all completed tasks?")) return;
        await Guard(async () => { foreach (var item in todos.Where(x => x.Completed).ToArray()) { if (!await item.FlushAsync()) continue; await store.DeleteTaskAsync(item.Id); todos.Remove(item); } FilterTasks(); });
    }
    [RelayCommand] private async Task NewSnippet()
    {
        await Guard(async () => { var item = new Snippet(Guid.NewGuid(), "Untitled snippet", "", [], false, DateTimeOffset.UtcNow); await store.SaveAsync(item); AddSnippetEditor(item); SnippetSearch = TagFilter = ""; FilterSnippets(); SelectedSnippet = snippets.Last(); IsEditingSnippet = true; FocusRequested?.Invoke("snippet"); });
    }
    [RelayCommand] private async Task DeleteSnippet()
    {
        if (SelectedSnippet is not { } item || !interaction.Confirm($"Delete ‘{item.Title}’?")) return;
        await Guard(async () => { if (!await item.FlushAsync()) return; await store.DeleteSnippetAsync(item.Id); snippets.Remove(item); FilterSnippets(); SelectedSnippet = VisibleSnippets.FirstOrDefault(); IsEditingSnippet = false; });
    }
    [RelayCommand] private void CopySnippet() => CopySavedSnippet(SelectedSnippet);
    [RelayCommand] private void PasteSnippet() { if (SelectedSnippet is { } snippet) TryAction(() => snippet.Value = interaction.PasteText()); }
    private void MediaChanged() => UI(() =>
    {
        var selected = media.Selected;
        // Replacing the source list can temporarily clear a ComboBox selection. Keep an explicit browser choice.
        updatingSpotify = true;
        try { MediaSessions = media.Sessions.ToArray(); SelectedMedia = selected; }
        finally { updatingSpotify = false; }
        MediaStatus = media.Status;
        if (!SeekingMedia) SeekSeconds = selected?.Position.TotalSeconds ?? 0;
        PlaybackTime = selected is null || selected.Duration <= TimeSpan.Zero ? "Position unavailable" : $"{selected.Position:m\\:ss} / {selected.Duration:m\\:ss}";
        Artwork = Decode(selected?.Artwork); UpdateCompact();
        UpdateSpotify(); UpdatePlaybackProgress(); UpdatePreviewMedia();
    });
    private static ImageSource? Decode(byte[]? bytes)
    {
        if (bytes is null) return null;
        try { using var stream = new MemoryStream(bytes); var bitmap = new BitmapImage(); bitmap.BeginInit(); bitmap.StreamSource = stream; bitmap.CacheOption = BitmapCacheOption.OnLoad; bitmap.DecodePixelWidth = 128; bitmap.EndInit(); bitmap.Freeze(); return bitmap; } catch { return null; }
    }
    [RelayCommand] private async Task MediaControl(string action) => await Guard(() => media.ControlAsync(action, action == "seek" ? TimeSpan.FromSeconds(SeekSeconds) : null));
    private void UsageChanged(UsageSnapshot snapshot) => UI(() => { UpdateUsage(); _ = HandleWarnings(snapshot); });
    private async Task HandleWarnings(UsageSnapshot snapshot)
    {
        await Guard(async () =>
        {
            if (warningScope != snapshot.AccountScope)
            {
                warningScope = snapshot.AccountScope; warningState = [];
                if (warningScope is not null) { var json = await store.GetCacheAsync("warning_state", warningScope); if (json != null) { try { warningState = JsonSerializer.Deserialize<Dictionary<string, WarningState>>(json) ?? []; } catch (JsonException) { } } }
            }
            if (!snapshot.Connected || snapshot.AccountScope is null) return;
            var alerts = warnings.Evaluate(snapshot, warningState, DateTimeOffset.UtcNow, Settings.WarningThreshold, Settings.CriticalThreshold, Suppressed || !Settings.WarningsEnabled);
            await store.SetCacheAsync("warning_state", snapshot.AccountScope, JsonSerializer.Serialize(warningState));
            foreach (var alert in alerts.OrderByDescending(a => a.UsedPercent))
                PopupRequested?.Invoke(IslandNotification.Allowance(alert));
        });
    }
    private void UpdateUsage()
    {
        var s = usage.Snapshot; var now = DateTimeOffset.UtcNow;
        CodexStatus = s.Status + (s.FetchedUtc is not null && !s.IsFresh(now) ? " · Stale" : "");
        CodexIdentity = s.Identity ?? "Account usage · not connected";
        CodexSync = s.FetchedUtc is { } time ? $"Allowance sync {time.ToLocalTime():MMM d, HH:mm:ss}" : "No successful allowance sync";
        Quotas = s.Windows.Select(w => new QuotaRow($"{w.Group} · {w.Label}", w.UsedPercent, $"{w.UsedPercent:0}% used · {w.RemainingPercent:0}% remaining", w.ResetText(now), w.ResetsUtc?.ToLocalTime().ToString("f") ?? "Reset time unavailable", w.UsedPercent >= Settings.CriticalThreshold ? Brushes.IndianRed : w.UsedPercent >= Settings.WarningThreshold ? Brushes.Tan : (Brush)Application.Current.FindResource("Accent"))).ToArray();
        OverviewQuotas = Quotas.OrderByDescending(x => x.Percent).Take(2).Select(x => x with { Percent = 100 - x.Percent, Amount = $"{100 - x.Percent:0}% remaining" }).ToArray();
        PreviewQuotas = s.Windows.Where(w => w.DurationMinutes is 300 or 10080)
            .GroupBy(w => w.DurationMinutes).Select(group => group.OrderByDescending(w => w.UsedPercent).First())
            .OrderBy(w => w.DurationMinutes).Select(w => new QuotaRow(
                w.DurationMinutes == 300 ? "5-hour" : "7-day",w.RemainingPercent,$"{w.RemainingPercent:0}%",w.ResetCountdown(now),
                $"{w.RemainingPercent:0}% remaining · {w.ResetText(now)} · {w.ResetsUtc?.ToLocalTime().ToString("f") ?? "Reset time unavailable"}" + (!s.IsFresh(now) ? " · Stale" : ""),
                w.UsedPercent >= Settings.CriticalThreshold ? Brushes.IndianRed : w.UsedPercent >= Settings.WarningThreshold ? Brushes.Tan : (Brush)Application.Current.FindResource("Accent"))).ToArray();
        PreviewUsageStatus = PreviewQuotas.Length > 0 ? s.IsFresh(now) ? "" : "Stale" : s.Connected ? "Unavailable" : "Not connected";
        AdditionalQuotas = Quotas.OrderByDescending(x => x.Percent).Skip(2).ToArray();
        CodexConnected = s.Connected;
        TokenSummary = s.Tokens.Latest is { } latest ? $"{latest.Date:MMM d, yyyy} · {latest.Tokens:N0} reported tokens" : "Daily token activity · Not reported";
        TokenTotals = $"Seven-day total · {(s.Tokens.SevenDayTotal?.ToString("N0") ?? "Not reported")}\nLifetime · {(s.Tokens.Lifetime?.ToString("N0") ?? "Not reported")}";
        if (s.Tokens.Latest is { } day && s.Tokens.Days is { } days)
        {
            var seven = Enumerable.Range(0, 7).Select(i => day.Date.AddDays(i - 6)).ToArray(); var max = Math.Max(1, days.Where(x => seven.Contains(x.Date)).Select(x => x.Tokens).DefaultIfEmpty(1).Max());
            TokenBars = seven.Select(d => { var b = days.FirstOrDefault(x => x.Date == d); return new TokenBar(d.ToString("MM/dd"), b?.Tokens.ToString("N0") ?? "Not reported", b is null ? 2 : Math.Max(2, b.Tokens * 42d / max), b is not null); }).ToArray();
        }
        else TokenBars = [];
        PreviewPercent = s.MostConstrained?.UsedPercent ?? 0;
        PreviewUsage = s.MostConstrained is { } quota ? $"{quota.RemainingPercent:0}% remaining · {quota.ResetText(now)}" + (!s.IsFresh(now) ? " · Stale" : "") : "Codex allowance · Unavailable";
    }
    private readonly HashSet<string> attentionTurns = [];
    private void InboxChanged() => UI(() =>
    {
        UpdateCompact();
        TurnActivity[] attention;
        lock (tracker) attention = tracker.Activities.Where(x => x.State == TurnState.NeedsAttention).ToArray();
        var current = attention.Select(x => x.SessionId + "/" + x.TurnId).ToHashSet();
        foreach (var turn in attention)
        {
            var key = turn.SessionId + "/" + turn.TurnId;
            if (!attentionTurns.Contains(key) && !Suppressed && DateTimeOffset.UtcNow - turn.UpdatedUtc <= TimeSpan.FromSeconds(10))
                PopupRequested?.Invoke(new(key, "Codex needs your input", "Review the request in Codex to continue.", NotificationKind.Input));
        }
        attentionTurns.IntersectWith(current);
        attentionTurns.UnionWith(current);
    });
    internal bool IsNotificationCurrent(IslandNotification message)
    {
        if (message.Kind != NotificationKind.Input) return true;
        lock (tracker) return tracker.Activities.Any(x => x.State == TurnState.NeedsAttention && x.SessionId + "/" + x.TurnId == message.Key);
    }
    private void Completed(CodexEvent completed) => UI(() =>
    {
        UpdateCompact();
        if (Suppressed || DateTimeOffset.UtcNow - completed.OccurredAtUtc > TimeSpan.FromSeconds(10)) return;
        CompletionAnimationRequested?.Invoke();
        PopupRequested?.Invoke(new(completed.SessionId + "/" + completed.TurnId, "Codex is ready",
            HasCodexActivity ? "A chat has finished. Other chats are still active." : "Your response is ready to review.", NotificationKind.Ready));
    });
    public void Tick()
    {
        UpdateCompact();
        UpdatePlaybackProgress();
        if (previewOpen || Expanded && SelectedTab == 3) UpdateUsage();
        if (previewOpen) UpdateWeatherPreview();
        if (Expanded && SelectedTab == 5 && !Suppressed && !metricBusy) _ = SampleMetrics();
        var snapshot = usage.Snapshot;
        if (!Suppressed && snapshot.Windows.Any(x => x.ResetsUtc <= DateTimeOffset.UtcNow) && DateTimeOffset.UtcNow - lastResetRequest > TimeSpan.FromSeconds(60)) { lastResetRequest = DateTimeOffset.UtcNow; _ = usage.RefreshAsync(); }
    }
    public void PreviewOpened()
    {
        previewOpen = true;
        UpdateCompact();
        UpdateUsage();
        UpdateWeatherPreview();
        if (usage.Snapshot.FetchedUtc is null || DateTimeOffset.UtcNow - usage.Snapshot.FetchedUtc > TimeSpan.FromSeconds(30))
            _ = usage.RefreshAsync(ct: lifetime.Token);
    }
    public void PreviewClosed() => previewOpen = false;
    private void UpdateCompact()
    {
        TurnActivity[] activities; lock (tracker) { tracker.Tick(DateTimeOffset.UtcNow); activities = tracker.Activities.ToArray(); }
        Pill = PillPresentation.Create(activities, media.Selected, DateTimeOffset.UtcNow);
        CompactText = Pill.Text;
        var active = activities.Where(x => x.State is TurnState.Running or TurnState.NeedsAttention or TurnState.Settling).ToArray();
        HasCodexActivity = active.Length > 0;
        PreviewCodex = active.Length > 0 ? $"{Pill.Text} · {Pill.Elapsed}" : inbox.HasObservedEvents ? "" : "Activity setup required";
        ActiveActivityRows = active.OrderByDescending(x => x.State == TurnState.NeedsAttention).Take(3).Select(x => $"{x.Label} · {(DateTimeOffset.UtcNow - x.StartedUtc).TotalMinutes:0}m").ToArray();
        var unconfirmed = activities.GroupBy(x => x.SessionId).Any(chat => chat.MaxBy(x => x.StartedUtc)?.State == TurnState.Unknown);
        ActivityOverview = active.Length > 0 ? $"{active.Length} active chat{(active.Length == 1 ? "" : "s")}" : unconfirmed ? "No recent Codex activity" : inbox.HasObservedEvents ? "No active chats" : "Activity setup required";
        MediaDot = active.Length > 0 && media.Selected?.Playing == true;
        PreviewTitle = active.Length > 0 ? $"Codex · {active.Length} active chat{(active.Length == 1 ? "" : "s")}" : media.Selected?.Playing == true ? media.Selected.Title : "Your workspace, close at hand";
        PreviewDetail = active.Length > 0 ? $"{active[0].Label} · {(DateTimeOffset.UtcNow - active.Min(x => x.StartedUtc)).TotalMinutes:0}m elapsed" + (media.Selected?.Playing == true ? " · Music playing" : "") : media.Selected is { } m ? $"{m.Artist} · {(m.Playing ? "Playing" : "Paused")}" : "Notes, tasks, music and more.";
        ActivityStatus = inbox.Status;
        ActivityRows = activities.Take(12).Select(x => $"{x.Label} · {x.SessionId[..Math.Min(x.SessionId.Length, 8)]} · {x.UpdatedUtc.ToLocalTime():HH:mm}").ToArray();
    }
    [RelayCommand] private async Task RefreshCodex() => await usage.RefreshAsync(true);
    [RelayCommand] private async Task ConnectCodex() => await Guard(async () => { var url = await usage.ConnectAsync(); if (url is not null) interaction.Open(url); else Status = "Could not start managed Codex sign-in. Check the installed Codex app."; });
    [RelayCommand] private void OpenHookSetup() => TryAction(() => interaction.Open(Path.Combine(AppContext.BaseDirectory, "docs", "CODEX_SETUP.md")));
    [RelayCommand] private async Task SearchCity() => await Guard(async () => { Places = await weather.SearchAsync(CitySearch, lifetime.Token); CitySearchStatus = Places.Length == 0 ? "No matching city found. Try a nearby town." : "Choose your location below."; });
    [RelayCommand] private async Task UseCity()
    {
        if (SelectedPlace is null) return;
        Settings.WeatherPlace = SelectedPlace; Settings.WeatherLocationMode = WeatherLocationMode.Manual; ChangeLocation = false; await SaveSettingsQuietly(); forecast = null; nextWeather = DateTimeOffset.MinValue; await RefreshWeather();
    }
    [RelayCommand] private async Task RefreshWeather()
    {
        if (weatherBusy) return;
        weatherBusy = true;
        nextWeather = DateTimeOffset.UtcNow.AddMinutes(30);
        try
        {
            var selected = await WeatherLocationSelection.ResolveAsync(Settings, location, false, lifetime.Token);
            LocationStatus = selected.Message;
            LocationUnavailable = selected.State != LocationState.Available;
            if (selected.Place is not { } place) { forecast = null; return; }
            forecast = await weather.FetchAsync(place, lifetime.Token); weatherRefreshFailed = false; WeatherStatus = "";
            if (selected.State == LocationState.Available && Settings.WeatherLocationMode == WeatherLocationMode.Automatic)
            { Settings.DetectedWeatherPlace = forecast.Place; await SaveSettingsQuietly(); }
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException or JsonException) { weatherRefreshFailed = true; WeatherStatus = "Forecast refresh failed · cached data shown when available"; }
        finally { weatherBusy = false; UpdateWeather(); }
    }
    private void UpdateWeatherPreview() => PreviewWeather = forecast is null ? WeatherPreview.Empty : WeatherPreview.Create(forecast,DateTimeOffset.UtcNow,weatherRefreshFailed);
    private void UpdateWeather()
    {
        if (forecast is null) { PreviewWeather = WeatherPreview.Empty; WeatherHours = []; ForecastDays = []; return; }
        var now = DateTimeOffset.UtcNow; var zone = forecast.Zone; var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
        UpdateWeatherPreview();
        ForecastDays = Enumerable.Range(0, 7).Select(today.AddDays).ToArray();
        if (!ForecastDays.Contains(SelectedDay)) { SelectedDay = today; return; }
        var current = forecast.Hours.LastOrDefault(h => h.Utc <= now);
        WeatherHeadline = $"{forecast.Place.Name} · {(current?.Temperature is { } t ? $"{t:0}°C" : "Unavailable")} · {WeatherProvider.Condition(current?.Code)}";
        WeatherLocationName = forecast.Place.Name;
        WeatherTemperature = current?.Temperature is { } temperature ? $"{temperature:0}°" : "—°";
        WeatherConditions = WeatherProvider.Condition(current?.Code);
        WeatherSummary = current is null ? "" : $"Feels like {Number(current.FeelsLike, "°C")} · Rain {Number(current.RainProbability, "%")} · Wind {Number(current.Wind, " km/h")}";
        if (current is not null) WeatherHeadline += $"\nFeels {Number(current.FeelsLike, "°C")} · rain {Number(current.RainProbability, "%")} · wind {Number(current.Wind, " km/h")}";
        var hours = forecast.ForDay(SelectedDay).Where(h => SelectedDay != today || h.Utc >= now.AddHours(-1)).Take(SelectedDay == today ? 6 : 24);
        WeatherHours = hours.Select(h => new HourRow(TimeZoneInfo.ConvertTime(h.Utc, zone).ToString("HH:mm zzz"), WeatherProvider.Condition(h.Code), Number(h.Temperature, "°C"), $"Rain {Number(h.RainProbability, "%")} · {Number(h.RainMm, " mm")} · {Number(h.Wind, " km/h")}")).ToArray();
        var age = now - forecast.FetchedUtc;
        WeatherStatus = (weatherRefreshFailed ? "Offline/cache · " : "") + $"Updated {Math.Max(0, age.TotalMinutes):0}m ago" + (forecast.IsStale(now) ? " · Stale" : "") + $" · {forecast.Place.TimeZone}";
    }
    private static string Number(double? value, string suffix) => value is { } n ? $"{n:0.#}{suffix}" : "Unavailable";
    private async Task SampleMetrics()
    {
        metricBusy = true;
        try
        {
            sampler ??= await Task.Run(() => new PerformanceSampler());
            var sample = await Task.Run(sampler.Sample);
            if (!Expanded || SelectedTab != 5 || Suppressed) return;
            history.Enqueue(sample); while (history.Count > 60) history.Dequeue();
            var all = history.ToArray();
            Metrics = [new("CPU", Number(sample.Cpu, "%"), all.Select(x => x.Cpu).ToArray(), 100), new("Memory", sample.RamUsedGiB is { } used ? $"{used:0.0} / {sample.RamTotalGiB:0.0} GiB" : "Unavailable", all.Select(x => x.RamPercent).ToArray(), 100), new("GPU", Number(sample.Gpu, "%"), all.Select(x => x.Gpu).ToArray(), 100), new("Disk", Number(sample.DiskBytesPerSecond / 1048576, " MiB/s"), all.Select(x => x.DiskBytesPerSecond / 1048576).ToArray(), 0), new("Network", Number(sample.NetworkBytesPerSecond / 1048576, " MiB/s"), all.Select(x => x.NetworkBytesPerSecond / 1048576).ToArray(), 0)];
            TemperatureText = sample.Temperatures.Length == 0 ? "Temperatures · Unavailable\nNo accessible LibreHardwareMonitor WMI or NVIDIA NVML sensor." : string.Join("\n", sample.Temperatures.Select(t => $"{t.Name} · {t.Celsius:0}°C ({t.Provider})"));
        }
        catch (Exception ex) { TemperatureText = "Performance provider unavailable · " + ex.Message; }
        finally { metricBusy = false; if (!Expanded || SelectedTab != 5 || Suppressed) StopMetrics(); }
    }
    private void StopMetrics() { if (metricBusy) return; sampler?.Dispose(); sampler = null; }
    private async Task PollAsync()
    {
        try
        {
            while (!lifetime.IsCancellationRequested)
            {
                var now = DateTimeOffset.UtcNow;
                if (!Suppressed && now >= nextUsage)
                {
                    await usage.RefreshAsync(ct: lifetime.Token);
                    failures = usage.Snapshot.IsFresh(DateTimeOffset.UtcNow) ? 0 : Math.Min(4, failures + 1);
                    nextUsage = usage.Snapshot.Status.StartsWith("Account changed") ? DateTimeOffset.UtcNow.AddSeconds(3) : DateTimeOffset.UtcNow.AddSeconds(Math.Min(300, 60 * Math.Pow(2, failures)));
                }
                if (!Suppressed && now >= nextWeather) await RefreshWeather();
                await Task.Delay(1000, lifetime.Token);
            }
        }
        catch (OperationCanceledException) { }
    }
    [RelayCommand] private void OpenSettings() => SettingsRequested?.Invoke();
    [RelayCommand] private async Task SaveSettings()
    {
        if (!(Settings.WarningThreshold > 0 && Settings.WarningThreshold < Settings.CriticalThreshold && Settings.CriticalThreshold < 100)) { Status = "Thresholds must satisfy 0 < warning < critical < 100."; return; }
        await Guard(async () => { WindowsServices.SetStartup(Settings.LaunchAtLogin, Environment.ProcessPath!); await settings.SaveAsync(); Status = "Settings saved"; SettingsChanged?.Invoke(); nextUsage = DateTimeOffset.MinValue; });
    }
    [RelayCommand] private async Task Export()
    {
        if (!await FlushAsync()) return; var path = interaction.SaveBackup(); if (path is null) return;
        await Guard(async () => { await store.ExportAsync(path); Status = "Backup exported"; });
    }
    [RelayCommand] private async Task Import()
    {
        var path = interaction.OpenBackup(); if (path is null || !interaction.Confirm("Replace local data with this backup? A recovery backup is saved first. Restart Notch after importing.")) return;
        if (!await FlushAsync()) return;
        await Guard(async () => { await store.ImportAsync(path); Status = "Backup imported · restart Notch to load it"; });
    }
    [RelayCommand] private void DataFolder() => TryAction(() => interaction.Open(store.Root));
    private async Task Guard(Func<Task> action) { try { await action(); } catch (Exception ex) when (ex is not OutOfMemoryException) { Status = ex.Message; } }
    private void TryAction(Action action) { try { action(); } catch (Exception ex) { Status = ex.Message; } }
    public async ValueTask DisposeAsync()
    {
        if (disposed) return; disposed = true;
        lifetime.Cancel(); await FlushAsync(); StopMetrics(); inbox.Dispose(); await media.DisposeAsync(); await usage.DisposeAsync(); lifetime.Dispose();
    }
}

