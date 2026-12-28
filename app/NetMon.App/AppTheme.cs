using System.Windows;
using System.Windows.Media;
using NetMon.Core;
using Application = System.Windows.Application;
using Color = System.Windows.Media.Color;
using ColorConverter = System.Windows.Media.ColorConverter;

namespace NetMon.App;

/// <summary>Dark (default) / classic light. Applied app-wide via DynamicResource
/// brushes so every window and the chart pick the theme up immediately.</summary>
public static class AppTheme
{
    public const string WindowBackgroundKey = "NetMon.WindowBackground";
    public const string ForegroundKey = "NetMon.Foreground";
    public const string ChartBackgroundKey = "NetMon.ChartBackground";
    public const string MutedForegroundKey = "NetMon.MutedForeground";
    public const string SurfaceKey = "NetMon.Surface";
    public const string BorderKey = "NetMon.Border";

    public static void Apply(ThemeMode theme)
    {
        var resources = Application.Current.Resources;
        var (bg, fg, chartBg, muted, surface, border) = theme switch
        {
            ThemeMode.Light => ("#F5F5F5", "#1E1E1E", "#FFFFFF", "#666666", "#FFFFFF", "#CCCCCC"),
            _ => ("#1E1E1E", "#FFFFFF", "#121212", "#D2D2D2", "#2A2A2A", "#444444"),
        };
        resources[WindowBackgroundKey] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(bg));
        resources[ForegroundKey] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(fg));
        resources[ChartBackgroundKey] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(chartBg));
        resources[MutedForegroundKey] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(muted));
        resources[SurfaceKey] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(surface));
        resources[BorderKey] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(border));
    }
}
