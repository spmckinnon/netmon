using NetMon.Core;

namespace NetMon.Tests;

public sealed class HoverCardTests
{
    [Fact]
    public void Build_PassesThroughInternetRates()
    {
        var data = HoverCardModel.Build(1_500, 2_500);
        Assert.Equal(1_500, data.DownloadBytesPerSecond);
        Assert.Equal(2_500, data.UploadBytesPerSecond);
    }

    [Fact]
    public void Build_ClampsNegativeRatesToZero()
    {
        var data = HoverCardModel.Build(-100, -1);
        Assert.Equal(0, data.DownloadBytesPerSecond);
        Assert.Equal(0, data.UploadBytesPerSecond);
    }

    private static readonly HoverCardRect Screen = new(0, 0, 1920, 1080);

    [Fact]
    public void Place_BottomTaskbar_PutsCardAboveTrayRightAligned()
    {
        // TrayNotifyWnd near the bottom-right corner.
        var anchor = new HoverCardRect(1700, 1040, 1920, 1080);
        var (x, y) = HoverCardModel.Place(260, 110, anchor, Screen);
        Assert.Equal(1920 - 260, x);
        Assert.Equal(1040 - 110 - HoverCardModel.GapPx, y);
    }

    [Fact]
    public void Place_TopTaskbar_PutsCardBelowTray()
    {
        var anchor = new HoverCardRect(1700, 0, 1920, 40);
        var (x, y) = HoverCardModel.Place(260, 110, anchor, Screen);
        Assert.Equal(1920 - 260, x);
        Assert.Equal(40 + HoverCardModel.GapPx, y);
    }

    [Fact]
    public void Place_ClampsCardInsideScreenWhenTrayIsAtLeftEdge()
    {
        var anchor = new HoverCardRect(0, 1040, 40, 1080);
        var (x, y) = HoverCardModel.Place(260, 110, anchor, Screen);
        Assert.Equal(0, x);
        Assert.Equal(1040 - 110 - HoverCardModel.GapPx, y);
    }
}
