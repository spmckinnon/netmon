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
    string? LanAdapterId = null)
{
    public static AppSettings Defaults { get; } = new();

    /// <summary>True when the user asked for auto-detect (no explicit adapter).</summary>
    public bool UseAutoDetectAdapter => SelectedAdapterId is null;
}
