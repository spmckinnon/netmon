namespace NetMon.Core;

/// <summary>
/// The single source for download/upload graph colours (spec: Settings graph
/// colours applied everywhere at once). Defaults are the values previously
/// hardcoded in LiveChart / MainWindow / the tray icon.
/// </summary>
public sealed record GraphColours(string Download, string Upload)
{
    public const string DefaultDownload = "#4CAF50";
    public const string DefaultUpload = "#FF9800";

    public static GraphColours Defaults { get; } = new(DefaultDownload, DefaultUpload);
}
