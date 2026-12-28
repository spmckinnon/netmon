using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using NetMon.Core;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Point = System.Windows.Point;

namespace NetMon.App;

/// <summary>
/// Floating always-on-top dual-bar overlay. Renders the same
/// <see cref="TrayIconModel"/> data as the tray icon — Internet only,
/// download over upload, fills against the fixed 1 Gbps scale, Settings
/// graph colours — as WPF bars instead of a GDI icon. A 500 ms poll of the
/// foreground window (one GetForegroundWindow + GetWindowRect) reasserts
/// HWND_TOPMOST on the <see cref="OverlayTopmostPolicy"/> schedule, so it
/// survives full-screen games/video and other overlays (e.g. NVIDIA).
///
/// Transparency comes from <see cref="Window.Opacity"/> (Settings slider,
/// persisted). Drag the body to move, drag any corner to resize; both are
/// persisted as <see cref="OverlayBounds"/> on a debounce and on close.
/// </summary>
public partial class OverlayWindow : Window
{
    private const int PollIntervalMs = 500;
    private const int SaveDebounceMs = 300;

    private readonly SettingsStore _store;
    private readonly DispatcherTimer _pollTimer = new() { Interval = TimeSpan.FromMilliseconds(PollIntervalMs) };
    private readonly DispatcherTimer _saveTimer = new() { Interval = TimeSpan.FromMilliseconds(SaveDebounceMs) };
    private DateTimeOffset? _lastReassert;
    private IntPtr _lastForeground;
    private bool _lastFullscreen;

    private double _downloadFillFraction;
    private double _uploadFillFraction;

    private string? _resizeCorner;
    private OverlayBounds _resizeStart = new(0, 0, 0, 0);
    private Point _resizeStartCursor;

    public OverlayWindow(SettingsStore store)
    {
        _store = store;
        InitializeComponent();
        Opacity = _store.OverlayOpacity;
        _store.OverlayOpacityChanged += OnOpacityChanged;

        DownloadTrack.SizeChanged += (_, _) => ApplyFills();
        UploadTrack.SizeChanged += (_, _) => ApplyFills();
        _saveTimer.Tick += (_, _) => { _saveTimer.Stop(); SaveBounds(); };
        LocationChanged += (_, _) => QueueSave();
        SizeChanged += (_, _) => QueueSave();

        RestoreOrDefaultPlacement();

        Loaded += (_, _) => { ReassertTopmost(); _pollTimer.Start(); };
        _pollTimer.Tick += (_, _) => PollForeground();
        Closed += (_, _) => { _pollTimer.Stop(); _saveTimer.Stop(); _store.OverlayOpacityChanged -= OnOpacityChanged; };
    }

    private void OnOpacityChanged(double opacity) => Dispatcher.Invoke(() => Opacity = opacity);

    /// <summary>Draw one frame from Internet rates + current Settings colours.</summary>
    public void UpdateRates(double downloadBytesPerSecond, double uploadBytesPerSecond, GraphColours colours)
    {
        // Width 320 forces Bars mode in the model; the overlay always shows bars.
        var data = TrayIconModel.Build(downloadBytesPerSecond, uploadBytesPerSecond,
            availableWidthPx: 320, colours);
        _downloadFillFraction = data.DownloadFill;
        _uploadFillFraction = data.UploadFill;
        DownloadFill.Background = BrushFor(data.DownloadColour);
        DownloadLabel.Text = $"↓ {data.DownloadLabel}";
        UploadFill.Background = BrushFor(data.UploadColour);
        UploadLabel.Text = $"↑ {data.UploadLabel}";
        ApplyFills();
    }

    // Fill widths track the *actual* track width, so a corner resize
    // stretches the fills with the window instead of leaving a fixed 170px bar.
    private void ApplyFills()
    {
        if (DownloadTrack.ActualWidth > 0)
            DownloadFill.Width = Math.Max(0, DownloadTrack.ActualWidth * _downloadFillFraction);
        if (UploadTrack.ActualWidth > 0)
            UploadFill.Width = Math.Max(0, UploadTrack.ActualWidth * _uploadFillFraction);
    }

    private static Brush BrushFor(string hex)
    {
        try { return new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex)!); }
        catch { return Brushes.Gray; }
    }

    private void RestoreOrDefaultPlacement()
    {
        var saved = _store.Current.OverlayBounds;
        if (saved is not null && saved.Width >= OverlayGeometry.MinWidth && saved.Height >= OverlayGeometry.MinHeight)
        {
            try
            {
                var screens = System.Windows.Forms.Screen.AllScreens
                    .Select(s => ((double)s.Bounds.Left, (double)s.Bounds.Top, (double)s.Bounds.Right, (double)s.Bounds.Bottom)).ToList();
                if (OverlayGeometry.IsVisibleOnAnyScreen(saved, screens))
                {
                    Left = saved.Left; Top = saved.Top;
                    Width = OverlayGeometry.ClampWidth(saved.Width);
                    Height = OverlayGeometry.ClampHeight(saved.Height);
                    return;
                }
            }
            catch { /* fall through to default placement */ }
        }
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
    }

    private void QueueSave()
    {
        if (!IsVisible) return; // don't save pre-show / restore churn
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private void SaveBounds()
    {
        if (!IsVisible) return;
        _store.OverlayBounds = new OverlayBounds(Left, Top, Width, Height);
    }

    private void Border_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
            DragMove(); // LocationChanged debounces the save; Closing saves too
    }

    private void CornerHandle_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState != MouseButtonState.Pressed || sender is not Border handle) return;
        _resizeCorner = handle.Tag as string;
        _resizeStart = new OverlayBounds(Left, Top, Width, Height);
        _resizeStartCursor = CursorPositionDip();
        handle.CaptureMouse();
        e.Handled = true;
    }

    private void CornerHandle_MouseMove(object sender, MouseEventArgs e)
    {
        if (_resizeCorner is null || Mouse.LeftButton != MouseButtonState.Pressed) return;
        var current = CursorPositionDip();
        var resized = OverlayGeometry.ResizeCorner(_resizeStart, _resizeCorner,
            current.X - _resizeStartCursor.X, current.Y - _resizeStartCursor.Y);
        Left = resized.Left; Top = resized.Top;
        Width = resized.Width; Height = resized.Height;
        e.Handled = true;
    }

    private void CornerHandle_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_resizeCorner is null) return;
        _resizeCorner = null;
        (sender as Border)?.ReleaseMouseCapture();
        SaveBounds();
        e.Handled = true;
    }

    // Cursor position in WPF DIP, relative to the window's own DPI, so the
    // resize delta stays correct even when the window itself moves (NW/SW).
    private Point CursorPositionDip()
    {
        GetCursorPos(out var p);
        var dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        return new Point(p.X / dpi, p.Y / dpi);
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

    protected override void OnClosing(CancelEventArgs e)
    {
        _pollTimer.Stop();
        SaveBounds();
        base.OnClosing(e);
    }

    private static readonly IntPtr HwndTopmost = new(-1);
    private const uint SwpNoMove = 0x0002, SwpNoSize = 0x0001, SwpNoActivate = 0x0010;

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct PointNative { public int X, Y; }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out Rect rect);
    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter,
        int x, int y, int cx, int cy, uint uFlags);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out PointNative point);
}
