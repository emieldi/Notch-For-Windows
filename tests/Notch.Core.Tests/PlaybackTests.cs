using Notch.Core;
using Xunit;

namespace Notch.Core.Tests;

public class PlaybackTests
{
    private static readonly DateTimeOffset Now = new(2026,11,8,12,0,0,TimeSpan.Zero);
    [Theory]
    [InlineData(true,15,20)]
    [InlineData(false,15,10)]
    [InlineData(true,-15,10)]
    public void TimelineAdvancesOnlyWhilePlayingAndStaysWithinDuration(bool playing,int age,int expected)
    {
        var item = new MediaItem("spotify","Spotify.exe","Song","Artist",playing,null,TimeSpan.FromSeconds(10),TimeSpan.FromSeconds(20),true,true,true,true,null,Now.AddSeconds(-age));
        Assert.Equal(expected,item.PositionAt(Now).TotalSeconds);
    }
    [Fact] public void UnknownTimelineDoesNotInventElapsedPlayback()
    {
        var item = new MediaItem("s","Spotify.exe","Song","Artist",true,null,TimeSpan.FromSeconds(10),TimeSpan.Zero,true,true,true,false,null);
        Assert.Equal(10,item.PositionAt(Now).TotalSeconds);
    }
    [Fact] public void BrowserSourceIsNotGuessedToBeSpotify()
    {
        var item = new MediaItem("s","SpotifyAB.SpotifyMusic_abc!Spotify","Song","Artist",true,null,TimeSpan.Zero,TimeSpan.Zero,false,true,false,false,null);
        Assert.True(item.IsSpotify); Assert.Equal("Spotify · Song",item.DisplayLabel);
        Assert.False((item with {Source="chrome.exe"}).IsSpotify);
        Assert.Equal("Chrome · Song",(item with {Source="chrome.exe"}).DisplayLabel);
    }
}
