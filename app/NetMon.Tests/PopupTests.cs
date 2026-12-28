using NetMon.Core;

namespace NetMon.Tests;

public sealed class PopupTests
{
    private static readonly PopupBounds Start = new(Left: 1000, Top: 600, Width: 440, Height: 380);

    private static SettingsStore FreshStore() => new(Path.Combine(Path.GetTempPath(),
        "netmon-tests-" + Guid.NewGuid().ToString("N"), "settings.json"));

    [Fact]
    public void PopupOpacity_Defaults95_ClampsAndRoundTrips()
    {
        Assert.Equal(0.95, new AppSettings().PopupOpacity);
        Assert.Equal(0.15, AppSettings.ClampPopupOpacity(0.01));
        Assert.Equal(1.0, AppSettings.ClampPopupOpacity(2.0));

        var store = FreshStore();
        var seen = new List<double>();
        store.PopupOpacityChanged += seen.Add;

        store.PopupOpacity = 0.95; // already default: no event
        store.PopupOpacity = 0.5;
        store.PopupOpacity = 0.5; // no repeat event
        store.PopupOpacity = 0.01; // clamps to 0.15

        Assert.Equal(new[] { 0.5, 0.15 }, seen);
        Assert.Equal(0.15, new SettingsStore(store.FilePath).Load().PopupOpacity);
    }

    [Fact]
    public void PopupBounds_PersistsAndRoundTrips()
    {
        var store = FreshStore();
        Assert.Null(store.Load().PopupBounds);
        var bounds = new PopupBounds(Left: 1234, Top: 56, Width: 640, Height: 420);
        store.PopupBounds = bounds;
        Assert.Equal(bounds, new SettingsStore(store.FilePath).Load().PopupBounds);
    }

    [Theory]
    [InlineData("SE", 100.0, 40.0, 1000.0, 600.0, 540.0, 420.0)]
    [InlineData("NW", -100.0, -40.0, 900.0, 560.0, 540.0, 420.0)]
    [InlineData("NE", 100.0, -40.0, 1000.0, 560.0, 540.0, 420.0)]
    [InlineData("SW", -100.0, 40.0, 900.0, 600.0, 540.0, 420.0)]
    public void ResizeCorner_MovesOnlyDraggedCorner_OppositeFixed(
        string corner, double dx, double dy, double left, double top, double width, double height)
    {
        var resized = PopupGeometry.ResizeCorner(Start, corner, dx, dy);
        Assert.Equal(new PopupBounds(left, top, width, height), resized);
    }

    [Fact]
    public void ResizeCorner_ClampsToMinAndMaxSize()
    {
        var shrunk = PopupGeometry.ResizeCorner(Start, "SE", -1000, -1000);
        Assert.Equal(new PopupBounds(1000, 600, PopupGeometry.MinWidth, PopupGeometry.MinHeight), shrunk);

        var grown = PopupGeometry.ResizeCorner(Start, "SE", 10000, 10000);
        Assert.Equal(new PopupBounds(1000, 600, PopupGeometry.MaxWidth, PopupGeometry.MaxHeight), grown);

        // Shrinking from NW keeps the bottom-right (1440, 980) fixed.
        var shrunkNW = PopupGeometry.ResizeCorner(Start, "NW", 1000, 1000);
        Assert.Equal(new PopupBounds(1440 - PopupGeometry.MinWidth, 980 - PopupGeometry.MinHeight,
            PopupGeometry.MinWidth, PopupGeometry.MinHeight), shrunkNW);
    }

    [Theory]
    [InlineData("E", 100.0, 40.0, 1000.0, 600.0, 540.0, 380.0)]  // dy ignored on E
    [InlineData("W", -100.0, 40.0, 900.0, 600.0, 540.0, 380.0)]  // dy ignored on W
    [InlineData("N", 100.0, -40.0, 1000.0, 560.0, 440.0, 420.0)]  // dx ignored on N
    [InlineData("S", 100.0, 40.0, 1000.0, 600.0, 440.0, 420.0)]   // dx ignored on S
    public void ResizeCorner_EdgesMoveOnlyTheirAxis(
        string edge, double dx, double dy, double left, double top, double width, double height)
    {
        var resized = PopupGeometry.ResizeCorner(Start, edge, dx, dy);
        Assert.Equal(new PopupBounds(left, top, width, height), resized);
    }

    [Fact]
    public void ResizeCorner_EdgesClampKeepingOppositeEdgeFixed()
    {
        // Dragging N down past min keeps bottom (980) fixed.
        var shrunkN = PopupGeometry.ResizeCorner(Start, "N", 0, 1000);
        Assert.Equal(new PopupBounds(1000, 980 - PopupGeometry.MinHeight, 440, PopupGeometry.MinHeight), shrunkN);
        // Dragging W right past min keeps right (1440) fixed.
        var shrunkW = PopupGeometry.ResizeCorner(Start, "W", 1000, 0);
        Assert.Equal(new PopupBounds(1440 - PopupGeometry.MinWidth, 600, PopupGeometry.MinWidth, 380), shrunkW);
    }

    [Fact]
    public void IsVisibleOnAnyScreen_RequiresRealOverlap()
    {
        var screens = new[] { (0.0, 0.0, 1920.0, 1080.0), (-1920.0, 0.0, 0.0, 1080.0) };
        Assert.True(PopupGeometry.IsVisibleOnAnyScreen(new PopupBounds(1800, 1000, 440, 380), screens));
        Assert.True(PopupGeometry.IsVisibleOnAnyScreen(new PopupBounds(-1900, 100, 440, 380), screens));
        Assert.False(PopupGeometry.IsVisibleOnAnyScreen(new PopupBounds(5000, 100, 440, 380), screens));
        Assert.False(PopupGeometry.IsVisibleOnAnyScreen(new PopupBounds(100, 100, 0, 380), screens));
        Assert.False(PopupGeometry.IsVisibleOnAnyScreen(new PopupBounds(1880, 100, 440, 380), screens)); // only 40px visible
    }
}
