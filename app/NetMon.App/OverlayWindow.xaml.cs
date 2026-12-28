using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using NetMon.Core;

namespace NetMon.App;

/// <summary>
/// Floating always-on-top dual-bar overlay (issue #8). Renders the same
/// <see cref="TrayIconModel"/> data as the tray icon — Internet only,
/// download over upload, fills against the fixed 1 Gbps scale, Settings
/// graph colours — as WPF bars instead of a GDI icon. A 500 ms poll of the
/// foreground window (one GetForegroundWindow + GetWindowRect) reasserts
/// HWND_TOPMOST on the <see cref="OverlayTopmostPolicy"/> schedule, so it
/// survives full-screen games/video and other overlays (e.g. NVIDIA).
/// Drag to move; toggle in Settings (persisted, default on).
/// </summary>
public partial class OverlayWindow : Window
{
    private const int TrackWidthPx = 170; // must match the XAML track Border width
    private const int PollIntervalMs = 500;

    private readonly DispatcherTimer _pollTimer = new() { Interval = TimeSpan.FromMilliseconds(PollIntervalMs) };
    private DateTimeOffset? _lastReassert;
    private IntPtr _lastForeground;
    private bool _lastFullscreen;

    public OverlayWindow()
    {
        InitializeComponent();
        // Park at the top-right of the primary working area; Topmost is
        // (re)asserted by the poll, not just the initial Window.Topmost.
        try
        {
            var primary = System.Windows.Forms.Screen.PrimaryScreen;
            if (primary is not null)
            {
                var area = primary.WorkingArea;
                Left = Math.Max(area.Left, area.Right - Width - 8);
                Top = Math.Max(area.Top, area.Top + 8);
            }
        }
        catch { /* no screen info: default placement, still topmost */ }

        Loaded += (_, _) => { ReassertTopmost(); _pollTimer.Start(); };
        _pollTimer.Tick += (_, _) => PollForeground();
        Closed += (_, _) => _pollTimer.Stop();
    }

    /// <summary>Draw one frame from Internet rates + current Settings colours.</summary>
    public void UpdateRates(double downloadBytesPerSecond, double uploadBytesPerSecond, GraphColours colours)
    {
        // Width 320 forces Bars mode in the model; the overlay always shows bars.
        var data = TrayIconModel.Build(downloadBytesPerSecond, uploadBytesPerSecond,
            availableWidthPx: 320, colours);
        DownloadFill.Width = Math.Max(0, TrackWidthPx * data.DownloadFill);
        DownloadFill.Background = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(data.DownloadColour)!);
        DownloadLabel.Text = $"↓ {data.DownloadLabel}";
        UploadFill.Width = Math.Max(0, TrackWidthPx * data.UploadFill);
        UploadFill.Background = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(data.UploadColour)!);
        UploadLabel.Text = $"↑ {data.UploadLabel}";
    }

    private void PollForeground()
    {
        var foreground = GetForegroundWindow();
        var fullscreen = false;
        if (foreground != IntPtr.Zero && GetWindowRect(foreground, out var rect))
        {
            try
            {
                var bounds = System.Windows.Forms.Screen.FromHandle(foreground).Bounds;
                fullscreen = OverlayTopmostPolicy.IsFullscreenWindow(
                    rect.Left, rect.Top, rect.Right, rect.Bottom,
                    bounds.Left, bounds.Top, bounds.Right, bounds.Bottom);
            }
            catch { /* handle gone: treat as windowed, still reassert on change */ }
        }

        if (OverlayTopmostPolicy.ShouldReassert(DateTimeOffset.UtcNow, _lastReassert,
                foregroundChanged: foreground != _lastForeground,
                fullscreenStateChanged: fullscreen != _lastFullscreen))
        {
            ReassertTopmost();
        }
        _lastForeground = foreground;
        _lastFullscreen = fullscreen;
    }

    private void ReassertTopmost()
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (handle != IntPtr.Zero)
            SetWindowPos(handle, HwndTopmost, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate);
        _lastReassert = DateTimeOffset.UtcNow;
    }

    private void Border_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.ButtonState == System.Windows.Input.MouseButtonState.Pressed)
            DragMove();
    }

    protected override void OnClosing(CancelEventArgs e) => _pollTimer.Stop();

    private static readonly IntPtr HwndTopmost = new(-1);
    private const uint SwpNoMove = 0x0002, SwpNoSize = 0x0001, SwpNoActivate = 0x0010;

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out Rect rect);
    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter,
        int x, int y, int cx, int cy, uint uFlags);
}
