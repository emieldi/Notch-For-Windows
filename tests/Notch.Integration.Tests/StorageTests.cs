using Notch.Core;
using Notch.Infrastructure.Windows;
using Xunit;
namespace Notch.Integration.Tests;
public sealed class StorageTests : IDisposable
{
    [Fact] public void AutomaticWeatherUsesReturnedTimezoneRatherThanSystemTimezone()
    {
        using var json = System.Text.Json.JsonDocument.Parse("""{"timezone":"America/New_York","hourly":{"time":[1794011400],"temperature_2m":[12]}}""");
        var forecast = WeatherProvider.Parse(new("Current location", "", "", 40, -74, "auto"), json.RootElement, DateTimeOffset.UtcNow);
        Assert.Equal("America/New_York", forecast.Place.TimeZone);
        Assert.Single(forecast.Hours); Assert.Equal(12, forecast.Hours[0].Temperature);
    }
    [Fact] public async Task CapturedSnippetAndSettingsSurviveRestartWithoutExportingBrowserSessions()
    {
        using var store = new LocalStore(root); await store.InitializeAsync();
        var snippet = SnippetCapture.FromClipboard(" 0012\r\n雪\n ", DateTimeOffset.UtcNow);
        await store.SaveAsync(snippet);
        var settings = new SettingsStore(store); settings.Value.MusicSection = 1;
        settings.Value.WeatherPlace = new("Saved city", "", "", 50, 4, "Europe/Brussels");
        await settings.SaveAsync();
        Directory.CreateDirectory(Path.Combine(root, "Browser", "Spotify"));
        await File.WriteAllTextAsync(Path.Combine(root, "Browser", "Spotify", "test-session"), "fake session for exclusion check");
        var loaded = new SettingsStore(store); await loaded.LoadAsync();
        Assert.Equal(1, loaded.Value.MusicSection); Assert.NotNull(loaded.Value.WeatherPlace);
        using var reopened = new LocalStore(root); await reopened.InitializeAsync();
        Assert.Equal(snippet.Value, Assert.Single(await reopened.SnippetsAsync()).Value);
        var zip = Path.Combine(root, "export.zip"); await store.ExportAsync(zip);
        using var archive = System.IO.Compression.ZipFile.OpenRead(zip);
        Assert.DoesNotContain(archive.Entries, entry => entry.FullName.StartsWith("Browser/", StringComparison.OrdinalIgnoreCase));
    }
    private readonly string root = Path.Combine(Path.GetTempPath(), "Notch-tests-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); if (Directory.Exists(root)) Directory.Delete(root,true); }
    [Fact] public async Task MigrationsAndExactContentSurviveRestartAndExport()
    {
        using var store = new LocalStore(root); await store.InitializeAsync();
        var note = new Note(Guid.NewGuid(),"Title"," 0012\nZoë 雪\r\n  ",true,DateTimeOffset.UtcNow); await store.SaveAsync(note);
        var snippet = new Snippet(Guid.NewGuid(),"Key",note.Text,["one","two"],true,note.ModifiedUtc); await store.SaveAsync(snippet);
        await store.SaveAsync(new Todo(Guid.NewGuid(),"Task",false,2,DateTimeOffset.UtcNow));
        using var second = new LocalStore(root); await second.InitializeAsync();
        Assert.Equal(note,Assert.Single(await second.NotesAsync()));
        var saved = Assert.Single(await second.SnippetsAsync()); Assert.Equal(snippet.Value,saved.Value); Assert.Equal(snippet.Tags,saved.Tags);
        var zip = Path.Combine(root,"backup.zip"); await store.ExportAsync(zip);
        await store.DeleteNoteAsync(note.Id); await store.ImportAsync(zip); Assert.Equal(note.Text,Assert.Single(await store.NotesAsync()).Text);
        Assert.True(Directory.GetFiles(Path.Combine(root,"Backups"),"before-import-*.zip").Length>0);
    }
    [Fact] public async Task LegacyShelfCopiesSurviveBackupAndRestore()
    {
        using var store = new LocalStore(root); await store.InitializeAsync();
        var id = Guid.NewGuid(); var directory = Path.Combine(store.ShelfRoot,id.ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory,"saved.txt"); await File.WriteAllTextAsync(path,"saved copy");
        await store.AddShelfAsync(new(id,"saved.txt",path,10,DateTimeOffset.UtcNow));
        var orphanDirectory = Path.Combine(store.ShelfRoot,"retained-copy"); Directory.CreateDirectory(orphanDirectory);
        var orphanPath = Path.Combine(orphanDirectory,"also-saved.txt"); await File.WriteAllTextAsync(orphanPath,"keep this too");
        var zip = Path.Combine(root,"legacy-backup.zip"); await store.ExportAsync(zip);
        await File.WriteAllTextAsync(path,"changed"); await store.ImportAsync(zip);
        Assert.Equal("saved copy",await File.ReadAllTextAsync(Assert.Single(await store.ShelfAsync()).StoredPath));
        Assert.Equal("keep this too",await File.ReadAllTextAsync(orphanPath));
    }
    [Theory] [InlineData(7,0)] [InlineData(99,0)] [InlineData(-1,0)] [InlineData(3,3)] [InlineData(6,6)]
    public async Task SettingsRetainValidTabsAndRecoverRemovedFilesTab(int saved,int expected)
    {
        using var store = new LocalStore(root); await store.InitializeAsync();
        await File.WriteAllTextAsync(Path.Combine(root,"settings.json"),"{\"SelectedTab\":"+saved+",\"MaxFileBytes\":100}");
        var settings = new SettingsStore(store); await settings.LoadAsync();
        Assert.Equal(expected,settings.Value.SelectedTab);
    }
    [Fact] public async Task SettingsAndWarningStateAreAtomicAndPersistent()
    {
        using var store = new LocalStore(root); await store.InitializeAsync(); var first = new SettingsStore(store); first.Value.WarningThreshold=70; await first.SaveAsync();
        var second = new SettingsStore(store); await second.LoadAsync(); Assert.Equal(70,second.Value.WarningThreshold);
        await store.SetCacheAsync("warning_state","account-a","{\"handled\":true}"); Assert.Null(await store.GetCacheAsync("warning_state","account-b")); Assert.NotNull(await store.GetCacheAsync("warning_state","account-a"));
        Assert.True(await store.ConsumeEventAsync("event")); Assert.False(await store.ConsumeEventAsync("event"));
    }
    [Fact] public async Task InstalledActivityBridgeFollowsTheActualDataRootAndConsumesNewEvents()
    {
        using var store=new LocalStore(root);await store.InitializeAsync();
        var bridgeDirectory=Path.Combine(root,"CodexBridge");Directory.CreateDirectory(bridgeDirectory);
        var destination=Path.Combine(bridgeDirectory,"event-directory.txt");
        var retiredDirectory=Path.Combine(root,"retired-events");Directory.CreateDirectory(retiredDirectory);
        var retainedEvent=Path.Combine(retiredDirectory,"old.json");await File.WriteAllTextAsync(retainedEvent,"retained");
        await File.WriteAllTextAsync(destination,retiredDirectory);
        var tracker=new ActivityTracker();using var inbox=new CodexActivityInbox(store,new SettingsStore(store),tracker);
        var observed=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        inbox.Changed+=()=>observed.TrySetResult();inbox.Start();
        Assert.Equal(store.EventRoot,await File.ReadAllTextAsync(destination));
        Assert.Equal(retiredDirectory,await File.ReadAllTextAsync(destination+".notch.bak"));
        Assert.Equal("retained",await File.ReadAllTextAsync(retainedEvent));
        var now=DateTimeOffset.UtcNow;var e=new CodexEvent(1,"routing-test","codex-hook","session","turn",now,ActivityKind.PromptSubmitted);
        var temporary=Path.Combine(store.EventRoot,"event.tmp");
        await File.WriteAllTextAsync(temporary,System.Text.Json.JsonSerializer.Serialize(e));File.Move(temporary,Path.ChangeExtension(temporary,"json"));
        await observed.Task.WaitAsync(TimeSpan.FromSeconds(5));
        lock(tracker) Assert.Equal(TurnState.Running,Assert.Single(tracker.Activities).State);
        Assert.True(inbox.HasObservedEvents);
    }
    [Fact] public void GpuAggregatesProcessesWithinEachEngineOnly()
    {
        var value = PerformanceSampler.Gpu([("pid_1_luid_0x00000000_0x12345678_phys_0_eng_0_engtype_3D",20),("pid_2_luid_0x00000000_0x12345678_phys_0_eng_0_engtype_3D",35),("pid_3_luid_0x00000000_0x12345678_phys_0_eng_1_engtype_Copy",40)]);
        Assert.Equal(55,value); Assert.Null(PerformanceSampler.Gpu([]));
    }
    [Fact] public void WeatherDatesFollowLocationAcrossDaylightSaving()
    {
        var place = new Place("Brussels","","Belgium",50,4,"Europe/Brussels");
        var first = new DateTimeOffset(2026,10,25,0,0,0,TimeSpan.Zero); var second = first.AddHours(1);
        var forecast = new Forecast(place,first,[new(first,1,null,null,null,null,null),new(second,2,null,null,null,null,null)]);
        Assert.Equal(2,forecast.ForDay(new DateOnly(2026,10,25)).Length); Assert.Equal(2,forecast.LocalTime(forecast.Hours[0]).Hour); Assert.Equal(2,forecast.LocalTime(forecast.Hours[1]).Hour);
        Assert.True(forecast.IsStale(first.AddHours(3)));
    }
}
