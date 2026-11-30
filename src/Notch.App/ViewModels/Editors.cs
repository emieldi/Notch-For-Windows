using CommunityToolkit.Mvvm.ComponentModel;
using System.IO;
using Notch.Core;

namespace Notch.App.ViewModels;

public abstract class AutosaveEditor : ObservableObject
{
    private CancellationTokenSource? delay;
    private readonly SemaphoreSlim gate = new(1, 1);
    private int revision;
    private int savedRevision;
    private string saveStatus = "Saved locally";
    public string SaveStatus { get => saveStatus; protected set { if (SetProperty(ref saveStatus, value)) OnPropertyChanged(nameof(SaveFailed)); } }
    public bool SaveFailed => SaveStatus.StartsWith("Save failed", StringComparison.Ordinal);
    public event Action? Saved;
    protected void Dirty()
    {
        revision++; SaveStatus = "Saving…"; delay?.Cancel(); delay?.Dispose(); delay = new();
        _ = Schedule(delay.Token);
    }
    private async Task Schedule(CancellationToken ct)
    {
        try { await Task.Delay(350, ct); await FlushAsync(); } catch (OperationCanceledException) { }
    }
    public async Task<bool> FlushAsync()
    {
        delay?.Cancel();
        await gate.WaitAsync();
        try
        {
            if (revision == savedRevision) return true;
            var saving = revision;
            await SaveCoreAsync(); savedRevision = saving;
            SaveStatus = revision == saving ? "Saved locally" : "Saving…";
            Saved?.Invoke(); return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
        { SaveStatus = "Save failed · contents retained · use Retry save"; return false; }
        finally { gate.Release(); }
    }
    protected abstract Task SaveCoreAsync();
}
public sealed class NoteEditor(IContentRepository repository, Note note) : AutosaveEditor
{
    public Guid Id { get; } = note.Id;
    private string title = note.Title, text = note.Text;
    private bool pinned = note.Pinned;
    public DateTimeOffset ModifiedUtc { get; private set; } = note.ModifiedUtc;
    public string Title { get => title; set { if (SetProperty(ref title, value)) Dirty(); } }
    public string Text { get => text; set { if (SetProperty(ref text, value)) { OnPropertyChanged(nameof(Preview)); Dirty(); } } }
    public string Preview => Text.ReplaceLineEndings(" ");
    public bool Pinned { get => pinned; set { if (SetProperty(ref pinned, value)) Dirty(); } }
    protected override Task SaveCoreAsync() { ModifiedUtc = DateTimeOffset.UtcNow; return repository.SaveAsync(new Note(Id, Title, Text, Pinned, ModifiedUtc)); }
}
public sealed class TaskEditor(IContentRepository repository, Todo task) : AutosaveEditor
{
    public Guid Id { get; } = task.Id;
    private string text = task.Text;
    private bool completed = task.Completed;
    public int Position { get; set; } = task.Position;
    public string Text { get => text; set { if (SetProperty(ref text, value)) Dirty(); } }
    public bool Completed { get => completed; set { if (SetProperty(ref completed, value)) { Dirty(); CompletionChanged?.Invoke(); } } }
    public event Action? CompletionChanged;
    protected override Task SaveCoreAsync() => repository.SaveAsync(new Todo(Id, Text, Completed, Position, DateTimeOffset.UtcNow));
    public void SavePosition() => Dirty();
}
public sealed class SnippetEditor(IContentRepository repository, Snippet snippet) : AutosaveEditor
{
    private bool copied;
    public bool Copied { get => copied; set { if (SetProperty(ref copied, value)) OnPropertyChanged(nameof(CopyLabel)); } }
    public string CopyLabel => Copied ? "Copied!" : "Copy";
    public Guid Id { get; } = snippet.Id;
    private string title = snippet.Title, value = snippet.Value, tags = string.Join(", ", snippet.Tags);
    private bool pinned = snippet.Pinned;
    public DateTimeOffset ModifiedUtc { get; private set; } = snippet.ModifiedUtc;
    public string Title { get => title; set { if (SetProperty(ref title, value)) Dirty(); } }
    public string Value { get => value; set { if (SetProperty(ref this.value, value)) { OnPropertyChanged(nameof(Preview)); Dirty(); } } }
    public string Preview => Value.ReplaceLineEndings(" ");
    public string Tags { get => tags; set { if (SetProperty(ref tags, value)) Dirty(); } }
    public bool Pinned { get => pinned; set { if (SetProperty(ref pinned, value)) Dirty(); } }
    protected override Task SaveCoreAsync() { ModifiedUtc = DateTimeOffset.UtcNow; return repository.SaveAsync(new Snippet(Id, Title, Value, Tags.Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(), Pinned, ModifiedUtc)); }
}
