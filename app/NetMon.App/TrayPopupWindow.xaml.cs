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
/// Issue #7: pure last-10-minutes graph popup (120 x 5s Internet buckets, download
/// and upload overlaid on one shared scale via <see cref="LiveChart"/>), with a
/// legend of current rates in the Settings colours. No menu, no numbers grid.
/// It stays open until the tray icon is clicked again (MainWindow toggles it);
/// losing focus does not close it. Double-click on the tray icon opens the
/// main window instead (handled by MainWindow).
///
/// Drag anywhere in the window to move, drag any corner or edge to resize;
/// both are persisted as <see cref="PopupBounds"/> on a debounce and on close, and
/// restored on next open. Transparency is background-only: the panel chrome
/// (window, header, footer) and chart area get <c>PopupOpacity</c> alpha
/// (Settings slider, persisted) while text and chart lines stay fully opaque,
/// so the desktop shows through without washing the content out.
/// </summary>
public partial class TrayPopupWindow : Window
{
    private const int SaveDebounceMs = 300;

    private readonly SettingsStore _store;
    private readonly DispatcherTimer _saveTimer = new() { Interval = TimeSpan.FromMilliseconds(SaveDebounceMs) };

    private bool _moving;
    private Point _moveStartCursor;
    private double _moveStartLeft;
    private double _moveStartTop;

    private string? _resizeGrip;
    private PopupBounds _resizeStart = new(0, 0, 0, 0);
    private Point _resizeStartCursor;

    public TrayPopupWindow(SettingsStore store)
    {
        _store = store;
        InitializeComponent();
        TrayChart.MaxPoints = TrafficService.MaxTrayBuckets;
        TrayChart.BucketSeconds = 5;
        TrayChart.ShowMinuteMarkers = true;
        TrayChart.AnchorRight = true;
        TrayChart.Units = _store.Units;
        ApplyTransparency(_store.PopupOpacity);
        _store.PopupOpacityChanged += OnOpacityChanged;
        _store.ThemeChanged += OnThemeChanged;

        _saveTimer.Tick += (_, _) => { _saveTimer.Stop(); SaveBounds(); };
        // ClipToBorderEffect is .NET 9+; keep the children (header, chart,
        // footer) inside the rounded corners with a matching clip instead.
        PopupBorder.SizeChanged += (_, _) => PopupBorder.Clip =
            new RectangleGeometry(new Rect(0, 0, PopupBorder.ActualWidth, PopupBorder.ActualHeight), 8, 8);
        LocationChanged += (_, _) => QueueSave();
        SizeChanged += (_, _) => QueueSave();

        RestoreOrDefaultPlacement();

        Closed += (_, _) => { _saveTimer.Stop(); _store.PopupOpacityChanged -= OnOpacityChanged; _store.ThemeChanged -= OnThemeChanged; };
    }

    private void OnOpacityChanged(double opacity) => Dispatcher.Invoke(() => ApplyTransparency(opacity));

    /// <summary>Re-apply the current setting (called on the poll tick while
    /// visible, so a slider change is picked up even if the event was missed).
    /// Skips the brush rebuild when nothing changed — the poll tick hits this
    /// once a second while the popup is open.</summary>
    public void RefreshTransparency()
    {
        var opacity = _store.PopupOpacity;
        var theme = _store.Current.Theme;
        if (opacity == _appliedOpacity && theme == _appliedTheme) return;
        ApplyTransparency(opacity);
    }

    private double _appliedOpacity = double.NaN;
    private ThemeMode _appliedTheme = (ThemeMode)(-1);

    private void OnThemeChanged(ThemeMode _) => Dispatcher.Invoke(() => ApplyTransparency(_store.PopupOpacity));

    /// <summary>Panel chrome alpha only (Window.Opacity would fade the text and
    /// lines too); the chart area is transparent so the window background
    /// shows through it.</summary>
    private void ApplyTransparency(double opacity)
    {
        Opacity = 1.0;
        var theme = _store.Current.Theme;
        _appliedOpacity = opacity;
        _appliedTheme = theme;
        PopupBorder.Background = Translucent(AppTheme.ChartBackgroundColor(theme), opacity);
        HeaderBorder.Background = Translucent(AppTheme.SurfaceColor(theme), opacity);
        FooterBorder.Background = Translucent(AppTheme.ChartBackgroundColor(theme), opacity);
        TrayChart.Background = Brushes.Transparent;
    }

    private static SolidColorBrush Translucent(System.Windows.Media.Color baseColour, double opacity)
        => new(System.Windows.Media.Color.FromArgb((byte)Math.Round(Math.Clamp(opacity, 0.15, 1.0) * 255), baseColour.R, baseColour.G, baseColour.B));

    /// <summary>Apply rate units to the chart scale (redraws last buckets).</summary>
    public void ApplyUnits(DisplayUnits units) => TrayChart.Units = units;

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
        DownloadLegend.Text = $"▼ Download: {RateFormatter.Format(rates.InternetDownloadBytesPerSecond, _store.Units)}";
        UploadLegend.Text = $"▲ Upload: {RateFormatter.Format(rates.InternetUploadBytesPerSecond, _store.Units)}";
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
    // cursor delta, same pattern as the corner resize. Anywhere in the
    // window (chart, legend, header) starts a move; the corner/edge grips
    // set e.Handled on their own down, so they resize instead.
    private void Body_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState != MouseButtonState.Pressed || _resizeGrip is not null) return;
        _moving = true;
        _moveStartCursor = CursorPositionDip();
        _moveStartLeft = Left;
        _moveStartTop = Top;
        RootGrid.CaptureMouse();
        e.Handled = true;
    }

    private void Body_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_moving || Mouse.LeftButton != MouseButtonState.Pressed) return;
        var current = CursorPositionDip();
        Left = _moveStartLeft + (current.X - _moveStartCursor.X);
        Top = _moveStartTop + (current.Y - _moveStartCursor.Y);
        e.Handled = true;
    }

    private void Body_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_moving) return;
        _moving = false;
        RootGrid.ReleaseMouseCapture();
        SaveBounds();
        e.Handled = true;
    }

    private void ResizeHandle_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState != MouseButtonState.Pressed || sender is not Border handle) return;
        _resizeGrip = handle.Tag as string;
        _resizeStart = new PopupBounds(Left, Top, Width, Height);
        _resizeStartCursor = CursorPositionDip();
        handle.CaptureMouse();
        e.Handled = true;
    }

    private void ResizeHandle_MouseMove(object sender, MouseEventArgs e)
    {
        if (_resizeGrip is null || Mouse.LeftButton != MouseButtonState.Pressed) return;
        var current = CursorPositionDip();
        var resized = PopupGeometry.ResizeCorner(_resizeStart, _resizeGrip,
            current.X - _resizeStartCursor.X, current.Y - _resizeStartCursor.Y);
        Left = resized.Left; Top = resized.Top;
        Width = resized.Width; Height = resized.Height;
        e.Handled = true;
    }

    private void ResizeHandle_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_resizeGrip is null) return;
        _resizeGrip = null;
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
