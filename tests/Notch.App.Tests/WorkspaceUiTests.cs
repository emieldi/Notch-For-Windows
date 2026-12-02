using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Notch.App;
using Notch.App.ViewModels;
using Notch.Core;
using Notch.Infrastructure.Windows;
using Xunit;

namespace Notch.App.Tests;

public class WorkspaceUiTests(Xunit.Abstractions.ITestOutputHelper outputLog)
{
    private static readonly Lazy<Task<Dispatcher>> Ui = new(() =>
    {
        var ready = new TaskCompletionSource<Dispatcher>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Notch;component/Theme.xaml") });
                ready.SetResult(Dispatcher.CurrentDispatcher); Dispatcher.Run();
            }
            catch (Exception ex) { ready.TrySetException(ex); }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); return ready.Task;
    });
    private static async Task OnUi(Func<Task> action) => await (await Ui.Value).InvokeAsync(action).Task.Unwrap();
    private static void RenderWindow(Window window,string name)
    {
        var output=Environment.GetEnvironmentVariable("NOTCH_UI_RENDER_DIR");
        if(output is null) return;
        Directory.CreateDirectory(output);
        var bitmap=new RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth*2),(int)Math.Ceiling(window.ActualHeight*2),192,192,PixelFormats.Pbgra32);
        bitmap.Render(window);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file=File.Create(Path.Combine(output,name+"-200.png"));encoder.Save(file);
    }

    [Fact] public async Task PreviewControlsRouteOnlyExplicitNavigationAndRetainExactCopiedText() => await OnUi(async () =>
    {
        await using var context = await Context.Create(); var vm = context.Vm;
        var opened = new List<int>(); var focused = new List<string>();
        vm.OpenTabRequested += opened.Add; vm.FocusRequested += focused.Add;
        var window = new ShellWindow { DataContext = vm };
        window.ShowState(false, true);
        var preview = (Grid)window.FindName("PreviewView");
        var previewRoot = (FrameworkElement)window.Content;
        previewRoot.Measure(new Size(320,240)); previewRoot.Arrange(new Rect(0,0,320,240)); previewRoot.UpdateLayout();
        var previewOutput = Environment.GetEnvironmentVariable("NOTCH_UI_RENDER_DIR");
        if (previewOutput is not null)
        {
            Directory.CreateDirectory(previewOutput);
            var bitmap = new RenderTargetBitmap(320,240,96,96,PixelFormats.Pbgra32); bitmap.Render(previewRoot);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var file = File.Create(Path.Combine(previewOutput,"hover-100.png")); encoder.Save(file);
        }
        var buttons = Descendants<Button>(preview).ToArray();
        var media = buttons.First(x => Equals(x.CommandParameter, "toggle"));
        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)media.Command).ExecuteAsync(media.CommandParameter);
        Assert.Empty(opened); Assert.False(vm.Expanded);
        context.Interaction.Clipboard = " 0012\r\nZoë 雪\n ";
        await vm.SaveClipboardCommand.ExecuteAsync(null);
        var snippet = Assert.Single(vm.VisibleSnippets);
        vm.CopySavedSnippetCommand.Execute(snippet);
        Assert.Equal(context.Interaction.Clipboard, context.Interaction.Copied); Assert.Empty(opened);
        var task = buttons.Single(x => Equals(x.Content, "Tasks")); task.Command.Execute(null);
        Assert.Equal([1], opened); Assert.Equal(["task"], focused);
        var note = buttons.Single(x => Equals(x.Content, "Notes"));
        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)note.Command).ExecuteAsync(null);
        Assert.Equal([1,0], opened); Assert.False(vm.IsEditingNote); Assert.Equal(["task"], focused);
        Assert.Empty(await context.Store.NotesAsync());
        Assert.Empty(await context.Store.TasksAsync());
        await vm.NewNoteCommand.ExecuteAsync(null); var draft = vm.SelectedNote;
        draft!.Text = "Keep this draft when opening the list.";
        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)note.Command).ExecuteAsync(null);
        Assert.False(vm.IsEditingNote); Assert.Same(draft, vm.SelectedNote);
        Assert.Equal(draft.Text, Assert.Single(await context.Store.NotesAsync()).Text);
        Assert.Equal(context.Interaction.Clipboard, Assert.Single(await context.Store.SnippetsAsync()).Value);
        Assert.Empty(Descendants<FrameworkElement>(window).OfType<Microsoft.Web.WebView2.Wpf.IWebView2>());
        window.Close();
    });

    [Fact] public async Task AllSevenTabsRenderAtThreeScalesWithoutStartingMusicBrowsers() => await OnUi(async () =>
    {
        await using var context = await Context.Create(); var vm = context.Vm;
        var note = new NoteEditor(context.Store, new(Guid.NewGuid(), "A useful thought", "A clean space to write.\nYour notes are saved locally.", true, DateTimeOffset.UtcNow));
        context.Media.Set([Track("spotify","Spotify.exe","Your current song")]);
        vm.VisibleNotes = [note]; vm.SelectedNote = note;
        vm.VisibleTasks = [new(context.Store, new(Guid.NewGuid(), "Try the new quick controls", false, 0, DateTimeOffset.UtcNow))];
        vm.VisibleSnippets = [new(context.Store, SnippetCapture.FromClipboard(" 0012\nSaved exactly as copied", DateTimeOffset.UtcNow))];
        vm.OverviewQuotas = [new("5-hour", 38, "62% remaining", "Resets in 2h 18m", "", Brushes.LightSteelBlue), new("7-day", 20, "80% remaining", "Resets in 3d 4h", "", Brushes.LightSteelBlue)];
        vm.CodexStatus = "Connected"; vm.CodexConnected = true; vm.ActivityOverview = "No active chats";
        var window = new ShellWindow { DataContext = vm }; vm.Expanded = true; window.ShowState(true, false);
        var root = (FrameworkElement)window.Content;
        var output = Environment.GetEnvironmentVariable("NOTCH_UI_RENDER_DIR");
        foreach (var scale in new[] {1d, 1.5, 2d})
        {
            for (var tab = 0; tab < vm.Tabs.Count; tab++)
            {
                vm.SelectedTab = tab;
                if (tab == 3)
                {
                    vm.OverviewQuotas = [new("Codex · 5-hour",62,"62% remaining","Resets in 2h 18m","",Brushes.LightSteelBlue),new("Codex · 7-day",80,"80% remaining","Resets in 3d 4h","",Brushes.LightSteelBlue)];
                    vm.Quotas = vm.OverviewQuotas;
                    vm.CodexStatus = "Connected"; vm.CodexConnected = true;
                }
                root.Measure(new Size(520,390)); root.Arrange(new Rect(0,0,520,390)); root.UpdateLayout();
                Assert.Equal(520, root.ActualWidth); Assert.Equal(390, root.ActualHeight);
                var navigation=(ListBox)window.FindName("TopTabs");
                foreach(var label in Descendants<TextBlock>(navigation).Where(x=>x.DataContext is Notch.App.ViewModels.TabItem tabItem && x.Text==tabItem.Label))
                {
                    var labelBounds=label.TransformToAncestor(navigation).TransformBounds(new Rect(label.RenderSize));
                    Assert.InRange(labelBounds.Top,0,navigation.ActualHeight);
                    Assert.True(labelBounds.Bottom<=navigation.ActualHeight+.5,$"Navigation label {label.Text} must be fully visible.");
                }
                var bitmap = new RenderTargetBitmap((int)(520*scale), (int)(390*scale), 96*scale, 96*scale, PixelFormats.Pbgra32);
                bitmap.Render(root);
                if (output is not null)
                {
                    Directory.CreateDirectory(output); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
                    using var file = File.Create(Path.Combine(output,$"tab-{tab}-{scale*100:0}.png")); encoder.Save(file);
                }
            }
        }
        Assert.Empty(Descendants<FrameworkElement>(window).OfType<Microsoft.Web.WebView2.Wpf.IWebView2>());
        if (output is not null)
        {
            var settingsWindow = new SettingsWindow(vm);
            var settingsRoot = (FrameworkElement)settingsWindow.Content;
            settingsRoot.Measure(new Size(430,550)); settingsRoot.Arrange(new Rect(0,0,430,550)); settingsRoot.UpdateLayout();
            Assert.Contains("Primary monitor (automatic)",Descendants<TextBlock>((ComboBox)settingsWindow.FindName("MonitorPicker")).Select(x=>x.Text));
            var settingsBitmap = new RenderTargetBitmap(860,1100,192,192,PixelFormats.Pbgra32); settingsBitmap.Render(settingsRoot);
            var settingsEncoder = new PngBitmapEncoder(); settingsEncoder.Frames.Add(BitmapFrame.Create(settingsBitmap));
            using var settingsFile = File.Create(Path.Combine(output,"settings-200.png")); settingsEncoder.Save(settingsFile);
            settingsWindow.Close();
        }
        window.Close();
    });
    [Fact] public async Task FullWidthEditorsSaveExactContentWhenReturningToTheirLists() => await OnUi(async () =>
    {
        await using var context = await Context.Create(); var vm = context.Vm;
        var window = new ShellWindow { DataContext = vm }; vm.Expanded = true; window.ShowState(true,false);
        var root = (FrameworkElement)window.Content;
        await vm.NewNoteCommand.ExecuteAsync(null);
        const string text = " 0012\r\nA little room to think.\nZoë 雪\t ";
        vm.SelectedNote!.Text = text;
        var output = Environment.GetEnvironmentVariable("NOTCH_UI_RENDER_DIR");
        foreach (var scale in new[] {1d,1.5,2d})
        {
            root.Measure(new Size(520,390)); root.Arrange(new Rect(0,0,520,390)); root.UpdateLayout();
            var body = (TextBox)window.FindName("NoteBody"); Assert.True(body.ActualWidth > 450); Assert.True(body.ActualHeight > 100);
            outputLog.WriteLine($"Scale {scale}: body {body.ActualWidth}x{body.ActualHeight}, viewport {body.ViewportHeight}, extent {body.ExtentHeight}, last character {body.GetRectFromCharacterIndex(text.Length-2)}");
            var title = (TextBox)window.FindName("NoteTitle"); Assert.True(title.ViewportHeight >= title.ExtentHeight - 0.5, "The single-line note title must not be clipped.");
            if (output is not null)
            {
                var bitmap = new RenderTargetBitmap((int)(520*scale),(int)(390*scale),96*scale,96*scale,PixelFormats.Pbgra32); bitmap.Render(root);
                var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using var file = File.Create(Path.Combine(output,$"note-editor-{scale*100:0}.png")); encoder.Save(file);
            }
        }
        await vm.NoteListCommand.ExecuteAsync(null); Assert.False(vm.IsEditingNote);
        Assert.Equal(text,Assert.Single(await context.Store.NotesAsync()).Text);
        vm.SelectedTab = 6; await vm.NewSnippetCommand.ExecuteAsync(null); vm.SelectedSnippet!.Value = text; vm.SelectedSnippet.Pinned = true;
        root.Measure(new Size(520,390)); root.Arrange(new Rect(0,0,520,390)); root.UpdateLayout();
        await vm.SnippetListCommand.ExecuteAsync(null); Assert.False(vm.IsEditingSnippet);
        var saved = Assert.Single(await context.Store.SnippetsAsync()); Assert.Equal(text,saved.Value); Assert.True(saved.Pinned);
        window.Close();
    });
    [Fact] public async Task OverflowingTasksOpenAFullEditorAndKeepTheirTextAndCompletion() => await OnUi(async () =>
    {
        await using var context = await Context.Create(); var vm = context.Vm;
        vm.SelectedTab = 1; vm.Expanded = true;
        vm.NewTaskText = "Buy milk"; await vm.AddTaskCommand.ExecuteAsync(null);
        var task = Assert.Single(vm.VisibleTasks);
        var window = new ShellWindow { DataContext = vm }; window.ShowState(true,false);
        var root = (FrameworkElement)window.Content;
        async Task Layout(double width = 520)
        {
            root.Measure(new Size(width,390)); root.Arrange(new Rect(0,0,width,390)); root.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        }
        Button OpenButton() => Descendants<Button>(root).Single(button => button.Name == "OpenTaskButton" && ReferenceEquals(button.DataContext,task));
        try
        {
            await Layout(); Assert.Equal(Visibility.Hidden,OpenButton().Visibility);
            task.Text = string.Concat(Enumerable.Repeat("Read the full task with all its details. ",12));
            await Layout(); Assert.Equal(Visibility.Visible,OpenButton().Visibility);
            var open = OpenButton(); open.Command.Execute(open.CommandParameter);
            await Layout(); Assert.True(vm.IsEditingTask); Assert.Same(task,vm.SelectedTask);
            var body = (TextBox)window.FindName("TaskBody");
            Assert.Equal(task.Text,body.Text); Assert.Equal(TextWrapping.Wrap,body.TextWrapping);
            Assert.True(body.ActualWidth > 450); Assert.True(body.ActualHeight > 100);
            const string text = " 0012\r\nRead all the details.\nZoë 雪\t ";
            body.Text = text; task.Completed = true;
            await vm.TaskListCommand.ExecuteAsync(null); await Layout();
            Assert.False(vm.IsEditingTask); Assert.Null(vm.SelectedTask);
            var saved = Assert.Single(await context.Store.TasksAsync());
            Assert.Equal(text,saved.Text); Assert.True(saved.Completed);
            vm.ShowCompleted = true; await Layout(); Assert.Equal(Visibility.Visible,OpenButton().Visibility);
            task.Text = "Buy milk"; await Layout(); Assert.Equal(Visibility.Hidden,OpenButton().Visibility);
            // The threshold follows the available row width, including a narrower display.
            task.Text = new string('W',30); await Layout(); Assert.Equal(Visibility.Hidden,OpenButton().Visibility);
            await Layout(360); Assert.Equal(Visibility.Visible,OpenButton().Visibility);
            await Layout(); Assert.Equal(Visibility.Hidden,OpenButton().Visibility);
            vm.OpenTaskCommand.Execute(task); await vm.QuickTaskCommand.ExecuteAsync(null);
            Assert.False(vm.IsEditingTask);
        }
        finally { window.Close(); }
    });
    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match) yield return match;
            foreach (var descendant in Descendants<T>(child)) yield return descendant;
        }
    }
    private static MediaItem Track(string id,string source,string title) => new(id,source,title,"Artist",true,null,TimeSpan.FromSeconds(32),TimeSpan.FromMinutes(3),true,true,true,true,null,DateTimeOffset.UtcNow);
    [Fact] public async Task SmallClockFitsInsideTheCurvedPillAtCommonDisplayScales() => await OnUi(async () =>
    {
        await using var context=await Context.Create();
        var vm=context.Vm;var window=new ShellWindow { DataContext=vm };window.ShowState(false,false);
        var root=(NotchBorder)window.Content;var text=(TextBlock)window.FindName("PillText");
        var output=Environment.GetEnvironmentVariable("NOTCH_UI_RENDER_DIR");
        foreach(var clock in new[]{"00:00","11:11","20:58","23:59"})
        {
            vm.Pill=PillPresentation.Create([],null,DateTimeOffset.UtcNow) with {Text=clock};
            var size=new Size(vm.Pill.Width,vm.Pill.Height);root.Measure(size);root.Arrange(new Rect(size));root.UpdateLayout();
            Assert.Equal(11,text.FontSize);Assert.Equal(TextTrimming.None,text.TextTrimming);
            var formatted=new FormattedText(clock,System.Globalization.CultureInfo.InvariantCulture,FlowDirection.LeftToRight,
                new Typeface(text.FontFamily,text.FontStyle,text.FontWeight,text.FontStretch),text.FontSize,Brushes.White,1);
            // Glyph hinting and layout rounding can differ by up to one DIP.
            Assert.True(formatted.WidthIncludingTrailingWhitespace<=text.ActualWidth+1,$"{clock}: font width {formatted.WidthIncludingTrailingWhitespace}, actual {text.ActualWidth}, desired {text.DesiredSize.Width}");
            var bounds=text.TransformToAncestor(root).TransformBounds(new Rect(text.RenderSize));
            foreach(var point in new[]{bounds.TopLeft,bounds.TopRight,bounds.BottomLeft,bounds.BottomRight}) Assert.True(root.Profile.FillContains(point));
            foreach(var scale in new[]{1d,1.25,1.5,1.75,2d,2.5,3d})
            {
                var bitmap=new RenderTargetBitmap((int)(size.Width*scale),(int)(size.Height*scale),96*scale,96*scale,PixelFormats.Pbgra32);bitmap.Render(root);
                if(output is not null && clock=="23:59")
                {
                    Directory.CreateDirectory(output);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
                    using var file=File.Create(Path.Combine(output,$"clock-{scale*100:0}.png"));encoder.Save(file);
                }
            }
        }
        Assert.True(vm.Tabs[3].IsCodex);Assert.Equal("",vm.Tabs[3].Glyph);
        var logo=new BitmapImage(new Uri("pack://application:,,,/Notch;component/Assets/Codex.png"));Assert.True(logo.PixelWidth>=64);
        window.Close();
    });
    [Fact] public async Task PlaybackButtonsFollowPlayingPausedAndMissingSessions() => await OnUi(async () =>
    {
        await using var context = await Context.Create();
        var window = new ShellWindow { DataContext = context.Vm };
        var preview = (Button)window.FindName("PreviewPlaybackButton");
        var music = (MusicBrowserView)window.FindName("MusicBrowser");
        var spotify = (Button)music.FindName("SpotifyPlaybackButton");
        var allPlayers = (Button)music.FindName("MediaPlaybackButton");
        var song = Track("spotify", "Spotify.exe", "Song");
        var video = Track("video", "chrome.exe", "Video") with { Playing = false };
        context.Media.Set([song, video], "video");
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Assert.Equal("\uE769", preview.Content); Assert.Equal("Pause", preview.ToolTip);
        Assert.Equal("Pause", spotify.Content); Assert.Equal("Play", allPlayers.Content);
        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)preview.Command).ExecuteAsync(preview.CommandParameter);
        Assert.Equal(("spotify","toggle"),Assert.Single(context.Media.Calls));Assert.Equal("video",context.Vm.SelectedMedia?.Id);
        context.Media.Select("spotify");
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Assert.Equal("\uE769", preview.Content); Assert.Equal("Pause", preview.ToolTip);
        Assert.Equal("Pause", allPlayers.Content);
        context.Media.Set([song with { Playing = false }]);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Assert.Equal("\uE768", preview.Content); Assert.Equal("Play", spotify.Content); Assert.Equal("Play", allPlayers.Content);
        context.Media.Set([]);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Assert.Equal("\uE768", preview.Content); Assert.False(preview.IsEnabled);
        Assert.False(spotify.IsEnabled); Assert.False(allPlayers.IsEnabled);
        window.Close();
    });
    [Fact] public async Task SpotifyControlsOnlyItsSessionWhenAnotherAppIsTheWindowsSelection() => await OnUi(async () =>
    {
        await using var context = await Context.Create();
        context.Media.Set([Track("spotify","Spotify.exe","Song"),Track("video","chrome.exe","Video")],"video");
        Assert.Equal("spotify",context.Vm.SpotifyMedia?.Id); Assert.Equal("video",context.Vm.SelectedMedia?.Id);
        await context.Vm.SpotifyControlCommand.ExecuteAsync("next");
        await context.Vm.MediaControlCommand.ExecuteAsync("toggle");
        Assert.Equal(["spotify","video"],context.Media.Calls.Select(x=>x.Id).ToArray());
        context.Media.Set([Track("video","chrome.exe","Video")]);
        Assert.Null(context.Vm.SpotifyMedia); Assert.False(context.Vm.HasSpotifyMedia);
        await context.Vm.SpotifyControlCommand.ExecuteAsync("next"); Assert.Equal(2,context.Media.Calls.Count);
    });
    [Fact] public async Task HoverRemovesInactiveMusicAndKeepsTheWeatherCardAndQuotasWithinEverySize() => await OnUi(async () =>
    {
        await using var context=await Context.Create();var vm=context.Vm;
        var now=DateTimeOffset.UtcNow;
        var city=new Place("Saint-Josse-ten-Noode · Brussels","Brussels","Belgium",50.85,4.37,"Europe/Brussels");
        vm.PreviewWeather=WeatherPreview.Create(new(city,now,[new(now.AddMinutes(-10),8,6,70,15,61,1),new(now.AddHours(1),11,10,20,10,2,0)]),now);
        var window=new ShellWindow {DataContext=vm};window.ShowState(false,true);
        var root=(NotchBorder)window.Content;
        var music=(Grid)window.FindName("PreviewMusicRow");
        var weather=(Button)window.FindName("PreviewWeatherButton");
        var codex=(Button)window.FindName("PreviewCodexButton");
        var output=Environment.GetEnvironmentVariable("NOTCH_UI_RENDER_DIR");
        foreach(var count in new[]{0,1,2})
        {
            vm.PreviewQuotas=Enumerable.Range(0,count).Select(i=>new QuotaRow(i==0?"5-hour":"7-day",70,"70%","2h 18m","",Brushes.LightSteelBlue)).ToArray();
            foreach(var state in new[]{"absent","paused","playing"})
            {
                context.Media.Set(state=="absent"?[]:[Track("spotify","Spotify.exe","Your current song") with {Playing=state=="playing"}]);
                var size=new Size(320,vm.PreviewHeight);root.Measure(size);root.Arrange(new Rect(size));root.UpdateLayout();
                Assert.Equal(state=="playing"?Visibility.Visible:Visibility.Collapsed,music.Visibility);
                Assert.Equal(state=="playing",vm.HasPreviewMedia);
                if(state!="playing") { Assert.Equal(0,music.DesiredSize.Height);Assert.True(vm.PreviewHeight<240); }
                var weatherBounds=weather.TransformToAncestor(root).TransformBounds(new Rect(weather.RenderSize));
                foreach(var text in Descendants<TextBlock>(codex).Where(t=>t.ActualHeight>0 && t.Visibility==Visibility.Visible))
                {
                    var bounds=text.TransformToAncestor(root).TransformBounds(new Rect(text.RenderSize));
                    Assert.True(bounds.Bottom<=weatherBounds.Top,$"Codex content overlaps weather at {count} quotas / {state}: {bounds.Bottom} > {weatherBounds.Top}");
                }
                Assert.Null(window.FindName("PreviewWeatherDetail"));
                foreach(var name in new[]{"PreviewWeatherLocation","PreviewWeatherTemperature"})
                {
                    var text=(TextBlock)window.FindName(name);var bounds=text.TransformToAncestor(root).TransformBounds(new Rect(text.RenderSize));
                    Assert.True(weatherBounds.Contains(bounds),$"{name} does not fit inside weather card: {bounds} vs {weatherBounds}");
                }
                if(output is not null && count==2 && state!="paused")
                {
                    Directory.CreateDirectory(output);
                    foreach(var scale in new[]{1d,1.5,2d})
                    {
                        var bitmap=new RenderTargetBitmap((int)(size.Width*scale),(int)(size.Height*scale),96*scale,96*scale,PixelFormats.Pbgra32);bitmap.Render(root);
                        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
                        using var file=File.Create(Path.Combine(output,$"hover-weather-{state}-{scale*100:0}.png"));encoder.Save(file);
                    }
                }
            }
        }
        var opened=new List<int>();vm.OpenTabRequested+=opened.Add;weather.Command.Execute(weather.CommandParameter);
        Assert.Equal([4],opened);Assert.False(vm.RequestingLocation);
        window.Close();
    });
    [Fact] public async Task SpotifySeekDoesNotJumpToAReplacementSessionAndBrowserChoiceIsExplicit() => await OnUi(async () =>
    {
        await using var context = await Context.Create(); var vm = context.Vm;
        context.Media.Set([Track("spotify","Spotify.exe","Song"),Track("browser","chrome.exe","Web song")]);
        vm.BeginSeek(true); vm.SpotifySeekSeconds=90;
        context.Media.Set([Track("browser","chrome.exe","Web song")]);
        await vm.EndSeekAsync(true); Assert.Empty(context.Media.Calls); Assert.Null(vm.SpotifyMedia);
        vm.SpotifyMedia = vm.MediaSessions[0];
        await vm.SpotifyControlCommand.ExecuteAsync("toggle"); Assert.Equal("browser",Assert.Single(context.Media.Calls).Id);
        context.Media.Set([Track("browser","chrome.exe","Next web song")]); Assert.Equal("browser",vm.SpotifyMedia?.Id);
        vm.MusicSection=1; vm.ToggleMusicSizeCommand.Execute(null); Assert.True(vm.MusicExpanded);
        vm.MusicSection=0; Assert.False(vm.MusicExpanded);
        vm.ToggleMusicSizeCommand.Execute(null); Assert.False(vm.MusicExpanded);
    });
    [Fact] public async Task SearchEmptyStatesAndCopyFeedbackDescribeTheActualAction() => await OnUi(async () =>
    {
        await using var context = await Context.Create(); var vm = context.Vm;
        Assert.Equal("No notes yet",vm.NotesEmptyTitle);
        vm.NoteSearch="missing"; Assert.Equal("No matching notes",vm.NotesEmptyTitle);
        vm.ClearNoteSearchCommand.Execute(null); Assert.False(vm.HasNoteSearch);
        context.Interaction.Clipboard=" 00012\r\nExact text "; await vm.SaveClipboardCommand.ExecuteAsync(null);
        var item=Assert.Single(vm.VisibleSnippets); vm.CopySavedSnippetCommand.Execute(item);
        Assert.Equal("Copied!",item.CopyLabel); Assert.Equal(context.Interaction.Clipboard,context.Interaction.Copied);
        vm.TagFilter="missing"; Assert.Equal("No matching saved text",vm.SnippetsEmptyTitle);
        vm.ClearSnippetSearchCommand.Execute(null); Assert.Single(vm.VisibleSnippets); Assert.False(vm.HasSnippetSearch);
    });
    [Fact] public async Task PillUpdatesKeepTheEditorAndRenderTheProfileAtEveryScale() => await OnUi(async () =>
    {
        await using var context=await Context.Create();var vm=context.Vm;
        var window=new ShellWindow { DataContext=vm }; var root=(NotchBorder)window.Content;
        await vm.NewNoteCommand.ExecuteAsync(null);vm.SelectedNote!.Text="Keep this exact draft.\n ";
        var editor=vm.SelectedNote; var input=window.FindName("NoteBody");
        var now=DateTimeOffset.UtcNow;
        context.Tracker.Apply(new(1,"start","codex-hook","s","t",now.AddSeconds(-83),ActivityKind.PromptSubmitted),now);
        vm.Tick(); Assert.True(vm.Pill.IsWorking);Assert.Contains("Thinking",vm.Pill.Text);
        window.ShowState(false,false);
        var output=Environment.GetEnvironmentVariable("NOTCH_UI_RENDER_DIR");
        foreach(var state in new[]{TurnState.Running,TurnState.NeedsAttention,TurnState.Ready})
        {
            var kind=state==TurnState.Ready?ActivityKind.ConfirmedCompletion:state==TurnState.NeedsAttention?ActivityKind.PermissionRequest:ActivityKind.Activity;
            var source=state==TurnState.Ready?"codex-notify":"codex-hook";
            context.Tracker.Apply(new(1,Guid.NewGuid().ToString(),source,"s","t",DateTimeOffset.UtcNow,kind,ActivityPhase.Editing),DateTimeOffset.UtcNow,true);vm.Tick();
            foreach(var scale in new[]{1d,1.5,2d})
            {
                var size=new Size(vm.Pill.Width,vm.Pill.Height);root.Measure(size);root.Arrange(new Rect(size));root.UpdateLayout();
                Assert.Null(root.Clip);Assert.Null(root.OpacityMask);Assert.NotNull(root.Child.Clip);
                Assert.False(root.Profile.FillContains(new Point(1,12)));Assert.True(root.Profile.FillContains(new Point(size.Width/2,12)));
                var bitmap=new RenderTargetBitmap((int)(size.Width*scale),(int)(size.Height*scale),96*scale,96*scale,PixelFormats.Pbgra32);bitmap.Render(root);
                var pixels = new byte[bitmap.PixelWidth * bitmap.PixelHeight * 4]; bitmap.CopyPixels(pixels, bitmap.PixelWidth * 4, 0);
                Assert.Equal(0, pixels[((int)(12*scale)*bitmap.PixelWidth+(int)scale)*4+3]);
                Assert.InRange(pixels[((int)(12*scale)*bitmap.PixelWidth+(int)(size.Width/2*scale))*4+3], 254, 255);
                Assert.True(Enumerable.Range(0, pixels.Length/4).Count(i => pixels[i*4+3] is > 0 and < 254) > 10, "Curves should have partially covered edge pixels at every DPI.");
                if(output is not null)
                {
                    Directory.CreateDirectory(output);
                    var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
                    using var file=File.Create(Path.Combine(output,$"pill-{state}-{scale*100:0}.png"));encoder.Save(file);
                }
            }
        }
        vm.Expanded=true;window.ShowState(true,false);vm.SelectedTab=1;vm.SelectedTab=0;
        Assert.Same(editor,vm.SelectedNote);Assert.Same(input,window.FindName("NoteBody"));
        Assert.Equal("Keep this exact draft.\n ",vm.SelectedNote!.Text);window.Close();
    });
    [Fact] public async Task OnlyVerifiedCompletionRequestsOneReadyNotification() => await OnUi(async () =>
    {
        await using var context=await Context.Create();context.Settings.Value.CompletionVerified=true;context.Inbox.Start();
        var animations=0;var popups=new List<IslandNotification>();context.Vm.CompletionAnimationRequested+=()=>animations++;context.Vm.PopupRequested+=popups.Add;
        async Task Send(ActivityKind kind,string id,string turn="t",DateTimeOffset? at=null)
        {
            var e=new CodexEvent(1,id,kind==ActivityKind.ConfirmedCompletion?"codex-notify":"codex-hook","s",turn,at??DateTimeOffset.UtcNow,kind);
            await File.WriteAllTextAsync(Path.Combine(context.Store.EventRoot,id+".json"),System.Text.Json.JsonSerializer.Serialize(e));
            for(var i=0;i<50 && File.Exists(Path.Combine(context.Store.EventRoot,id+".json"));i++) await Task.Delay(20);
            await Task.Delay(30);
        }
        await Send(ActivityKind.PromptSubmitted,"start");Assert.True(context.Vm.Pill.IsWorking);
        await Send(ActivityKind.Stop,"stop");Assert.False(context.Vm.Pill.IsCompleted);Assert.Equal(0,animations);
        await Send(ActivityKind.ConfirmedCompletion,"done");Assert.True(context.Vm.Pill.IsCompleted);Assert.Equal(1,animations);Assert.Equal(NotificationKind.Ready,Assert.Single(popups).Kind);
        await Send(ActivityKind.ConfirmedCompletion,"duplicate");Assert.Equal(1,animations);Assert.Single(popups);
        await Send(ActivityKind.ConfirmedCompletion,"old","old-turn",DateTimeOffset.UtcNow.AddMinutes(-1));Assert.Equal(1,animations);Assert.Single(popups);
        context.Vm.Suppressed=true;
        await Send(ActivityKind.PermissionRequest,"suppressed-input","suppressed-turn");
        await Send(ActivityKind.ConfirmedCompletion,"suppressed-ready","suppressed-turn");Assert.Single(popups);
        context.Vm.Suppressed=false;context.Vm.Tick();Assert.Single(popups);
    });
    [Fact] public async Task MotionPreferenceCanEnableNotchWithoutChangingWindows() => await OnUi(async () =>
    {
        var windowsPreference=SystemParameters.ClientAreaAnimation;var prior=Motion.Mode;
        try
        {
            Motion.Mode=MotionMode.Reduced;Assert.False(Motion.Allowed);
            Motion.Mode=MotionMode.On;Assert.Equal(!SystemParameters.HighContrast,Motion.Allowed);
            Motion.Mode=MotionMode.FollowWindows;Assert.Equal(windowsPreference && !SystemParameters.HighContrast,Motion.Allowed);
            Assert.Equal(windowsPreference,SystemParameters.ClientAreaAnimation);
            await using var context=await Context.Create();var settings=new SettingsWindow(context.Vm);
            Assert.Equal(3,((ComboBox)settings.FindName("MotionPicker")).Items.Count);settings.Close();
        }
        finally {Motion.Mode=prior;}
    });
    [Fact] public async Task ShellMorphKeepsNativeWindowStableAndCanReverseMidFlight() => await OnUi(async () =>
    {
        await using var context=await Context.Create(); context.Settings.Value.MotionMode=MotionMode.On;
        var window=new ShellWindow { DataContext=context.Vm }; window.Show();
        using var controller=new ShellController(window,context.Vm,diagnosticMode:true);
        try
        {
            await Task.Delay(240); controller.Expand(); await Task.Delay(320);
            Assert.Equal(520,window.Width); Assert.Equal(390,window.Height);
            await controller.Collapse();
            var handle=new System.Windows.Interop.WindowInteropHelper(window).Handle;
            var shell=(NotchBorder)window.Content;
            Assert.True(window.AllowsTransparency);
            {
                var intermediate=false;
                for(var i=0;i<20;i++)
                {
                    await Task.Delay(8);
                    var width=shell.Profile.Bounds.Width;
                    if(width>80 && width<500)
                    {
                        Assert.Equal(520,window.Width); Assert.Equal(390,window.Height);
                        Assert.Equal(window.Width/2,shell.Profile.Bounds.Left+width/2,3);
                        Assert.Null(shell.OpacityMask);Assert.NotNull(shell.Child.Clip);
                        intermediate=true;break;
                    }
                }
                Assert.True(intermediate,"The painted shape should interpolate while the window layout stays fixed.");
                controller.Expand(); await Task.Delay(320);
                Assert.Equal(520,window.Width); Assert.Equal(390,window.Height);
                await controller.Collapse(); await Task.Delay(280);
                Assert.Equal(context.Vm.Pill.Width,window.Width); Assert.Equal(context.Vm.Pill.Height,window.Height);
                Assert.Equal(window.Width,shell.Profile.Bounds.Width,3);
                Assert.Equal(window.Height,shell.Profile.Bounds.Height,3);
                // Render the attached window after its real resize. Rendering an
                // unattached Border misses opacity-mask stretching from child bounds.
                foreach(var renderScale in new[]{1d,1.5,2d})
                {
                    var bitmap=new RenderTargetBitmap((int)(window.ActualWidth*renderScale),(int)(window.ActualHeight*renderScale),96*renderScale,96*renderScale,PixelFormats.Pbgra32);
                    bitmap.Render(window);
                    var pixels=new byte[bitmap.PixelWidth*bitmap.PixelHeight*4];bitmap.CopyPixels(pixels,bitmap.PixelWidth*4,0);
                    var asymmetric=0;
                    for(var y=0;y<bitmap.PixelHeight;y++)
                        for(var x=0;x<bitmap.PixelWidth/2;x++)
                            if(Math.Abs(pixels[(y*bitmap.PixelWidth+x)*4+3]-pixels[(y*bitmap.PixelWidth+bitmap.PixelWidth-1-x)*4+3])>2) asymmetric++;
                    Assert.InRange(asymmetric,0,bitmap.PixelHeight*2);
                }
                Assert.True(NativeWindow.GetWindowRect(handle,out var bounds));
                var scale=NativeWindow.GetDpiForWindow(handle)/96d;
                Assert.NotEqual(handle,NativeWindow.WindowFromPoint(new(bounds.Left+(int)scale,bounds.Top+(int)(12*scale))));
                Assert.Equal(handle,NativeWindow.WindowFromPoint(new((bounds.Left+bounds.Right)/2,bounds.Top+(int)(12*scale))));
            }
        }
        finally {controller.Dispose();window.Close();}
    });
    [Theory]
    [InlineData(MotionMode.On)]
    [InlineData(MotionMode.Reduced)]
    public async Task ShellCrossfadesLayoutsWithoutAnEmptyFrameAndClearsSnapshots(MotionMode motion) => await OnUi(async () =>
    {
        await using var context=await Context.Create();context.Settings.Value.MotionMode=motion;
        var window=new ShellWindow { DataContext=context.Vm };window.Show();
        using var controller=new ShellController(window,context.Vm,diagnosticMode:true);
        var content=(Grid)window.FindName("ShellContent");
        var compact=(Grid)window.FindName("CompactView");
        var expanded=(Grid)window.FindName("ExpandedView");
        var swaps=new List<double>();
        expanded.IsVisibleChanged+=(_,args)=> { if((bool)args.NewValue) swaps.Add(content.Opacity); };
        compact.IsVisibleChanged+=(_,args)=> { if((bool)args.NewValue) swaps.Add(content.Opacity); };
        try
        {
            controller.Expand();
            if(motion==MotionMode.On && !SystemParameters.HighContrast)
            {
                var outgoing=(Image)window.FindName("OutgoingContent");
                Assert.NotNull(outgoing.Source);Assert.Equal(1,outgoing.Opacity);
                Assert.Equal(504,content.Width);
                await Task.Delay(70);
                Assert.True(content.Opacity>0);Assert.True(outgoing.Opacity>0);
            }
            await Task.Delay(320);
            Assert.Equal(Visibility.Visible,expanded.Visibility);Assert.Equal(504,content.Width);Assert.Equal(1,content.Opacity);
            await controller.Collapse();await Task.Delay(280);
            Assert.Equal(Visibility.Visible,compact.Visibility);Assert.Equal(52,content.Width);Assert.Equal(1,content.Opacity);
            Assert.Equal(2,swaps.Count);Assert.All(swaps,opacity=>Assert.Equal(0,opacity));
            Assert.False(compact.RenderTransform is TranslateTransform);Assert.False(expanded.RenderTransform is TranslateTransform);
            Assert.Null(((Image)window.FindName("OutgoingContent")).Source);
            context.Vm.QuickTaskCommand.Execute(null);await Task.Delay(320);
            Assert.Same(window.FindName("TaskInput"),Keyboard.FocusedElement);
        }
        finally {controller.Dispose();window.Close();}
    });
    [Theory]
    [InlineData(MotionMode.On)]
    [InlineData(MotionMode.Reduced)]
    public async Task ExplicitCollapseStaysClosedUnderAStationaryPointerUntilItLeaves(MotionMode motion) => await OnUi(async () =>
    {
        await using var context=await Context.Create();context.Settings.Value.MotionMode=motion;
        var window=new ShellWindow { DataContext=context.Vm };window.Show();
        Point? pointer=null;
        using var controller=new ShellController(window,context.Vm,diagnosticMode:true,pointerPosition:()=>pointer);
        var handle=new System.Windows.Interop.WindowInteropHelper(window).Handle;
        var preview=(Grid)window.FindName("PreviewView");
        void MoveTo(double x,double y,RoutedEvent routedEvent)
        {
            Assert.True(NativeWindow.GetWindowRect(handle,out var bounds));
            var scale=NativeWindow.GetDpiForWindow(handle)/96d;
            pointer=new((bounds.Left+bounds.Right)/2d+x*scale,bounds.Top+y*scale);
            window.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount) { RoutedEvent=routedEvent });
        }
        try
        {
            controller.Expand();await Task.Delay(320);
            MoveTo(0,8,Mouse.MouseEnterEvent);
            await controller.Collapse();await Task.Delay(650);
            MoveTo(0,8,Mouse.MouseEnterEvent);await Task.Delay(250);
            Assert.Equal(Visibility.Collapsed,preview.Visibility);Assert.Equal(68,window.Width);Assert.Equal(22,window.Height);
            MoveTo(100,80,Mouse.MouseLeaveEvent);await Task.Delay(100);
            MoveTo(0,8,Mouse.MouseEnterEvent);await Task.Delay(550);
            Assert.Equal(Visibility.Visible,preview.Visibility);Assert.Equal(320,window.Width);
        }
        finally {controller.Dispose();window.Close();}
    });
    [Theory]
    [InlineData(MotionMode.On)]
    [InlineData(MotionMode.Reduced)]
    public async Task HoverStaysOpenThroughResizeEventsAndClosesOnlyAfterThePointerLeaves(MotionMode motion) => await OnUi(async () =>
    {
        await using var context=await Context.Create();context.Settings.Value.MotionMode=motion;
        var window=new ShellWindow { DataContext=context.Vm };window.Show();
        Point? pointer=null;
        using var controller=new ShellController(window,context.Vm,diagnosticMode:true,pointerPosition:()=>pointer);
        var preview=(Grid)window.FindName("PreviewView");
        var handle=new System.Windows.Interop.WindowInteropHelper(window).Handle;
        void MouseEvent(RoutedEvent routedEvent)=>window.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount) { RoutedEvent=routedEvent });
        Point At(double x,double y)
        {
            Assert.True(NativeWindow.GetWindowRect(handle,out var bounds));
            var scale=NativeWindow.GetDpiForWindow(handle)/96d;
            return new((bounds.Left+bounds.Right)/2d+x*scale,bounds.Top+y*scale);
        }
        try
        {
            await Task.Delay(220);
            pointer=At(0,12);MouseEvent(Mouse.MouseEnterEvent);
            await Task.Delay(420);
            Assert.Equal(Visibility.Visible,preview.Visibility);Assert.Equal(320,window.Width);Assert.Equal(context.Vm.PreviewHeight,window.Height);
            Assert.False(context.Vm.Expanded);
            // A stationary pointer must survive native resize and child-boundary events,
            // plus the one-second status refresh that used to restart the leave timer.
            for(var i=0;i<5;i++)
            {
                MouseEvent(Mouse.MouseLeaveEvent);MouseEvent(Mouse.MouseEnterEvent);
                await Task.Delay(250);
                Assert.Equal(Visibility.Visible,preview.Visibility);Assert.Equal(320,window.Width);
            }
            var idleHeight=window.Height;
            context.Media.Set([Track("spotify","Spotify.exe","A song starts while hovering")]);await Task.Delay(320);
            Assert.Equal(idleHeight+48,window.Height);Assert.Equal(Visibility.Visible,((Grid)window.FindName("PreviewMusicRow")).Visibility);
            context.Media.Set([Track("spotify","Spotify.exe","Paused") with {Playing=false}]);await Task.Delay(280);
            Assert.Equal(idleHeight,window.Height);Assert.Equal(Visibility.Collapsed,((Grid)window.FindName("PreviewMusicRow")).Visibility);
            pointer=At(0,context.Vm.PreviewHeight-30);MouseEvent(Mouse.MouseLeaveEvent);
            await Task.Delay(250);Assert.Equal(Visibility.Visible,preview.Visibility);
            pointer=At(162,60);MouseEvent(Mouse.MouseLeaveEvent);
            await Task.Delay(250);Assert.Equal(Visibility.Visible,preview.Visibility);
            // Briefly leaving and returning cancels dismissal instead of bouncing closed.
            pointer=At(200,60);MouseEvent(Mouse.MouseLeaveEvent);await Task.Delay(80);
            pointer=At(0,context.Vm.PreviewHeight-30);MouseEvent(Mouse.MouseEnterEvent);await Task.Delay(250);
            Assert.Equal(Visibility.Visible,preview.Visibility);
            pointer=At(200,60);MouseEvent(Mouse.MouseLeaveEvent);await Task.Delay(450);
            Assert.Equal(Visibility.Collapsed,preview.Visibility);
            Assert.Equal(context.Vm.Pill.Width,window.Width);Assert.Equal(context.Vm.Pill.Height,window.Height);
            // Repeated hovering still works, and explicit navigation takes precedence.
            pointer=At(0,12);MouseEvent(Mouse.MouseEnterEvent);await Task.Delay(420);
            Assert.Equal(Visibility.Visible,preview.Visibility);
            context.Vm.QuickTaskCommand.Execute(null);pointer=At(500,200);MouseEvent(Mouse.MouseLeaveEvent);
            await Task.Delay(300);
            Assert.True(context.Vm.Expanded);Assert.Equal(1,context.Vm.SelectedTab);Assert.Equal(520,window.Width);
        }
        finally {controller.Dispose();window.Close();}
    });
    [Fact] public async Task ActivityAlertsMorphWithinTheShellAndNeverCreateAnotherWindow() => await OnUi(async () =>
    {
        await using var context=await Context.Create(); context.Settings.Value.CompletionVerified=true;context.Inbox.Start();
        var window=new ShellWindow { DataContext=context.Vm }; window.Show();
        using var controller=new ShellController(window,context.Vm,diagnosticMode:true);
        var card=(Border)window.FindName("NotificationView");
        var title=(TextBlock)window.FindName("NotificationTitle");
        void NoPopup()=>Assert.Single(Application.Current.Windows.OfType<ShellWindow>());
        async Task Send(ActivityKind kind,ActivityPhase phase=ActivityPhase.Working)
        {
            var id=Guid.NewGuid().ToString("N");var path=Path.Combine(context.Store.EventRoot,id);
            var e=new CodexEvent(1,id,kind==ActivityKind.ConfirmedCompletion?"codex-notify":"codex-hook","popup-session","popup-turn",DateTimeOffset.UtcNow,kind,phase);
            await File.WriteAllTextAsync(path+".tmp",System.Text.Json.JsonSerializer.Serialize(e));File.Move(path+".tmp",path+".json");
            for(var i=0;i<150 && File.Exists(path+".json");i++) await Task.Delay(20);
            Assert.False(File.Exists(path+".json"),"The lifecycle inbox must consume the event before checking its UI state. " + context.Inbox.Status);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        }
        try
        {
            context.Media.Set([Track("spotify","Spotify.exe","Keep playing")]);
            Assert.Equal(PillKind.Media,context.Vm.Pill.Kind);
            await Send(ActivityKind.PromptSubmitted);NoPopup();Assert.True(context.Vm.Pill.IsWorking);Assert.True(context.Vm.MediaDot);
            await Send(ActivityKind.Activity,ActivityPhase.Editing);NoPopup();Assert.Contains("Editing",context.Vm.Pill.Text);
            await Send(ActivityKind.PermissionRequest);NoPopup();Assert.True(context.Vm.Pill.IsAttention);Assert.True(context.Vm.MediaDot);
            await Task.Delay(320);Assert.Equal(Visibility.Visible,card.Visibility);Assert.Equal("Codex needs your input",title.Text);Assert.Equal(360,window.Width);Assert.False(context.Vm.Expanded);
            RenderWindow(window,"island-input");
            // Repeated attention events do not show the same request again.
            controller.DismissNotification();await Send(ActivityKind.PermissionRequest);await Task.Delay(280);Assert.Equal(Visibility.Collapsed,card.Visibility);
            controller.Expand();NoPopup();
            await controller.Collapse();NoPopup();
            controller.ToggleHidden();NoPopup();controller.ToggleHidden();NoPopup();
            await Send(ActivityKind.ConfirmedCompletion);NoPopup();Assert.True(context.Vm.Pill.IsCompleted);
            await Task.Delay(320);Assert.Equal(Visibility.Visible,card.Visibility);Assert.Equal("Codex is ready",title.Text);
            RenderWindow(window,"island-ready");
            ((Button)window.FindName("NotificationOpenButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(320);
            Assert.True(context.Vm.Expanded);Assert.Equal(3,context.Vm.SelectedTab);Assert.Equal(Visibility.Collapsed,card.Visibility);
        }
        finally {controller.Dispose();window.Close();}
    });
    [Theory]
    [InlineData(MotionMode.On)]
    [InlineData(MotionMode.Reduced)]
    public async Task HoverRecoversWithoutMouseEnterAfterAResize(MotionMode motion) => await OnUi(async () =>
    {
        await using var context=await Context.Create();context.Settings.Value.MotionMode=motion;
        var window=new ShellWindow {DataContext=context.Vm};window.Show();Point? pointer=null;
        using var controller=new ShellController(window,context.Vm,diagnosticMode:true,pointerPosition:()=>pointer);
        var handle=new System.Windows.Interop.WindowInteropHelper(window).Handle;
        var preview=(Grid)window.FindName("PreviewView");
        Point At(double x,double y)
        {
            Assert.True(NativeWindow.GetWindowRect(handle,out var bounds));var scale=NativeWindow.GetDpiForWindow(handle)/96d;
            return new((bounds.Left+bounds.Right)/2d+x*scale,bounds.Top+y*scale);
        }
        try
        {
            await Task.Delay(300);pointer=At(0,10);
            // Deliberately omit the routed event that WPF can lose on HWND changes.
            await Task.Delay(1550);Assert.Equal(Visibility.Visible,preview.Visibility);
            pointer=At(500,200);await Task.Delay(500);Assert.Equal(Visibility.Collapsed,preview.Visibility);
            pointer=At(0,10);await Task.Delay(1550);Assert.Equal(Visibility.Visible,preview.Visibility);
        }
        finally {controller.Dispose();window.Close();}
    });
    [Fact] public async Task AllowanceWarningsClearlyShowRemainingUsageAndMorphBackOnDismiss() => await OnUi(async () =>
    {
        await using var context=await Context.Create();context.Settings.Value.MotionMode=MotionMode.On;
        var window=new ShellWindow {DataContext=context.Vm};window.Show();
        using var controller=new ShellController(window,context.Vm,diagnosticMode:true);
        var messages=new List<IslandNotification>();context.Vm.PopupRequested+=messages.Add;
        var now=DateTimeOffset.UtcNow;
        var quota=new QuotaWindow("short","Codex","5-hour",92,300,now.AddHours(2));
        try
        {
            context.Usage.Set(new("warning-test","Account usage",[quota],new(null,null,null),now,"Connected",true));
            for(var i=0;i<100 && messages.Count==0;i++) await Task.Delay(20);
            await Task.Delay(320);
            Assert.Equal("Codex limit almost reached",Assert.Single(messages).Title);
            Assert.Equal(8,messages[0].RemainingPercent);Assert.Contains("8% remaining",messages[0].Detail);Assert.Contains("Resets in",messages[0].Detail);
            var card=(Border)window.FindName("NotificationView");Assert.Equal(Visibility.Visible,card.Visibility);
            Assert.Equal(360,window.Width);Assert.Equal(112,window.Height);Assert.False(context.Vm.Expanded);
            var progress=(ProgressBar)window.FindName("NotificationProgress");Assert.Equal(8,progress.Value);
            RenderWindow(window,"island-allowance");
            ((Button)window.FindName("NotificationDismissButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(280);
            Assert.Equal(Visibility.Collapsed,card.Visibility);Assert.Equal(context.Vm.Pill.Width,window.Width);Assert.Equal(1,((Grid)window.FindName("ShellContent")).Opacity);
            // One fresh provider sample above the same threshold must not repeat the warning.
            context.Usage.Set(context.Usage.Snapshot with {FetchedUtc=DateTimeOffset.UtcNow});await Task.Delay(100);Assert.Single(messages);
            controller.Expand();await Task.Delay(320);
            quota=quota with {Key="week",Label="7-day",DurationMinutes=10080,UsedPercent=100};
            context.Usage.Set(context.Usage.Snapshot with {Windows=[quota],FetchedUtc=DateTimeOffset.UtcNow});
            for(var i=0;i<100 && messages.Count<2;i++) await Task.Delay(20);
            await Task.Delay(320);Assert.Equal("Codex limit reached",messages[1].Title);Assert.Equal(520,window.Width);Assert.True(context.Vm.Expanded);Assert.Equal(Visibility.Visible,card.Visibility);
        }
        finally {controller.Dispose();window.Close();}
    });
    [Fact] public async Task AllowanceAlertYieldsToInputAndReturnsWhenThatRequestIsResolved() => await OnUi(async () =>
    {
        await using var context=await Context.Create();context.Settings.Value.CompletionVerified=true;context.Settings.Value.MotionMode=MotionMode.On;context.Inbox.Start();
        var window=new ShellWindow {DataContext=context.Vm};window.Show();
        using var controller=new ShellController(window,context.Vm,diagnosticMode:true);
        var title=(TextBlock)window.FindName("NotificationTitle");var card=(Border)window.FindName("NotificationView");
        async Task Send(ActivityKind kind)
        {
            var id=Guid.NewGuid().ToString("N");var path=Path.Combine(context.Store.EventRoot,id+".json");
            var e=new CodexEvent(1,id,"codex-hook","priority","turn",DateTimeOffset.UtcNow,kind);
            await File.WriteAllTextAsync(path,System.Text.Json.JsonSerializer.Serialize(e));
            for(var i=0;i<150 && File.Exists(path);i++) await Task.Delay(20);
            Assert.False(File.Exists(path));await Task.Delay(350);
        }
        try
        {
            var now=DateTimeOffset.UtcNow;
            context.Usage.Set(new("priority-test","Account usage",[new("short","Codex","5-hour",92,300,now.AddHours(2))],new(null,null,null),now,"Connected",true));
            for(var i=0;i<100 && title.Text!="Codex limit almost reached";i++) await Task.Delay(20);
            await Send(ActivityKind.PermissionRequest);Assert.Equal("Codex needs your input",title.Text);
            // Resolving this specific request restores the interrupted warning.
            await Send(ActivityKind.Activity);Assert.Equal("Codex limit almost reached",title.Text);
            // Replacing a notice of the same size still blends its contents.
            controller.DismissNotification();await Task.Delay(280);Assert.Equal(Visibility.Collapsed,card.Visibility);
            Assert.Equal(168,window.Width);Assert.True(context.Vm.Pill.IsWorking);
        }
        finally {controller.Dispose();window.Close();}
    });
    [Fact] public async Task HoverOverviewShowsIdleUsageLiveCountdownsAndExplicitNavigation() => await OnUi(async () =>
    {
        await using var context = await Context.Create(); var vm = context.Vm;
        var now = DateTimeOffset.UtcNow;
        var snapshot = new UsageSnapshot("test","Account usage",
            [new("week","Codex","Weekly",20,10080,now.AddDays(3)),new("short","Codex","5-hour",65,300,now.AddHours(2))],
            new(null,null,null),now,"Connected",true);
        context.Usage.Set(snapshot);
        vm.PreviewOpened();
        Assert.Equal(0,context.Usage.Refreshes);
        Assert.Equal("Activity setup required",vm.PreviewCodex);
        Assert.Empty(vm.PreviewUsageStatus);
        Assert.Equal(new[] {35d,80d},vm.PreviewQuotas.Select(x=>x.Percent));
        Assert.Equal(new[]{"5-hour","7-day"},vm.PreviewQuotas.Select(x=>x.Title));
        Assert.Equal(new[]{"35%","80%"},vm.PreviewQuotas.Select(x=>x.Amount));
        Assert.All(vm.PreviewQuotas,quota=>Assert.Matches(@"^\d+[dhm]( \d+[hm])?$",quota.Reset));
        var window = new ShellWindow { DataContext=vm }; window.ShowState(false,true);
        var root = (FrameworkElement)window.Content;
        var overview = (Button)window.FindName("PreviewCodexButton");
        var rows = (ItemsControl)window.FindName("PreviewAllowanceRows");
        var output = Environment.GetEnvironmentVariable("NOTCH_UI_RENDER_DIR");
        void Render(string state)
        {
            var size=new Size(320,vm.PreviewHeight);root.Measure(size);root.Arrange(new Rect(size));root.UpdateLayout();
            Assert.Equal(Visibility.Visible,overview.Visibility);Assert.False(overview.Focusable);
            foreach(var text in Descendants<TextBlock>(overview).Where(t=>t.IsVisible || t.ActualHeight>0))
            {
                var bounds=text.TransformToAncestor(root).TransformBounds(new Rect(text.RenderSize));
                Assert.InRange(bounds.Bottom,0,vm.PreviewHeight);Assert.InRange(bounds.Right,0,320);
            }
            if(output is null) return;
            Directory.CreateDirectory(output);
            foreach(var scale in new[]{1d,1.5,2d})
            {
                var bitmap=new RenderTargetBitmap((int)(320*scale),(int)(vm.PreviewHeight*scale),96*scale,96*scale,PixelFormats.Pbgra32);bitmap.Render(root);
                var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using var file=File.Create(Path.Combine(output,$"hover-{state}-{scale*100:0}.png"));encoder.Save(file);
            }
        }
        vm.PreviewCodex="";Render("idle");Assert.Equal(2,rows.Items.Count);
        Assert.Null(window.FindName("PreviewActivityText"));
        Assert.DoesNotContain(Descendants<TextBlock>(overview),text=>text.Visibility==Visibility.Visible && (text.Text.Contains("Codex") || text.Text.Contains("Resets in") || text.Text.Contains("remaining")));
        var opened = new List<int>(); vm.OpenTabRequested+=opened.Add;
        overview.Command.Execute(overview.CommandParameter);
        Assert.Equal(new[]{3},opened);Assert.False(vm.Expanded);
        vm.OpenToolCommand.Execute("7");Assert.Single(opened);
        Assert.Equal(7,vm.Tabs.Count);Assert.DoesNotContain(vm.Tabs,t=>t.Name=="Files");
        context.Media.Set([Track("spotify","Spotify.exe","A song playing alongside Codex")]);
        context.Tracker.Apply(new(1,"start","codex-hook","s","t",now.AddSeconds(-83),ActivityKind.PromptSubmitted),now);
        vm.Tick();Assert.Contains("Thinking",vm.PreviewCodex);Assert.Contains("1m",vm.PreviewCodex);Assert.True(vm.MediaDot);
        Render("working");
        context.Tracker.Apply(new(1,"permission","codex-hook","s","t",DateTimeOffset.UtcNow,ActivityKind.PermissionRequest),DateTimeOffset.UtcNow);
        vm.Tick();Assert.Contains("Needs you",vm.PreviewCodex);Render("attention");
        context.Usage.Set(snapshot with {FetchedUtc=now.AddMinutes(-6),Windows=[snapshot.Windows[1] with {ResetsUtc=now.AddMinutes(-1)}]},notify:false);
        vm.Tick();Assert.Equal("Stale",vm.PreviewUsageStatus);Assert.Equal(35,Assert.Single(vm.PreviewQuotas).Percent);
        Assert.Equal("0m",vm.PreviewQuotas[0].Reset);Assert.Contains("awaiting provider refresh",vm.PreviewQuotas[0].Absolute);Assert.Equal(1,context.Usage.Refreshes);Render("stale");
        context.Usage.Set(UsageSnapshot.Empty("Not connected"));
        Assert.Empty(vm.PreviewQuotas);Assert.Equal("Not connected",vm.PreviewUsageStatus);Render("offline");
        context.Usage.Set(snapshot with {Windows=[]});Assert.Equal("Unavailable",vm.PreviewUsageStatus);Render("unavailable");
        vm.PreviewClosed();window.Close();
    });
    [Fact] public async Task MissingStopFromAnOlderTurnCannotKeepThePillActiveAfterTheCurrentTurnStops() => await OnUi(async () =>
    {
        await using var context=await Context.Create();context.Settings.Value.MotionMode=MotionMode.On;context.Inbox.Start();
        var window=new ShellWindow {DataContext=context.Vm};window.Show();
        using var controller=new ShellController(window,context.Vm,diagnosticMode:true);
        var notifications=new List<IslandNotification>();context.Vm.PopupRequested+=notifications.Add;
        async Task Send(ActivityKind kind,string turn,DateTimeOffset? at=null)
        {
            var id=Guid.NewGuid().ToString("N");var path=Path.Combine(context.Store.EventRoot,id);
            var e=new CodexEvent(1,id,"codex-hook","one-chat",turn,at??DateTimeOffset.UtcNow,kind);
            await File.WriteAllTextAsync(path+".tmp",System.Text.Json.JsonSerializer.Serialize(e));File.Move(path+".tmp",path+".json");
            for(var i=0;i<150 && File.Exists(path+".json");i++) await Task.Delay(20);
            Assert.False(File.Exists(path+".json"));await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        }
        try
        {
            await Send(ActivityKind.PromptSubmitted,"historical",DateTimeOffset.UtcNow.AddHours(-2).AddMinutes(-41));
            Assert.True(context.Vm.Pill.IsIdle);Assert.Equal("No recent Codex activity",context.Vm.ActivityOverview);
            await Send(ActivityKind.PromptSubmitted,"previous");
            await Send(ActivityKind.PromptSubmitted,"current");
            Assert.True(context.Vm.Pill.IsWorking);Assert.DoesNotContain("2 active",context.Vm.Pill.Text);Assert.Equal("1 active chat",context.Vm.ActivityOverview);
            await Send(ActivityKind.Stop,"current");
            for(var i=0;i<110 && context.Vm.Pill.IsWorking;i++) await Task.Delay(50);
            Assert.False(context.Vm.Pill.IsWorking);Assert.False(context.Vm.HasCodexActivity);Assert.Equal("No active chats",context.Vm.ActivityOverview);
            // A delayed tool hook from the previous turn must not reopen it.
            await Send(ActivityKind.Activity,"previous");
            Assert.False(context.Vm.Pill.IsWorking);Assert.DoesNotContain(notifications,x=>x.Kind==NotificationKind.Ready);
            await Task.Delay(4500);Assert.True(context.Vm.Pill.IsIdle);await Task.Delay(300);Assert.Equal(68,window.Width);
        }
        finally {controller.Dispose();window.Close();}
    });
    [Fact] public async Task KeyboardNavigationIgnoresRemovedFilesTab() => await OnUi(async () =>
    {
        await using var context=await Context.Create();context.Settings.Value.MotionMode=MotionMode.Reduced;
        var window=new ShellWindow {DataContext=context.Vm};window.Show();
        using var controller=new ShellController(window,context.Vm,diagnosticMode:true);
        try
        {
            controller.BrowserShortcut(Key.D7,ModifierKeys.Control);Assert.Equal(6,context.Vm.SelectedTab);
            controller.BrowserShortcut(Key.D8,ModifierKeys.Control);Assert.Equal(6,context.Vm.SelectedTab);
        }
        finally {controller.Dispose();window.Close();}
    });
    private sealed class Context : IAsyncDisposable
    {
        private readonly string root = Path.Combine(Path.GetTempPath(), "Notch-ui-tests-"+Guid.NewGuid().ToString("N"));
        public LocalStore Store { get; private set; } = null!;
        public MainViewModel Vm { get; private set; } = null!;
        public FakeInteraction Interaction { get; } = new();
        public FakeMedia Media { get; } = new();
        public FakeUsage Usage { get; } = new();
        public ActivityTracker Tracker { get; } = new();
        public SettingsStore Settings { get; private set; } = null!;
        public CodexActivityInbox Inbox { get; private set; } = null!;
        public static async Task<Context> Create()
        {
            var context = new Context(); context.Store = new(context.root); await context.Store.InitializeAsync();
            var settings = context.Settings = new SettingsStore(context.Store); settings.Value.UsageEnabled = false;
            var tracker = context.Tracker;
            context.Inbox = new CodexActivityInbox(context.Store,settings,tracker);
            context.Vm = new(context.Store, settings, context.Media, context.Usage,
                context.Inbox, tracker, new WeatherProvider(new HttpClient(),context.Store), context.Interaction, new NoLocation());
            return context;
        }
        public async ValueTask DisposeAsync() { await Vm.DisposeAsync(); Store.Dispose(); Directory.Delete(root,true); }
    }
    private sealed class NoLocation : ILocationProvider
    { public Task<LocationResult> LocateAsync(bool requestPermission, CancellationToken ct = default) => Task.FromResult(new LocationResult(LocationState.Unavailable,null,"Unavailable")); }
    private sealed class FakeUsage : ICodexUsageClient
    {
        public UsageSnapshot Snapshot { get; private set; } = UsageSnapshot.Empty("Not connected");
        public event Action<UsageSnapshot>? Changed;
        public int Refreshes { get; private set; }
        public void Set(UsageSnapshot snapshot,bool notify=true) { Snapshot = snapshot; if(notify) Changed?.Invoke(snapshot); }
        public Task RefreshAsync(bool includeTokens = false, CancellationToken ct = default) { Refreshes++; return Task.CompletedTask; }
        public Task<string?> ConnectAsync(CancellationToken ct = default) => Task.FromResult<string?>(null);
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
    private sealed class FakeInteraction : IUserInteraction
    {
        public string Clipboard = "", Copied = "";
        public bool Confirm(string message) => true;
        public void CopyText(string text) => Copied = text;
        public string PasteText() => Clipboard;
        public string? SaveBackup() => null;
        public string? OpenBackup() => null;
        public void Open(string path) { }
        public bool StickyNotes() => false;
    }
    private sealed class FakeMedia : IMediaProvider
    {
        public event Action? Changed;
        public IReadOnlyList<MediaItem> Sessions { get; private set; } = [];
        public MediaItem? Selected { get; private set; }
        public string Status => "Ready";
        public List<(string Id,string Action)> Calls { get; } = [];
        public void Set(MediaItem[] items,string? selected=null) { Sessions=items; Selected=items.FirstOrDefault(x=>x.Id==selected)??items.FirstOrDefault(); Changed?.Invoke(); }
        public void Select(string id) { Selected=Sessions.FirstOrDefault(x=>x.Id==id); Changed?.Invoke(); }
        public Task InitializeAsync()=>Task.CompletedTask;
        public Task ControlAsync(string action,TimeSpan? position=null,string? sessionId=null)
        { var target=sessionId??Selected?.Id; if (Sessions.Any(x=>x.Id==target)) Calls.Add((target!,action)); return Task.CompletedTask; }
        public ValueTask DisposeAsync()=>ValueTask.CompletedTask;
    }
}
