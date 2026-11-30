using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Notch.Core;

namespace Notch.App.ViewModels;

public partial class MainViewModel
{
    [ObservableProperty] private MediaItem? spotifyMedia;
    [ObservableProperty] private ImageSource? spotifyArtwork;
    [ObservableProperty] private double spotifySeekSeconds;
    [ObservableProperty] private string spotifyPositionText = "0:00";
    [ObservableProperty] private string spotifyDurationText = "0:00";
    [ObservableProperty] private string spotifyPlaybackState = "Nothing playing";
    [ObservableProperty] private string playbackState = "Nothing playing";
    [ObservableProperty] private string positionText = "0:00";
    [ObservableProperty] private string durationText = "0:00";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasPreviewMedia)), NotifyPropertyChangedFor(nameof(PreviewHeight))]
    private MediaItem? previewMedia;
    [ObservableProperty] private ImageSource? previewArtwork;
    public bool HasPreviewMedia => PreviewMedia is not null;
    public bool HasSpotifyMedia => SpotifyMedia is not null;
    public bool ShowSpotifySourcePicker => MediaSessions.Length > 0 && SpotifyMedia?.IsSpotify != true;
    public bool HasMedia => SelectedMedia is not null;
    public bool CanSeekSpotify => SpotifyMedia is { CanSeek: true } item && item.Duration > TimeSpan.Zero;
    public bool CanSeekMedia => SelectedMedia is { CanSeek: true } item && item.Duration > TimeSpan.Zero;
    public bool SeekingSpotify { get; set; }
    public bool SeekingMedia { get; set; }
    private bool updatingSpotify;
    private string? spotifyOverrideId, seekingSessionId, seekingSpotifySessionId;

    partial void OnSpotifyMediaChanged(MediaItem? value)
    {
        if (!updatingSpotify) spotifyOverrideId = value?.Id;
        SpotifyArtwork = Decode(value?.Artwork);
        OnPropertyChanged(nameof(HasSpotifyMedia)); OnPropertyChanged(nameof(CanSeekSpotify));
        OnPropertyChanged(nameof(ShowSpotifySourcePicker));
        SpotifyPlaybackState = value is null ? "Nothing playing" : value.Playing ? "Playing" : "Paused";
        UpdatePlaybackProgress();
    }
    private void UpdateSpotify()
    {
        if (spotifyOverrideId is not null && !MediaSessions.Any(x => x.Id == spotifyOverrideId)) spotifyOverrideId = null;
        updatingSpotify = true;
        try
        {
            SpotifyMedia = MediaSessions.FirstOrDefault(x => x.Id == spotifyOverrideId)
                ?? MediaSessions.FirstOrDefault(x => x.IsSpotify && x.Playing)
                ?? MediaSessions.FirstOrDefault(x => x.IsSpotify);
        }
        finally { updatingSpotify = false; }
        OnPropertyChanged(nameof(HasMedia)); OnPropertyChanged(nameof(CanSeekMedia));
        OnPropertyChanged(nameof(ShowSpotifySourcePicker));
        PlaybackState = SelectedMedia is null ? "Nothing playing" : SelectedMedia.Playing ? "Playing" : "Paused";
    }
    private static string PlaybackClock(TimeSpan time) => time.TotalHours >= 1 ? time.ToString(@"h\:mm\:ss") : time.ToString(@"m\:ss");
    private void UpdatePreviewMedia()
    {
        PreviewMedia = SelectedMedia is { Playing: true } selected ? selected : MediaSessions.FirstOrDefault(x => x.Playing);
        PreviewArtwork = ReferenceEquals(PreviewMedia,SelectedMedia) ? Artwork : Decode(PreviewMedia?.Artwork);
    }
    [RelayCommand] private async Task PreviewMediaControl(string action)
    {
        if (PreviewMedia is { } track) await Guard(() => media.ControlAsync(action,null,track.Id));
    }
    private void UpdatePlaybackProgress()
    {
        if (!SeekingSpotify) SpotifySeekSeconds = SpotifyMedia?.PositionAt(DateTimeOffset.UtcNow).TotalSeconds ?? 0;
        if (!SeekingMedia) SeekSeconds = SelectedMedia?.PositionAt(DateTimeOffset.UtcNow).TotalSeconds ?? 0;
        SpotifyPositionText = PlaybackClock(TimeSpan.FromSeconds(Math.Max(0,SpotifySeekSeconds)));
        SpotifyDurationText = SpotifyMedia is { Duration: var duration } && duration > TimeSpan.Zero ? PlaybackClock(duration) : "—:—";
        PositionText = PlaybackClock(TimeSpan.FromSeconds(Math.Max(0,SeekSeconds)));
        DurationText = SelectedMedia is { Duration: var total } && total > TimeSpan.Zero ? PlaybackClock(total) : "—:—";
    }
    [RelayCommand] private async Task SpotifyControl(string action)
    {
        if (SpotifyMedia is not { } track) return;
        await Guard(() => media.ControlAsync(action, action == "seek" ? TimeSpan.FromSeconds(SpotifySeekSeconds) : null, track.Id));
    }
    [RelayCommand] private void OpenSpotify() => TryAction(() =>
    {
        try { interaction.Open("spotify:"); }
        catch { interaction.Open("https://open.spotify.com/"); }
    });
    public void BeginSeek(bool spotify)
    {
        if (spotify) { SeekingSpotify = true; seekingSpotifySessionId = SpotifyMedia?.Id; }
        else { SeekingMedia = true; seekingSessionId = SelectedMedia?.Id; }
    }
    public async Task EndSeekAsync(bool spotify, bool cancelled = false)
    {
        var active = spotify ? SeekingSpotify : SeekingMedia;
        if (spotify) SeekingSpotify = false; else SeekingMedia = false;
        if (!active || cancelled) { UpdatePlaybackProgress(); return; }
        var id = spotify ? seekingSpotifySessionId : seekingSessionId;
        var track = spotify ? SpotifyMedia : SelectedMedia;
        if (id is null || track?.Id != id || !track.CanSeek) { UpdatePlaybackProgress(); return; }
        var seconds = spotify ? SpotifySeekSeconds : SeekSeconds;
        await Guard(() => media.ControlAsync("seek", TimeSpan.FromSeconds(seconds), id));
        UpdatePlaybackProgress();
    }
}
