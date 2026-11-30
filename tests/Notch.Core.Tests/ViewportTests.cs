using Notch.Core;
using Xunit;

namespace Notch.Core.Tests;

public class ViewportTests
{
    [Theory]
    [InlineData(1920,1080,1,520,390)]
    [InlineData(1280,720,2,520,390)]
    [InlineData(3840,2160,2,760,560)]
    [InlineData(1080,1920,1.5,760,560)]
    [InlineData(1024,768,1.75,760,560)]
    [InlineData(800,600,2.5,320,168)]
    public void EntirePanelFitsWithoutChangingItsAspectRatio(double pixelsWide,double pixelsHigh,double dpiScale,double width,double height)
    {
        var availableWidth=pixelsWide/dpiScale;var availableHeight=(pixelsHigh-48)/dpiScale;
        var fit=ViewportFit.Within(width,height,availableWidth,availableHeight);
        Assert.InRange(fit.Width,1,availableWidth+.001);Assert.InRange(fit.Height,1,availableHeight+.001);
        Assert.Equal(width/height,fit.Width/fit.Height,8);Assert.InRange(fit.Scale,double.Epsilon,1);
        if(width<=availableWidth && height<=availableHeight) {Assert.Equal(width,fit.Width);Assert.Equal(height,fit.Height);Assert.Equal(1,fit.Scale);}
    }
    [Fact] public void ClockUsesTheSmallIdlePill()
    {
        var pill=PillPresentation.Create([],null,new DateTimeOffset(2026,11,12,23,59,0,TimeSpan.Zero));
        Assert.True(pill.IsIdle);Assert.Equal(68,pill.Width);Assert.Equal(22,pill.Height);Assert.Equal(5,pill.Text.Length);
    }
}
