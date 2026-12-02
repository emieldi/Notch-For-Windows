using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Notch.Core;

namespace Notch.App.ViewModels;

public partial class MainViewModel
{
    [ObservableProperty] private bool isEditingNote;
    [ObservableProperty] private bool isEditingTask;
    [ObservableProperty] private TaskEditor? selectedTask;
    [ObservableProperty] private bool isEditingSnippet;
    [ObservableProperty] private bool saveFailed;
    [ObservableProperty] private TaskEditor[] completedTasks = [];
    [ObservableProperty] private string completedLabel = "Completed · 0";
    [ObservableProperty] private SnippetEditor[] pinnedSnippets = [];
    [ObservableProperty] private QuotaRow[] overviewQuotas = [];
    [ObservableProperty] private QuotaRow[] additionalQuotas = [];
    [ObservableProperty] private string[] activeActivityRows = [];
    [ObservableProperty] private string activityOverview = "Activity setup required · limited mode";
    [ObservableProperty] private bool codexConnected;
    [ObservableProperty] private bool hasCodexActivity;
    [ObservableProperty] private string previewCodex = "";
    [ObservableProperty] private string previewUsageStatus = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(PreviewHeight))] private QuotaRow[] previewQuotas = [];
    [ObservableProperty] private WeatherPreview previewWeather = WeatherPreview.Empty;
    public double PreviewHeight => (PreviewQuotas.Length switch { 0 => 126, 1 => 142, _ => 178 }) + (HasPreviewMedia ? 48 : 0);
    [ObservableProperty] private bool changeLocation;
    [ObservableProperty] private bool locationUnavailable = true;
    [ObservableProperty] private string locationStatus = "Enable local weather or choose a city.";
    [ObservableProperty] private string citySearchStatus = "";
    [ObservableProperty] private string weatherLocationName = "Local weather";
    [ObservableProperty] private string weatherTemperature = "—°";
    [ObservableProperty] private string weatherConditions = "Choose your location";
    [ObservableProperty] private string weatherSummary = "";
    [ObservableProperty] private int musicSection;
    [ObservableProperty] private bool musicExpanded;
    [ObservableProperty] private bool requestingLocation;
    private bool weatherBusy;
    private bool weatherRefreshFailed;
    private int feedbackRevision;
    public string NotesEmptyTitle => string.IsNullOrWhiteSpace(NoteSearch) ? "No notes yet" : "No matching notes";
    public bool HasNoteSearch => !string.IsNullOrWhiteSpace(NoteSearch);
    public bool HasSnippetSearch => !string.IsNullOrWhiteSpace(SnippetSearch) || !string.IsNullOrWhiteSpace(TagFilter);
    public string NotesEmptyDetail => string.IsNullOrWhiteSpace(NoteSearch) ? "Create a note to start writing. It saves automatically." : "Try another search, or clear it to see all your notes.";
    public string SnippetsEmptyTitle => string.IsNullOrWhiteSpace(SnippetSearch) && string.IsNullOrWhiteSpace(TagFilter) ? "Keep useful text here" : "No matching saved text";
    public string SnippetsEmptyDetail => string.IsNullOrWhiteSpace(SnippetSearch) && string.IsNullOrWhiteSpace(TagFilter) ? "Save your clipboard or create a snippet. Copy it back in one click." : "Try another search or clear the tag filter.";
    public string DataRoot => store.Root;
    public event Action<int>? OpenTabRequested;
    public event Action<string>? FocusRequested;

    partial void OnMusicSectionChanged(int value) { if (value != 1) MusicExpanded = false; Settings.MusicSection = value; _ = SaveSettingsQuietly(); }
    private void EditorChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AutosaveEditor.SaveFailed))
            SaveFailed = notes.Cast<AutosaveEditor>().Concat(snippets).Concat(todos).Any(x => x.SaveFailed);
    }
    [RelayCommand] private void OpenTool(string tab) { if (int.TryParse(tab, out var index) && index >= 0 && index < Tabs.Count) OpenTabRequested?.Invoke(index); }
    [RelayCommand] private async Task QuickTask() { await TaskList(); if (IsEditingTask) return; OpenTabRequested?.Invoke(1); FocusRequested?.Invoke("task"); }
    [RelayCommand] private async Task QuickNote() { await NoteList(); OpenTabRequested?.Invoke(0); }
    [RelayCommand] private void OpenNote(NoteEditor? note) { if (note is null) return; SelectedNote = note; IsEditingNote = true; }
    [RelayCommand] private async Task NoteList() { if (SelectedNote is null || await SelectedNote.FlushAsync()) IsEditingNote = false; }
    [RelayCommand] private void OpenTask(TaskEditor? task) { if (task is null) return; SelectedTask = task; IsEditingTask = true; FocusRequested?.Invoke("taskBody"); }
    [RelayCommand] private async Task TaskList() { if (SelectedTask is null || await SelectedTask.FlushAsync()) { IsEditingTask = false; SelectedTask = null; } }
    [RelayCommand] private void EditSnippet(SnippetEditor? snippet) { if (snippet is null) return; SelectedSnippet = snippet; IsEditingSnippet = true; }
    [RelayCommand] private async Task SnippetList() { if (SelectedSnippet is null || await SelectedSnippet.FlushAsync()) IsEditingSnippet = false; }
    [RelayCommand] private void CopySavedSnippet(SnippetEditor? snippet)
    {
        if (snippet is not null) TryAction(() => { interaction.CopyText(snippet.Value); foreach (var item in snippets) item.Copied = false; snippet.Copied = true; ShowFeedback("Copied to clipboard"); _ = ResetCopied(snippet); });
    }
    private async Task ResetCopied(SnippetEditor snippet)
    { try { await Task.Delay(1800,lifetime.Token); snippet.Copied = false; } catch (OperationCanceledException) { } }
    private void ShowFeedback(string message)
    { Status = message; _ = ClearFeedback(message,++feedbackRevision); }
    private async Task ClearFeedback(string message, int revision)
    { try { await Task.Delay(2500,lifetime.Token); if (revision == feedbackRevision && Status == message) Status = ""; } catch (OperationCanceledException) { } }
    [RelayCommand] private void ClearNoteSearch() => NoteSearch = "";
    [RelayCommand] private void ClearSnippetSearch() { SnippetSearch = ""; TagFilter = ""; }
    [RelayCommand] private async Task SelectCity(Place? place) { if (place is not null) { SelectedPlace = place; await UseCity(); } }
    [RelayCommand] private async Task SaveClipboard() => await Guard(async () =>
    {
        var value = interaction.PasteText();
        if (value.Length == 0) { Status = "The clipboard has no text to save."; return; }
        var snippet = SnippetCapture.FromClipboard(value, DateTimeOffset.UtcNow);
        await store.SaveAsync(snippet); AddSnippetEditor(snippet); SnippetSearch = TagFilter = ""; FilterSnippets();
        ShowFeedback("Saved from clipboard");
    });
    [RelayCommand] private void ToggleMusicSize() { if (MusicSection == 1) MusicExpanded = !MusicExpanded; }
    public async Task FocusSearchAsync()
    {
        if (SelectedTab == 0) { await NoteList(); FocusRequested?.Invoke("noteSearch"); }
        else if (SelectedTab == 6) { await SnippetList(); FocusRequested?.Invoke("snippetSearch"); }
    }
    [RelayCommand] private void LocationSettings() => TryAction(() => interaction.Open("ms-settings:privacy-location"));
    [RelayCommand] private async Task UseAutomaticLocation()
    {
        Settings.WeatherLocationMode = WeatherLocationMode.Automatic;
        await RequestLocationAsync();
    }
    public async Task ForegroundOpenedAsync()
    {
        if (Settings.WeatherLocationMode == WeatherLocationMode.Automatic && !Settings.LocationPermissionRequested)
            await RequestLocationAsync();
    }
    private async Task RequestLocationAsync()
    {
        if (!Expanded || RequestingLocation) return;
        RequestingLocation = true;
        try
        {
            var result = await location.LocateAsync(true, lifetime.Token);
            LocationStatus = result.Message; LocationUnavailable = result.State != LocationState.Available;
            await SaveSettingsQuietly();
        }
        catch (OperationCanceledException) { }
        finally { RequestingLocation = false; }
        await RefreshWeather();
    }
    public void Resumed() => nextWeather = DateTimeOffset.MinValue;
}
