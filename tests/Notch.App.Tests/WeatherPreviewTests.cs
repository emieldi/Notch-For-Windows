using Notch.App.ViewModels;
using Notch.Core;
using Xunit;

namespace Notch.App.Tests;

public class WeatherPreviewTests
{
    private static readonly DateTimeOffset Now=DateTimeOffset.Parse("2026-12-01T00:15:00Z");
    private static readonly Place City=new("Leuven","Flemish Brabant","Belgium",50.88,4.7,"Europe/Brussels");

    [Fact] public void PreviewUsesTheLocationsDayForHighAndLowAndKeepsTheCurrentReadingSeparate()
    {
        var forecast=new Forecast(City,Now.AddMinutes(-10),[
            new(Now.AddMinutes(-135),99,98,0,10,0,0),
            new(Now.AddMinutes(-75),4,2,10,10,3,0),
            new(Now.AddMinutes(-15),7,5,70,15,61,1),
            new(Now.AddHours(8),11,10,20,10,2,0)]);
        var preview=WeatherPreview.Create(forecast,Now);
        Assert.Equal("7°",preview.Temperature);Assert.Equal("Rain",preview.Conditions);
        Assert.Contains("Feels 5°",preview.Detail);Assert.Contains("H 11° · L 4°",preview.Detail);Assert.Contains("Rain 70%",preview.Detail);
        Assert.DoesNotContain("99",preview.Detail);Assert.False(preview.IsCached);
        Assert.Equal("Leuven",preview.LocationLabel);
    }
    [Fact] public void ExpiredHoursAndMissingMeasurementsNeverBecomeFakeCurrentWeather()
    {
        var expired=new Forecast(City,Now.AddDays(-2),[new(Now.AddDays(-2),18,20,0,4,0,0)]);
        var preview=WeatherPreview.Create(expired,Now);
        Assert.Equal("—°",preview.Temperature);Assert.Equal("Forecast unavailable",preview.Conditions);
        Assert.True(preview.IsCached);Assert.Contains("cached",preview.LocationLabel);Assert.Contains("Current conditions unavailable",preview.Status);
        var missing=WeatherPreview.Create(new(City,Now,[new(Now,null,null,null,null,null,null)]),Now);
        Assert.Equal("—°",missing.Temperature);Assert.Equal("Open weather to refresh",missing.Detail);
        Assert.DoesNotContain("0%",missing.Description);
    }
    [Fact] public void AFailedRefreshLabelsEvenARecentForecastAsCached()
    {
        var preview=WeatherPreview.Create(new(City,Now,[new(Now,8,6,30,12,3,0)]),Now,offline:true);
        Assert.Equal("8°",preview.Temperature);Assert.True(preview.IsCached);Assert.Contains("Offline",preview.Status);
        Assert.Contains("cached",preview.LocationLabel);
    }
}
