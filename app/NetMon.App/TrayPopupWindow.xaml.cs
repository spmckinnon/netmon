using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using NetMon.Core;
using Brushes = System.Windows.Media.Brushes;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Point = System.Windows.Point;

namespace NetMon.App;

/// <summary>
/// Issue #7: pure last-5-minutes graph popup (60 x 5s Internet buckets, download
/// and upload overlaid on one shared scale via <see cref="LiveChart"/>), with a
/// legend of current rates in the Settings colours. No menu, no numbers grid.
/// Click-away closes it (<see cref="Deactivated"/>); double-click on the tray
/// icon opens the main window instead (handled by MainWindow).
///
/// Drag the title bar to move, drag any corner to resize; both are persisted
/// as <see cref="PopupBounds"/> on a debounce and on close, and restored on
/// next open. Transparency is <see cref="Window.Opacity"/> from the
/// <c>PopupOpacity</c> setting (Settings slider, persisted).
/// </summary>
public partial class TrayPopupWindow : Window
{
    private const int SaveDebounceMs = 300;

    private readonly SettingsStore _store;
    private readonly DispatcherTimer _saveTimer = new() { Interval = TimeSpan.FromMilliseconds(SaveDebounceMs) };
    private bool _closing;
    private DateTime _openedAt = DateTime.UtcNow;

    private bool _moving;
    private Point _moveStartCursor;
    private double _moveStartLeft;
    private double _moveStartTop;

    private string? _resizeCorner;
    private PopupBounds _resizeStart = new(0, 0, 0, 0);
    private Point _resizeStartCursor;

    public TrayPopupWindow(SettingsStore store)
    {
        _store = store;
        InitializeComponent();
        TrayChart.MaxPoints = TrafficService.MaxTrayBuckets;
        Opacity = _store.PopupOpacity;
        _store.PopupOpacityChanged += OnOpacityChanged;

        _saveTimer.Tick += (_, _) => { _saveTimer.Stop(); SaveBounds(); };
        LocationChanged += (_, _) => QueueSave();
        SizeChanged += (_, _) => QueueSave();

        RestoreOrDefaultPlacement();
        _openedAt = DateTime.UtcNow;

        // Deactivated fires again while the window is already closing (e.g. the
        // second click of a double-click) — Close() twice throws
        // InvalidOperationException, so only close once.
        Deactivated += (_, _) =>
        {
            // Ignore the activation bounce right after Show()/Focus() (the
            // tray's own mouse-up can re-activate TrayNotifyWnd a few ms
            // later) — without this the popup flashes open and shuts.
            if (DateTime.UtcNow - _openedAt < TimeSpan.FromMilliseconds(150)) return;
            TryClose();
        };
        Closed += (_, _) => { _saveTimer.Stop(); _store.PopupOpacityChanged -= OnOpacityChanged; };
    }

    private void OnOpacityChanged(double opacity) => Dispatcher.Invoke(() => Opacity = opacity);

    // A _closing flag alone isn't enough: Close() can be entered from outside
    // (MainWindow.CloseTrayPopup on double-click), and Deactivated then fires
    // *during* that close, so the handler would call Close() on a window
    // already in its closing state. The flag covers the handler re-firing;
    // the catch covers the external-Close case.
    private void TryClose()
    {
        if (_closing) return;
        _closing = true;
        try { Close(); }
        catch (InvalidOperationException) { /* already closing — nothing left to do */ }
    }

    /// <summary>Apply Settings colours to the chart and legend, then redraw.</summary>
    public void ApplyColours(GraphColours colours, IReadOnlyList<BucketPoint> buckets)
    {
        TrayChart.Colours = colours;
        TrayChart.Draw(buckets);
        TrySet(DownloadLegend, colours.Download);
        TrySet(UploadLegend, colours.Upload);
    }

    /// <summary>Refresh the legend with the current Internet rates (every poll).</summary>
    public void UpdateRates(TrafficRates rates)
    {
        DownloadLegend.Text = $"▼ Download: {RateFormatter.Format(rates.InternetDownloadBytesPerSecond)}";
        UploadLegend.Text = $"▲ Upload: {RateFormatter.Format(rates.InternetUploadBytesPerSecond)}";
    }

    private void RestoreOrDefaultPlacement()
    {
        var saved = _store.Current.PopupBounds;
        if (saved is not null && saved.Width >= PopupGeometry.MinWidth && saved.Height >= PopupGeometry.MinHeight)
        {
            try
            {
                var screens = System.Windows.Forms.Screen.AllScreens
                    .Select(s => ((double)s.Bounds.Left, (double)s.Bounds.Top, (double)s.Bounds.Right, (double)s.Bounds.Bottom)).ToList();
                if (PopupGeometry.IsVisibleOnAnyScreen(saved, screens))
                {
                    Left = saved.Left; Top = saved.Top;
                    Width = PopupGeometry.ClampWidth(saved.Width);
                    Height = PopupGeometry.ClampHeight(saved.Height);
                    return;
                }
            }
            catch { /* fall through to default placement */ }
        }
        // Default: above the taskbar, bottom-right of the primary working area.
        try
        {
            var wa = System.Windows.Forms.Screen.PrimaryScreen.WorkingArea;
            Left = Math.Max(wa.Left, wa.Right - Width - 8);
            Top = Math.Max(wa.Top, wa.Bottom - Height - 8);
        }
        catch { /* no screen info: default placement */ }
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
        _store.PopupBounds = new PopupBounds(Left, Top, Width, Height);
    }

    // Manual drag instead of DragMove(): capture the mouse and move by
    // cursor delta, same pattern as the corner resize.
    private void DragBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState != MouseButtonState.Pressed || sender is not Border bar) return;
        _moving = true;
        _moveStartCursor = CursorPositionDip();
        _moveStartLeft = Left;
        _moveStartTop = Top;
        bar.CaptureMouse();
        e.Handled = true;
    }

    private void DragBar_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_moving || Mouse.LeftButton != MouseButtonState.Pressed) return;
        var current = CursorPositionDip();
        Left = _moveStartLeft + (current.X - _moveStartCursor.X);
        Top = _moveStartTop + (current.Y - _moveStartCursor.Y);
        e.Handled = true;
    }

    private void DragBar_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_moving) return;
        _moving = false;
        (sender as Border)?.ReleaseMouseCapture();
        SaveBounds();
        e.Handled = true;
    }

    private void CornerHandle_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState != MouseButtonState.Pressed || sender is not Border handle) return;
        _resizeCorner = handle.Tag as string;
        _resizeStart = new PopupBounds(Left, Top, Width, Height);
        _resizeStartCursor = CursorPositionDip();
        handle.CaptureMouse();
        e.Handled = true;
    }

    private void CornerHandle_MouseMove(object sender, MouseEventArgs e)
    {
        if (_resizeCorner is null || Mouse.LeftButton != MouseButtonState.Pressed) return;
        var current = CursorPositionDip();
        var resized = PopupGeometry.ResizeCorner(_resizeStart, _resizeCorner,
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
    // delta stays correct even when the window itself moves (NW/SW corners).
    private Point CursorPositionDip()
    {
        GetCursorPos(out var p);
        var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(this).DpiScaleX;
        return new Point(p.X / dpi, p.Y / dpi);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        _saveTimer.Stop();
        SaveBounds();
        base.OnClosing(e);
    }

    private static void TrySet(TextBlock block, string hex)
    {
        try { block.Foreground = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex)); }
        catch { /* invalid hex: keep XAML defaults */ }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PointNative { public int X, Y; }

    [DllImport("user32.dll")] private static extern bool GetCursorPos(out PointNative point);
}
