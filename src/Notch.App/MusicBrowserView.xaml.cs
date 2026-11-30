using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Controls.Primitives;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Notch.App.ViewModels;
using Notch.Infrastructure.Windows;

namespace Notch.App;

public partial class MusicBrowserView : UserControl, IDisposable
{
    public string[] Sections { get; } = ["Spotify", "SoundCloud", "All players"];
    private readonly Dictionary<int, WebView2CompositionControl> browsers = [];
    private readonly Dictionary<int, (bool? Loaded, string Detail)> navigation = [];
    private readonly HashSet<Window> popups = [];
    private readonly SemaphoreSlim updateGate = new(1, 1);
    private CoreWebView2Environment? environment;
    private MainViewModel? vm;
    private bool transitioning, disposed;
    public bool HasLoginPopup => popups.Count > 0;
    internal object Diagnostics => new
    {
        initializedViews = browsers.Count,
        runtime = environment?.BrowserVersionString,
        status = BrowserStatus.Text,
        hosts = browsers.Values.Select(x => x.Source?.Host).ToArray(),
        services = navigation.Select(x => new { service = "SoundCloud", loaded = x.Value.Loaded, detail = x.Value.Detail }).ToArray(),
        browserMemoryMiB = environment?.GetProcessInfos().Sum(x =>
        {
            try { using var p = System.Diagnostics.Process.GetProcessById(x.ProcessId); return p.WorkingSet64 / 1048576d; }
            catch (ArgumentException) { return 0; }
        }) ?? 0
    };
    public event Action<Key, ModifierKeys>? ShortcutPressed;

