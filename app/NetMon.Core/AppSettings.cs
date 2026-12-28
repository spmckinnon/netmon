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
    /// <summary>Saved tray-popup placement (drag/resize); null = default bottom-right.</summary>
    PopupBounds? PopupBounds = null)
{
    /// <summary>Tray-popup transparency as a Window.Opacity factor (default
    /// 0.95). Clamped to 0.15..1.0 on assignment, including JSON
    /// deserialization.</summary>
    private double _popupOpacity = 0.95;

    public double PopupOpacity
    {
        get => _popupOpacity;
        init => _popupOpacity = ClampPopupOpacity(value);
    }

    public static double ClampPopupOpacity(double value) => Math.Clamp(value, 0.15, 1.0);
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
