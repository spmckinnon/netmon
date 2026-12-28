namespace NetMon.Core;

public enum ThemeMode { Dark, Light }

/// <summary>App settings, persisted as JSON (see <see cref="SettingsStore"/>).
/// Defaults follow the spec: dark theme, start with Windows, hide to tray.</summary>
public sealed record AppSettings(
    bool HasCompletedFirstRun = false,
    ThemeMode Theme = ThemeMode.Dark,
    bool StartWithWindows = true,
    bool HideToTrayOnClose = true,
    string? SelectedAdapterId = null,
    string? LanAdapterId = null,
    /// <summary>Floating always-on-top dual-bar overlay. Default on; toggle in Settings.</summary>
    bool OverlayEnabled = true,
    /// <summary>Saved overlay placement (drag/resize); null = default top-right.</summary>
    OverlayBounds? OverlayBounds = null)
{
    /// <summary>Overlay transparency as a Window.Opacity factor (default
    /// 0.85). Clamped to 0.15..1.0 on assignment, including JSON
    /// deserialization.</summary>
    private double _overlayOpacity = 0.85;

    public double OverlayOpacity
    {
        get => _overlayOpacity;
        init => _overlayOpacity = ClampOverlayOpacity(value);
    }

    public static double ClampOverlayOpacity(double value) => Math.Clamp(value, 0.15, 1.0);
    /// <summary>Graph colours for every chart/bar. Defaults to the previous
    /// hardcoded download/upload colours.</summary>
    public GraphColours Colours { get; init; } = GraphColours.Defaults;

    private int _pollIntervalSeconds = 1;

    /// <summary>Polling interval in seconds (default 1). Clamped to 1..10 on
    /// assignment, including JSON deserialization.</summary>
    public int PollIntervalSeconds
    {
        get => _pollIntervalSeconds;
        init => _pollIntervalSeconds = Math.Clamp(value, 1, 10);
    }

    public static int ClampPollIntervalSeconds(int value) => Math.Clamp(value, 1, 10);
    public static AppSettings Defaults { get; } = new();

    /// <summary>True when the user asked for auto-detect (no explicit adapter).</summary>
    public bool UseAutoDetectAdapter => SelectedAdapterId is null;
}
