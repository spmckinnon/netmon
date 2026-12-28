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

    /// <summary>Chart-area colour for the theme (dark #121212, light #FFFFFF).</summary>
    public static Color ChartBackgroundColor(ThemeMode theme)
        => theme == ThemeMode.Light ? Color.FromRgb(0xFF, 0xFF, 0xFF) : Color.FromRgb(0x12, 0x12, 0x12);

    /// <summary>Header/surface colour for the theme (dark #2A2A2A, light #FFFFFF).</summary>
    public static Color SurfaceColor(ThemeMode theme)
        => theme == ThemeMode.Light ? Color.FromRgb(0xFF, 0xFF, 0xFF) : Color.FromRgb(0x2A, 0x2A, 0x2A);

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
        // Default WPF templates (CheckBox/RadioButton/Button/TabItem/TextBox)
        // key off these SystemColors, not our brushes — drive them too, or
        // labels render dark-on-dark and tab pages white-on-dark.
        resources[System.Windows.SystemColors.WindowTextBrushKey] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(fg));
        resources[System.Windows.SystemColors.WindowBrushKey] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(chartBg));
        resources[System.Windows.SystemColors.ControlBrushKey] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(surface));
        resources[System.Windows.SystemColors.ControlTextBrushKey] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(fg));
        resources[System.Windows.SystemColors.HighlightBrushKey] = new SolidColorBrush(Color.FromRgb(0x21, 0x96, 0xF3));
        resources[System.Windows.SystemColors.HighlightTextBrushKey] = new SolidColorBrush(Colors.White);
    }
}