    public MusicBrowserView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (vm is not null) vm.PropertyChanged -= Changed;
            vm = DataContext as MainViewModel;
            if (vm is not null) vm.PropertyChanged += Changed;
            _ = UpdateAsync();
        };
        IsVisibleChanged += (_, _) => _ = UpdateAsync();
    }
    private const string SoundCloudHome = "https://soundcloud.com/";
    private void Changed(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.MusicSection) or nameof(MainViewModel.Expanded) or nameof(MainViewModel.SelectedTab)) _ = UpdateAsync();
    }
    public void SetTransitioning(bool value) { transitioning = value; _ = UpdateAsync(); }
    private async Task UpdateAsync()
    {
        await updateGate.WaitAsync();
        try
        {
            if (disposed || vm is null) return;
            var section = vm.MusicSection;
            var visible = IsVisible && vm.Expanded && vm.SelectedTab == 2 && !transitioning;
            BrowserArea.Visibility = section == 1 ? Visibility.Visible : Visibility.Collapsed;
            SpotifyNowPlaying.Visibility = section == 0 ? Visibility.Visible : Visibility.Collapsed;
            NowPlaying.Visibility = section == 2 ? Visibility.Visible : Visibility.Collapsed;
            foreach (var pair in browsers)
            {
                var show = visible && section == pair.Key && (!navigation.TryGetValue(pair.Key, out var state) || state.Loaded != false);
                pair.Value.Visibility = show ? Visibility.Visible : Visibility.Hidden;
                if (pair.Value.CoreWebView2 is { } core)
                {
                    if (show) core.Resume();
                    else if (!core.IsDocumentPlayingAudio) await core.TrySuspendAsync();
                }
            }
            if (!visible || section != 1) return;
            if (!browsers.TryGetValue(section, out var browser))
            {
                BrowserMessage.Visibility = Visibility.Visible; BrowserMessage.Text = "Loading music…";
                environment ??= await CoreWebView2Environment.CreateAsync(null, Path.Combine(vm.DataRoot, "Browser"));
                if (disposed) return;
                var background = ((System.Windows.Media.SolidColorBrush)FindResource("Shell")).Color;
                // Visual hosting works inside the transparent, antialiased shell.
                browser = new WebView2CompositionControl { DefaultBackgroundColor = System.Drawing.Color.FromArgb(background.A, background.R, background.G, background.B) };
                var options = environment.CreateCoreWebView2ControllerOptions();
                options.ProfileName = "SoundCloud";
                BrowserHost.Children.Add(browser); browsers[section] = browser;
                await browser.EnsureCoreWebView2Async(environment, options);
                if (disposed) return;
                Configure(browser, section);
                browser.Source = new Uri(SoundCloudHome);
            }
            browser.CoreWebView2?.Resume();
            ApplyNavigationState(section);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (disposed) return;
            foreach (var failed in browsers.Where(x => x.Value.CoreWebView2 is null).ToArray())
            { BrowserHost.Children.Remove(failed.Value); failed.Value.Dispose(); browsers.Remove(failed.Key); }
            BrowserStatus.Text = "Embedded browser unavailable";
            BrowserMessage.Visibility = Visibility.Visible;
            BrowserMessage.Text = "SoundCloud could not open here.\nUse Open SoundCloud below to continue in your browser.";
        }
        finally { updateGate.Release(); }
    }
    private void Configure(WebView2CompositionControl browser, int section)
    {
        var core = browser.CoreWebView2;
        ulong latestNavigation = 0;
        // Remote music pages have no host objects, file access, or app message bridge.
        core.Settings.AreHostObjectsAllowed = false;
        core.Settings.IsWebMessageEnabled = false;
        core.Settings.AreDevToolsEnabled = false;
        core.NewWindowRequested += async (_, e) => await OpenPopupAsync(e, core.Profile.ProfileName);
        core.NavigationStarting += (_, e) =>
        {
            latestNavigation = e.NavigationId;
            navigation[section] = (null, "Loading");
            if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out var uri)) { e.Cancel = true; return; }
            if (uri.Scheme is "https" or "http" or "about") return;
            e.Cancel = true; OpenExternal(uri);
        };
        core.NavigationCompleted += (_, e) =>
        {
            if (disposed || e.NavigationId != latestNavigation) return;
            // A service can cancel a navigation to redirect/open another route. Keep its current page available.
            if (e.WebErrorStatus == CoreWebView2WebErrorStatus.OperationCanceled) return;
            navigation[section] = (e.IsSuccess, $"{(e.IsSuccess ? "Loaded" : e.WebErrorStatus.ToString())} (HTTP {e.HttpStatusCode})");
            if (vm?.MusicSection == section) ApplyNavigationState(section);
        };
        core.ProcessFailed += (_, _) =>
        {
            if (disposed) return;
            BrowserStatus.Text = "Browser stopped · reload to recover";
        };
        browser.PreviewKeyDown += (_, e) =>
        {
            var key = e.Key;
            var modifiers = Keyboard.Modifiers;
            if (key == Key.Escape || modifiers == ModifierKeys.Control && key is >= Key.D1 and <= Key.D8)
            {
                e.Handled = true;
                Dispatcher.BeginInvoke(() => ShortcutPressed?.Invoke(key, modifiers));
            }
        };
    }
    private void ApplyNavigationState(int section)
    {
        if (!browsers.TryGetValue(section, out var browser)) return;
        var state = navigation.GetValueOrDefault(section);
        var show = vm?.Expanded == true && IsVisible && vm.MusicSection == section && !transitioning && state.Loaded != false;
        browser.Visibility = show ? Visibility.Visible : Visibility.Hidden;
        BrowserMessage.Visibility = state.Loaded == true ? Visibility.Collapsed : Visibility.Visible;
        BrowserMessage.Text = state.Loaded == false ? "The service could not load. Try Reload or open it externally." : "Loading music…";
        BrowserStatus.Text = state.Loaded switch { true => "Browse your library · service playback rules apply", false => "Could not load this service", _ => "Loading music…" };
    }
    private async Task OpenPopupAsync(CoreWebView2NewWindowRequestedEventArgs e, string profile)
    {
        var deferral = e.GetDeferral();
        WebView2? view = null; Window? popup = null;
        try
        {
            e.Handled = true;
            if (disposed || environment is null) return;
            view = new WebView2();
            popup = new Window { Owner = Window.GetWindow(this), Title = "Sign in to music", Width = 680, Height = 640,
                WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = view };
            popups.Add(popup);
            var owned = popup; var ownedView = view;
            popup.Closed += (_, _) => { popups.Remove(owned); ownedView.Dispose(); };
            popup.Show();
            var options = environment.CreateCoreWebView2ControllerOptions(); options.ProfileName = profile;
            await view.EnsureCoreWebView2Async(environment, options);
            if (disposed || !popup.IsVisible) return;
            view.CoreWebView2.Settings.AreHostObjectsAllowed = false;
            view.CoreWebView2.Settings.IsWebMessageEnabled = false;
            view.CoreWebView2.WindowCloseRequested += (_, _) => owned.Close();
            view.CoreWebView2.NewWindowRequested += async (_, args) => await OpenPopupAsync(args, profile);
            e.NewWindow = view.CoreWebView2;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            popup?.Close(); view?.Dispose();
            BrowserStatus.Text = "Sign-in popup unavailable · open service externally";
        }
        finally { deferral.Complete(); }
    }
    private WebView2CompositionControl? Current => vm is null ? null : browsers.GetValueOrDefault(vm.MusicSection);
    private void SeekStarted(object sender, MouseButtonEventArgs e) => vm?.BeginSeek(Equals(((Slider)sender).Tag,"spotify"));
    private async void SeekFinished(object sender, MouseButtonEventArgs e) { if (vm is not null) await vm.EndSeekAsync(Equals(((Slider)sender).Tag,"spotify")); }
    private async void SeekDragCompleted(object sender, DragCompletedEventArgs e) { if (vm is not null) await vm.EndSeekAsync(Equals(((Slider)sender).Tag,"spotify"),e.Canceled); }
    private void SeekKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Left or Key.Right or Key.Home or Key.End or Key.PageUp or Key.PageDown) vm?.BeginSeek(Equals(((Slider)sender).Tag,"spotify"));
    }
    private async void SeekKeyUp(object sender, KeyEventArgs e)
    {
        if (vm is not null && e.Key is Key.Left or Key.Right or Key.Home or Key.End or Key.PageUp or Key.PageDown)
            await vm.EndSeekAsync(Equals(((Slider)sender).Tag,"spotify"));
    }
    private void BackClick(object sender, RoutedEventArgs e) { if (Current?.CanGoBack == true) Current.GoBack(); }
    private void ReloadClick(object sender, RoutedEventArgs e) { if (Current?.CoreWebView2 is { } core) core.Reload(); else _ = UpdateAsync(); }
    private void HomeClick(object sender, RoutedEventArgs e) { if (Current is { } current) current.Source = new Uri(SoundCloudHome); }
    private void ExternalClick(object sender, RoutedEventArgs e)
    {
        if (vm is null) return;
        OpenExternal(Current?.Source ?? new Uri(SoundCloudHome));
    }
    private void OpenExternal(Uri uri)
    {
        if (uri.Scheme is not ("http" or "https" or "spotify" or "soundcloud")) return;
        try { WindowsServices.Open(uri.AbsoluteUri); } catch (Exception ex) { if (vm is not null) vm.Status = "Could not open the service: " + ex.Message; }
    }
    public void Dispose()
    {
        disposed = true;
        if (vm is not null) vm.PropertyChanged -= Changed;
        foreach (var popup in popups.ToArray()) popup.Close();
        foreach (var browser in browsers.Values) browser.Dispose();
        browsers.Clear();
    }
}
