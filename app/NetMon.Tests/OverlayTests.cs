using NetMon.Core;

namespace NetMon.Tests;

public sealed class OverlayTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 27, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void OverlayEnabled_DefaultsOn_AndRoundTrips()
    {
        Assert.True(new AppSettings().OverlayEnabled);
        Assert.True(AppSettings.Defaults.OverlayEnabled);

        var store = new SettingsStore(Path.Combine(Path.GetTempPath(),
            "netmon-tests-" + Guid.NewGuid().ToString("N"), "settings.json"));
        var settings = AppSettings.Defaults with { OverlayEnabled = false };
        store.Save(settings);
        Assert.False(store.Load().OverlayEnabled);

        // A file written before the field existed loads as default (on).
        var legacy = new SettingsStore(Path.Combine(Path.GetTempPath(),
            "netmon-tests-" + Guid.NewGuid().ToString("N"), "settings.json"));
        Directory.CreateDirectory(Path.GetDirectoryName(legacy.FilePath)!);
        File.WriteAllText(legacy.FilePath, "{\"HasCompletedFirstRun\":true}");
        Assert.True(legacy.Load().OverlayEnabled);
    }

    [Fact]
    public void SettingsStore_OverlayEnabled_PersistsAndRaisesOnlyOnChange()
    {
        var store = new SettingsStore(Path.Combine(Path.GetTempPath(),
            "netmon-tests-" + Guid.NewGuid().ToString("N"), "settings.json"));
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
        // The overlay draws TrayIconModel.Build output, so its fills/labels
        // are by construction the tray icon's, against the 1 Gbps scale.
        var data = TrayIconModel.Build(62_500_000, 31_250_000, availableWidthPx: 320,
            GraphColours.Defaults);
        Assert.Equal(TrayMode.Bars, data.Mode);
        Assert.Equal(0.5, data.DownloadFill);
        Assert.Equal(0.25, data.UploadFill);
        Assert.Equal(GraphColours.DefaultDownload, data.DownloadColour);
        Assert.Equal(GraphColours.DefaultUpload, data.UploadColour);
    }
}
