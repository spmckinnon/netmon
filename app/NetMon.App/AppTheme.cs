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

    public static void Apply(ThemeMode theme)
    {
        var resources = Application.Current.Resources;
        var (bg, fg, chartBg, muted) = theme switch
        {
            ThemeMode.Light => ("#F5F5F5", "#1E1E1E", "#FFFFFF", "#666666"),
            _ => ("#1E1E1E", "#F0F0F0", "#121212", "#AAAAAA"),
        };
        resources[WindowBackgroundKey] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(bg));
        resources[ForegroundKey] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(fg));
        resources[ChartBackgroundKey] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(chartBg));
        resources[MutedForegroundKey] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(muted));
    }
}
