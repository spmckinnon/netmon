using System.Windows;
using System.Windows.Media;
using NetMon.Core;

namespace NetMon.App;

/// <summary>
/// Issue #7: pure last-5-minutes graph popup (60 x 5s Internet buckets, download
/// and upload overlaid on one shared scale via <see cref="LiveChart"/>), with a
/// legend of current rates in the Settings colours. No menu, no numbers grid.
/// Click-away closes it (<see cref="Deactivated"/>); double-click on the tray
/// icon opens the main window instead (handled by MainWindow).
/// </summary>
public partial class TrayPopupWindow : Window
{
    private bool _closing;

    public TrayPopupWindow()
    {
        InitializeComponent();
        TrayChart.MaxPoints = TrafficService.MaxTrayBuckets;
        // Deactivated fires again while the window is already closing (e.g. the
        // second click of a double-click) — Close() twice throws
        // InvalidOperationException, so only close once.
        Deactivated += (_, _) => TryClose();
    }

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

    private static void TrySet(System.Windows.Controls.TextBlock block, string hex)
    {
        try { block.Foreground = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex)); }
        catch { /* invalid hex: keep XAML defaults */ }
    }
}
