using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using NetMon.Core;
using Color = System.Windows.Media.Color;
using ColorConverter = System.Windows.Media.ColorConverter;

namespace NetMon.App;

/// <summary>
/// Borderless, non-activating card shown while the tray icon is hovered
/// (issue #11). Internet rates only, no forecast line (stage 3). Shown/hidden
/// by the tray MouseMove + cursor-poll handlers in MainWindow, so hovering
/// never fires the #7 click popup; rates are refreshed on every poll while open.
/// </summary>
public partial class HoverCardWindow : Window
{
    private GraphColours _colours = GraphColours.Defaults;

    public HoverCardWindow()
    {
        InitializeComponent();
        ApplyColours();
    }

    /// <summary>Graph colours (Settings single source). Applies to both the
    /// label and the value of each row.</summary>
    public GraphColours Colours
    {
        get => _colours;
        set { _colours = value; ApplyColours(); }
    }

    public void ApplyColours()
    {
        try
        {
            var down = new SolidColorBrush((System.Windows.Media.Color)ColorConverter.ConvertFromString(_colours.Download));
            var up = new SolidColorBrush((System.Windows.Media.Color)ColorConverter.ConvertFromString(_colours.Upload));
            DownloadLabel.Foreground = down; DownloadText.Foreground = down;
            UploadLabel.Foreground = up; UploadText.Foreground = up;
        }
        catch { /* invalid hex: keep previous */ }
    }

    public void UpdateRates(double downloadBytesPerSecond, double uploadBytesPerSecond)
    {
        var data = HoverCardModel.Build(downloadBytesPerSecond, uploadBytesPerSecond);
        DownloadText.Text = RateFormatter.Format(data.DownloadBytesPerSecond);
        UploadText.Text = RateFormatter.Format(data.UploadBytesPerSecond);
    }

    /// <summary>Position above/below the tray notify area and show, if not already visible.</summary>
    public void ShowNearTray()
    {
        if (IsVisible) return;
        var workArea = SystemParameters.WorkArea;
        var bounds = new HoverCardRect(workArea.Left, workArea.Top, workArea.Right, workArea.Bottom);
        var anchor = TrayAnchor.TryGetNotifyRect() ?? new HoverCardRect(
            workArea.Right, workArea.Bottom, workArea.Right, workArea.Bottom);
        var (x, y) = HoverCardModel.Place(ActualWidth > 0 ? ActualWidth : Width,
            ActualHeight > 0 ? ActualHeight : Height, anchor, bounds);
        Left = x;
        Top = y;
        Show();
    }

    public void HideCard()
    {
        if (IsVisible) Hide();
    }
}

/// <summary>Real TrayNotifyWnd rect (same lookup as <see cref="TrayIconRenderer"/>), or null.</summary>
internal static class TrayAnchor
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    public static HoverCardRect? TryGetNotifyRect()
    {
        try
        {
            var tray = FindWindow("Shell_TrayWnd", null);
            if (tray == IntPtr.Zero) return null;
            var notify = FindWindowEx(tray, IntPtr.Zero, "TrayNotifyWnd", null);
            if (notify == IntPtr.Zero) return null;
            return GetWindowRect(notify, out var rect)
                ? new HoverCardRect(rect.Left, rect.Top, rect.Right, rect.Bottom)
                : null;
        }
        catch { return null; }
    }

    /// <summary>True while the cursor is inside TrayNotifyWnd (mouse-out test).</summary>
    public static bool ContainsCursor()
    {
        var rect = TryGetNotifyRect();
        if (rect is null) return false;
        return GetCursorPos(out var pos) && pos.X >= rect.Value.Left && pos.X < rect.Value.Right
            && pos.Y >= rect.Value.Top && pos.Y < rect.Value.Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point { public int X, Y; }

    [DllImport("user32.dll")]
    private static extern IntPtr FindWindow(string? lpClassName, string? lpWindowName);

    [DllImport("user32.dll")]
    private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr childAfter, string? lpClassName, string? lpWindowName);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out Rect rect);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out Point point);
}
