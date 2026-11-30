using System.Text.Json;
using Notch.Core;
using Xunit;

namespace Notch.Core.Tests;

public class WorkspaceTests
{
    private static readonly Place City = new("Brussels", "", "Belgium", 50.85, 4.35, "Europe/Brussels");
    [Fact] public void OldSettingsKeepSavedCityAndAdoptAutomaticLocation()
    {
        var old = JsonSerializer.Serialize(new { WeatherPlace = City, SelectedTab = 6, WarningThreshold = 70 });
        var settings = JsonSerializer.Deserialize<AppSettings>(old)!;
        Assert.Equal(WeatherLocationMode.Automatic, settings.WeatherLocationMode);
        Assert.Equal(City, settings.WeatherPlace); Assert.Equal(6, settings.SelectedTab);
        Assert.Equal(70, settings.WarningThreshold); Assert.False(settings.LocationPermissionGranted);
    }
    [Theory]
    [InlineData(LocationState.Denied)] [InlineData(LocationState.Unavailable)] [InlineData(LocationState.PermissionRequired)]
    public async Task FailedLocationRetainsSavedCityWithoutRequestingPermission(LocationState state)
    {
        var provider = new FakeLocation(new(state, null, "Cannot locate"));
        var result = await WeatherLocationSelection.ResolveAsync(new() { WeatherPlace = City }, provider, false);
        Assert.Equal(City, result.Place); Assert.Equal(state, result.State);
        Assert.False(provider.RequestedPermission); Assert.Contains("saved location", result.Message);
    }
    [Fact] public async Task AutomaticLocationPrefersLatestCoordinatesAndManualNeverCallsProvider()
    {
        var current = City with { Name = "Current location", Latitude = 51, TimeZone = "auto" };
        var provider = new FakeLocation(new(LocationState.Available, current, "Automatic"));
        var settings = new AppSettings { WeatherPlace = City };
        Assert.Equal(current, (await WeatherLocationSelection.ResolveAsync(settings, provider, true)).Place);
        Assert.True(provider.RequestedPermission); Assert.Equal(1, provider.Calls);
        settings.WeatherLocationMode = WeatherLocationMode.Manual;
        Assert.Equal(City, (await WeatherLocationSelection.ResolveAsync(settings, provider, false)).Place);
        Assert.Equal(1, provider.Calls);
    }
    [Fact] public async Task MissingLocationRemainsUnavailableRatherThanInventingCoordinates()
    {
        var result = await WeatherLocationSelection.ResolveAsync(new(), new FakeLocation(new(LocationState.Unavailable, null, "Unavailable")), false);
        Assert.Null(result.Place); Assert.Equal(LocationState.Unavailable, result.State);
    }
    [Fact] public void ClipboardCaptureOnlyShortensTitleAndRetainsExactValue()
    {
        const string value = " 0012  \r\nZoë 雪\n  \t";
        var now = DateTimeOffset.UtcNow;
        var first = SnippetCapture.FromClipboard(value, now);
        var second = SnippetCapture.FromClipboard(new string('x', 200) + "\r\n 00001 ", now);
        Assert.Equal(value, first.Value); Assert.Equal("0012", first.Title); Assert.Empty(first.Tags);
        Assert.Equal(now, first.ModifiedUtc); Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(49, second.Title.Length); Assert.Equal(new string('x', 200) + "\r\n 00001 ", second.Value);
    }
    private sealed class FakeLocation(LocationResult result) : ILocationProvider
    {
        public bool RequestedPermission { get; private set; }
        public int Calls { get; private set; }
        public Task<LocationResult> LocateAsync(bool requestPermission, CancellationToken ct = default)
        { Calls++; RequestedPermission = requestPermission; return Task.FromResult(result); }
    }
}
