using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Channels;
using Notch.Core;
namespace Notch.Infrastructure.Windows;

public sealed class CodexActivityInbox(LocalStore store, SettingsStore settings, ActivityTracker tracker) : IDisposable
{
    private FileSystemWatcher? watcher;
    private bool disposed;
    private readonly CancellationTokenSource lifetime = new();
    private readonly Channel<string> queue = Channel.CreateUnbounded<string>(new UnboundedChannelOptions { SingleReader = true });
    private static readonly JsonSerializerOptions Json = new() { Converters = { new JsonStringEnumConverter() } };
    public event Action? Changed;
    public event Action<CodexEvent>? Completed;
    public bool HasObservedEvents { get; private set; }
    public string Status { get; private set; } = "Setup required · no trusted lifecycle hooks observed";
    public void Start()
    {
        if (watcher is not null) return;
        AlignInstalledBridge();
        watcher = new(store.EventRoot, "*.json");
        watcher.Created += (_, e) => queue.Writer.TryWrite(e.FullPath);
        watcher.Changed += (_, e) => queue.Writer.TryWrite(e.FullPath);
        watcher.Renamed += (_, e) => queue.Writer.TryWrite(e.FullPath);
        watcher.Error += (_, _) => { foreach (var file in Directory.GetFiles(store.EventRoot, "*.json")) queue.Writer.TryWrite(file); };
        watcher.EnableRaisingEvents = true;
        foreach (var file in Directory.GetFiles(store.EventRoot, "*.json")) queue.Writer.TryWrite(file);
        _ = Task.Run(Consume);
    }
    private void AlignInstalledBridge()
    {
        // Windows can redirect AppData for a packaged parent. Keep an already
        // installed bridge pointed at this instance's actual data directory.
        var destination = Path.Combine(store.Root, "CodexBridge", "event-directory.txt");
        if (!File.Exists(destination)) return;
        var temporary = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            var expected = Path.GetFullPath(store.EventRoot);
            if (string.Equals(File.ReadAllText(destination).Trim(), expected, StringComparison.OrdinalIgnoreCase)) return;
            File.WriteAllText(temporary, expected);
            File.Replace(temporary, destination, destination + ".notch.bak");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status = "Activity routing could not be updated · check bridge setup";
        }
        finally
        {
            try { if (File.Exists(temporary)) File.Delete(temporary); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }
    private async Task Consume()
    {
        try
        {
            await foreach (var file in queue.Reader.ReadAllAsync(lifetime.Token))
            {
                try
                {
                    if (!File.Exists(file) || new FileInfo(file).Length > 16384) continue;
                    var e = JsonSerializer.Deserialize<CodexEvent>(await File.ReadAllTextAsync(file, lifetime.Token), Json);
                    if (e is null || e.SchemaVersion != 1 || e.Source is not ("codex-hook" or "codex-notify") || e.OccurredAtUtc < DateTimeOffset.UtcNow.AddDays(-1)) { File.Delete(file); continue; }
                    if (await store.ConsumeEventAsync(e.EventId))
                    {
                        bool complete;
                        lock (tracker) complete = tracker.Apply(e, DateTimeOffset.UtcNow, settings.Value.CompletionVerified);
                        HasObservedEvents = true;
                        Status = settings.Value.CompletionVerified ? "Lifecycle events connected" : "Limited mode · Codex stopped — check app";
                        Changed?.Invoke(); if (complete) Completed?.Invoke(e);
                    }
                    File.Delete(file);
                }
                catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { Status = "Lifecycle event could not be read"; Changed?.Invoke(); }
            }
        }
        catch (OperationCanceledException) { }
    }
    public void Dispose() { if (disposed) return; disposed = true; watcher?.Dispose(); lifetime.Cancel(); queue.Writer.TryComplete(); lifetime.Dispose(); }
}
