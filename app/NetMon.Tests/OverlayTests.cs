using NetMon.Core;

namespace NetMon.Tests;

public sealed class OverlayTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 27, 0, 0, 0, TimeSpan.Zero);
    private static readonly OverlayBounds Start = new(Left: 100, Top: 100, Width: 320, Height: 64);

    private static SettingsStore FreshStore() => new(Path.Combine(Path.GetTempPath(),
        "netmon-tests-" + Guid.NewGuid().ToString("N"), "settings.json"));

    [Fact]
    public void OverlayEnabled_DefaultsOn_AndRoundTrips()
    {
        Assert.True(new AppSettings().OverlayEnabled);
        Assert.True(AppSettings.Defaults.OverlayEnabled);

        var store = FreshStore();
        var settings = AppSettings.Defaults with { OverlayEnabled = false };
        store.Save(settings);
        Assert.False(store.Load().OverlayEnabled);

        // A file written before the field existed loads as default (on).
        var legacy = FreshStore();
        Directory.CreateDirectory(Path.GetDirectoryName(legacy.FilePath)!);
        File.WriteAllText(legacy.FilePath, "{\"HasCompletedFirstRun\":true}");
        Assert.True(legacy.Load().OverlayEnabled);
    }

    [Fact]
    public void SettingsStore_OverlayEnabled_PersistsAndRaisesOnlyOnChange()
    {
        var store = FreshStore();
        var seen = new List<bool>();
        store.OverlayChanged += seen.Add;

        store.OverlayEnabled = true; // already default: no event
        store.OverlayEnabled = false;
        store.OverlayEnabled = false; // no repeat event
        store.OverlayEnabled = true;

        Assert.Equal(new[] { false, true }, seen);
        Assert.True(new SettingsStore(store.FilePath).Load().OverlayEnabled);
    }

    [Fact]
    public void OverlayOpacity_Defaults85_ClampsAndRoundTrips()
    {
        Assert.Equal(0.85, new AppSettings().OverlayOpacity);
        Assert.Equal(0.15, AppSettings.ClampOverlayOpacity(0.01));
        Assert.Equal(1.0, AppSettings.ClampOverlayOpacity(2.0));
        Assert.Equal(0.5, AppSettings.ClampOverlayOpacity(0.5));

        var store = FreshStore();
        var seen = new List<double>();
        store.OverlayOpacityChanged += seen.Add;

        store.OverlayOpacity = 0.85; // already default: no event
        store.OverlayOpacity = 0.5;
        store.OverlayOpacity = 0.5; // no repeat event
        store.OverlayOpacity = 0.01; // clamps to 0.15

        Assert.Equal(new[] { 0.5, 0.15 }, seen);
        Assert.Equal(0.15, new SettingsStore(store.FilePath).Load().OverlayOpacity);
    }

    [Fact]
    public void OverlayBounds_PersistsAndRoundTrips()
    {
        var store = FreshStore();
        Assert.Null(store.Load().OverlayBounds);
        var bounds = new OverlayBounds(Left: 1234, Top: 56, Width: 640, Height: 120);
        store.OverlayBounds = bounds;
        Assert.Equal(bounds, new SettingsStore(store.FilePath).Load().OverlayBounds);
    }

    [Theory]
    [InlineData("SE", 100.0, 40.0, 100.0, 100.0, 420.0, 104.0)]
    [InlineData("NW", -100.0, -40.0, 0.0, 60.0, 420.0, 104.0)]
    [InlineData("NE", 100.0, -40.0, 100.0, 60.0, 420.0, 104.0)]
    [InlineData("SW", -100.0, 40.0, 0.0, 100.0, 420.0, 104.0)]
    public void ResizeCorner_MovesOnlyDraggedCorner_OppositeFixed(
        string corner, double dx, double dy, double left, double top, double width, double height)
    {
        var resized = OverlayGeometry.ResizeCorner(Start, corner, dx, dy);
        Assert.Equal(new OverlayBounds(left, top, width, height), resized);
    }

    [Fact]
    public void ResizeCorner_ClampsToMinAndMaxSize()
    {
        var shrunk = OverlayGeometry.ResizeCorner(Start, "SE", -1000, -1000);
        Assert.Equal(new OverlayBounds(100, 100, OverlayGeometry.MinWidth, OverlayGeometry.MinHeight), shrunk);

        var grown = OverlayGeometry.ResizeCorner(Start, "SE", 10000, 10000);
        Assert.Equal(new OverlayBounds(100, 100, OverlayGeometry.MaxWidth, OverlayGeometry.MaxHeight), grown);

        // Shrinking from NW keeps the bottom-right (420, 164) fixed.
        var shrunkNW = OverlayGeometry.ResizeCorner(Start, "NW", 1000, 1000);
        Assert.Equal(new OverlayBounds(420 - OverlayGeometry.MinWidth, 164 - OverlayGeometry.MinHeight,
            OverlayGeometry.MinWidth, OverlayGeometry.MinHeight), shrunkNW);
    }

    [Fact]
    public void IsVisibleOnAnyScreen_RequiresRealOverlap()
    {
        var screens = new[] { (0.0, 0.0, 1920.0, 1080.0), (-1920.0, 0.0, 0.0, 1080.0) };
        Assert.True(OverlayGeometry.IsVisibleOnAnyScreen(new OverlayBounds(1800, 1000, 320, 64), screens));
        Assert.True(OverlayGeometry.IsVisibleOnAnyScreen(new OverlayBounds(-1900, 100, 320, 64), screens));
        Assert.False(OverlayGeometry.IsVisibleOnAnyScreen(new OverlayBounds(5000, 100, 320, 64), screens));
        Assert.False(OverlayGeometry.IsVisibleOnAnyScreen(new OverlayBounds(100, 100, 0, 64), screens));
        Assert.False(OverlayGeometry.IsVisibleOnAnyScreen(new OverlayBounds(1880, 100, 320, 64), screens)); // only 40px visible
    }

    [Fact]
    public void ShouldReassert_FirstPollAndAfterInterval()
    {
        Assert.True(OverlayTopmostPolicy.ShouldReassert(T0, null, false, false));
        Assert.False(OverlayTopmostPolicy.ShouldReassert(T0.AddMilliseconds(999), T0, false, false));
        Assert.True(OverlayTopmostPolicy.ShouldReassert(T0.AddSeconds(1), T0, false, false));
    }

    [Fact]
    public void ShouldReassert_ImmediatelyOnForegroundOrFullscreenChange()
    {
        Assert.True(OverlayTopmostPolicy.ShouldReassert(T0.AddMilliseconds(1), T0, foregroundChanged: true, fullscreenStateChanged: false));
        Assert.True(OverlayTopmostPolicy.ShouldReassert(T0.AddMilliseconds(1), T0, foregroundChanged: false, fullscreenStateChanged: true));
    }

    [Theory]
    [InlineData(0, 0, 1920, 1080, 0, 0, 1920, 1080, true)]       // exact fullscreen
    [InlineData(1, 1, 1919, 1079, 0, 0, 1920, 1080, true)]       // within 2px tolerance
    [InlineData(0, 0, 1917, 1080, 0, 0, 1920, 1080, false)]      // 3px short: windowed
    [InlineData(200, 100, 1720, 900, 0, 0, 1920, 1080, false)]   // ordinary window
    [InlineData(-1920, 0, 0, 1080, -1920, 0, 0, 1080, true)]     // negative-origin monitor
    public void IsFullscreenWindow_ComparesExtentsWithTolerance(
        int wl, int wt, int wr, int wb, int sl, int st, int sr, int sb, bool expected)
        => Assert.Equal(expected,
            OverlayTopmostPolicy.IsFullscreenWindow(wl, wt, wr, wb, sl, st, sr, sb));

    [Fact]
    public void OverlayData_ReusesTrayScaleAndColours_InternetOnly()
    {
        var data = TrayIconModel.Build(62_500_000, 31_250_000, availableWidthPx: 320,
            GraphColours.Defaults);
        Assert.Equal(TrayMode.Bars, data.Mode);
        Assert.Equal(0.5, data.DownloadFill);
        Assert.Equal(0.25, data.UploadFill);
        Assert.Equal(GraphColours.DefaultDownload, data.DownloadColour);
        Assert.Equal(GraphColours.DefaultUpload, data.UploadColour);
    }
}
