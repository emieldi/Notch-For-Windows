using Windows.Media.Control;
using Windows.Storage.Streams;
using Notch.Core;

namespace Notch.Infrastructure.Windows;

public sealed class MediaProvider : IMediaProvider
{
    private GlobalSystemMediaTransportControlsSessionManager? manager;
    private readonly Dictionary<GlobalSystemMediaTransportControlsSession, string> ids = [];
    private readonly Dictionary<string, DateTimeOffset> paused = [];
    private readonly SemaphoreSlim gate = new(1, 1);
    private string? preferred;
    private string? selectedId;
    private bool disposed;
    private int dirty;
    public event Action? Changed;
    public IReadOnlyList<MediaItem> Sessions { get; private set; } = [];
    public MediaItem? Selected => Sessions.FirstOrDefault(x => x.Id == selectedId);
    public string Status { get; private set; } = "Discovering Windows media sessions…";
    public async Task InitializeAsync()
    {
        try
        {
            manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            manager.SessionsChanged += SessionsChanged; manager.CurrentSessionChanged += CurrentChanged;
            await Refresh();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { Status = "Windows media sessions unavailable"; Changed?.Invoke(); }
    }
    private async void SessionsChanged(GlobalSystemMediaTransportControlsSessionManager s, SessionsChangedEventArgs a) => await Refresh();
    private async void CurrentChanged(GlobalSystemMediaTransportControlsSessionManager s, CurrentSessionChangedEventArgs a) => await Refresh();
    private async void PropertiesChanged(GlobalSystemMediaTransportControlsSession s, MediaPropertiesChangedEventArgs a) => await Refresh();
    private async void PlaybackChanged(GlobalSystemMediaTransportControlsSession s, PlaybackInfoChangedEventArgs a) => await Refresh();
    private async void TimelineChanged(GlobalSystemMediaTransportControlsSession s, TimelinePropertiesChangedEventArgs a) => await Refresh();
    private async Task Refresh()
    {
        Interlocked.Exchange(ref dirty, 1);
        if (!await gate.WaitAsync(0)) return;
        try
        {
            do
            {
                Interlocked.Exchange(ref dirty, 0);
                if (disposed || manager is null) return;
                var sessions = manager.GetSessions().ToArray();
                foreach (var stale in ids.Keys.Except(sessions).ToArray()) { Unsubscribe(stale); ids.Remove(stale); }
                var result = new List<MediaItem>();
                foreach (var session in sessions)
                {
                    if (!ids.TryGetValue(session, out var id))
                    {
                        ids[session] = id = Guid.NewGuid().ToString("N");
                        session.MediaPropertiesChanged += PropertiesChanged; session.PlaybackInfoChanged += PlaybackChanged; session.TimelinePropertiesChanged += TimelineChanged;
                    }
                    try
                    {
                        var metadata = await session.TryGetMediaPropertiesAsync(); var playback = session.GetPlaybackInfo(); var controls = playback.Controls; var timeline = session.GetTimelineProperties();
                        var playing = playback.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                        if (playing) paused.Remove(id); else paused.TryAdd(id, DateTimeOffset.UtcNow);
                        byte[]? artwork = null;
                        if (metadata.Thumbnail is not null)
                        {
                            using var stream = await metadata.Thumbnail.OpenReadAsync();
                            if (stream.Size is > 0 and < 4 * 1024 * 1024) { using var reader = new DataReader(stream); await reader.LoadAsync((uint)stream.Size); artwork = new byte[(int)stream.Size]; reader.ReadBytes(artwork); }
                        }
                        result.Add(new(id, session.SourceAppUserModelId, metadata.Title, metadata.Artist, playing, paused.GetValueOrDefault(id), timeline.Position, timeline.EndTime - timeline.StartTime,
                            controls.IsPreviousEnabled, controls.IsPlayPauseToggleEnabled || (playing ? controls.IsPauseEnabled : controls.IsPlayEnabled), controls.IsNextEnabled, controls.IsPlaybackPositionEnabled, artwork, timeline.LastUpdatedTime));
                    }
                    catch (Exception ex) when (ex is not OutOfMemoryException) { /* A removed session must not prevent the others from appearing. */ }
                }
                var windowsCurrent = manager.GetCurrentSession(); var currentId = windowsCurrent is not null && ids.TryGetValue(windowsCurrent, out var current) ? current : null;
                selectedId = result.FirstOrDefault(x => x.Id == preferred)?.Id
                    ?? result.FirstOrDefault(x => x.Id == currentId && x.Playing)?.Id
                    ?? result.FirstOrDefault(x => x.Playing)?.Id
                    ?? result.FirstOrDefault(x => x.Id == currentId)?.Id;
                if (preferred is not null && !result.Any(x => x.Id == preferred)) preferred = null;
                Sessions = result; Status = result.Count == 0 ? "No Windows media session. Start playback in a supported app or browser." : "Controls target the selected Windows media session"; Changed?.Invoke();
            } while (Volatile.Read(ref dirty) != 0);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { Status = "Windows media session disconnected"; Changed?.Invoke(); }
        finally { gate.Release(); }
    }
    public void Select(string id) { if (Sessions.Any(x => x.Id == id)) { preferred = selectedId = id; Changed?.Invoke(); } }
    public async Task ControlAsync(string action, TimeSpan? position = null, string? sessionId = null)
    {
        await gate.WaitAsync();
        try
        {
            if (disposed) return;
            var target = sessionId ?? selectedId;
            var item = Sessions.FirstOrDefault(x => x.Id == target); var session = ids.FirstOrDefault(x => x.Value == target).Key;
            if (item is null || session is null) return;
            var success = action switch
            {
                "previous" when item.CanPrevious => await session.TrySkipPreviousAsync(),
                "next" when item.CanNext => await session.TrySkipNextAsync(),
                "toggle" when item.CanToggle => item.Playing ? await session.TryPauseAsync() : await session.TryPlayAsync(),
                "seek" when item.CanSeek && position is not null => await session.TryChangePlaybackPositionAsync(Math.Clamp(position.Value.Ticks, 0, item.Duration.Ticks)),
                _ => false
            };
            if (!success) throw new InvalidOperationException("The selected session did not accept this control.");
        }
        finally { gate.Release(); }
        await Refresh();
    }
    private void Unsubscribe(GlobalSystemMediaTransportControlsSession s) { s.MediaPropertiesChanged -= PropertiesChanged; s.PlaybackInfoChanged -= PlaybackChanged; s.TimelinePropertiesChanged -= TimelineChanged; }
    public async ValueTask DisposeAsync()
    {
        if (disposed) return;
        disposed = true;
        await gate.WaitAsync();
        try
        {
            if (manager is not null) { manager.SessionsChanged -= SessionsChanged; manager.CurrentSessionChanged -= CurrentChanged; }
            foreach (var s in ids.Keys) Unsubscribe(s); ids.Clear(); manager = null;
        }
        finally { gate.Release(); }
    }
}
