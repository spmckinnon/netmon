namespace NetMon.Core;

public enum TrayMode
{
    /// <summary>Dual bars (download over upload) with arrow + number beside each.</summary>
    Bars,

    /// <summary>Stacked colour pills, for a taskbar too small for bars.</summary>
    Pills,
}

/// <summary>Everything the tray icon needs to draw one frame, Internet only.</summary>
public sealed record TrayBarData(
    TrayMode Mode,
    double DownloadFill,
    double UploadFill,
    string DownloadLabel,
    string UploadLabel,
    string DownloadColour,
    string UploadColour);

/// <summary>
/// Pure tray-icon math: fill is rate / 1 Gbps capped at 100%, bars need
/// ~110px of width, otherwise stacked pills. No drawing here — the App layer
/// renders <see cref="TrayBarData"/> with System.Drawing.
/// </summary>
public static class TrayIconModel
{
    /// <summary>Fixed scale for both bars: 1 Gbps in bytes per second.</summary>
    public const double MaxBytesPerSecond = 1_000_000_000.0 / 8; // 125,000,000

    /// <summary>Below this available width, bars (with numbers) are illegible.</summary>
    public const int MinimumBarWidthPx = 110;

    public static double FillFraction(double bytesPerSecond)
    {
        if (bytesPerSecond <= 0) return 0;
        return Math.Min(1.0, bytesPerSecond / MaxBytesPerSecond);
    }

    public static TrayBarData Build(double downloadBytesPerSecond, double uploadBytesPerSecond,
        int availableWidthPx, GraphColours colours)
    {
        ArgumentNullException.ThrowIfNull(colours);
        return new TrayBarData(
            Mode: availableWidthPx < MinimumBarWidthPx ? TrayMode.Pills : TrayMode.Bars,
            DownloadFill: FillFraction(downloadBytesPerSecond),
            UploadFill: FillFraction(uploadBytesPerSecond),
            DownloadLabel: FormatTrayRate(downloadBytesPerSecond),
            UploadLabel: FormatTrayRate(uploadBytesPerSecond),
            DownloadColour: colours.Download,
            UploadColour: colours.Upload);
    }

    /// <summary>Compact number drawn beside a bar: 512, 1.0K, 62.5M, 1.0G.</summary>
    public static string FormatTrayRate(double bytesPerSecond)
    {
        if (bytesPerSecond <= 0) return "0";
        if (bytesPerSecond < 1_000) return $"{(long)bytesPerSecond}";
        if (bytesPerSecond < 1_000_000)
        {
            var k = bytesPerSecond / 1_000;
            return k >= 10 && k % 1 == 0 ? $"{k:0}K" : $"{k:0.0}K";
        }
        if (bytesPerSecond < 1_000_000_000) return $"{bytesPerSecond / 1_000_000:0.0}M";
        return $"{bytesPerSecond / 1_000_000_000:0.0}G";
    }
}
