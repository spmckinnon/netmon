using System.Windows;
using System.Windows.Media;
using System.Windows.Shapes;
using NetMon.Core;
using Point = System.Windows.Point;

namespace NetMon.App;

/// <summary>
/// Self-drawn main graph: download and upload overlaid on ONE shared auto
/// scale. Drawn only when a 4-second bucket flushes (30 points / 120s).
/// Download first with fill, upload on top (spec / ADR 0002).
/// </summary>
public partial class LiveChart : System.Windows.Controls.UserControl
{
    public LiveChart()
    {
        InitializeComponent();
        // Redraw on resize so a resized popup (or window) stretches the
        // graph instead of leaving a stale-size drawing.
        SizeChanged += (_, _) =>
        {
            if (_lastBuckets is { Count: > 0 } && ChartCanvas.RenderSize.Width > 0)
                Draw(_lastBuckets);
        };
    }

    private IReadOnlyList<BucketPoint>? _lastBuckets;
    private GraphColours _colours = GraphColours.Defaults;

    /// <summary>Graph colours (Settings single source). Applies immediately,
    /// redrawing the last buckets so a Settings change shows without a flush.</summary>
    public GraphColours Colours
    {
        get => _colours;
        set
        {
            _colours = value;
            ApplyColours();
            if (_lastBuckets is { Count: > 0 } && ChartCanvas.RenderSize.Width > 0)
                Draw(_lastBuckets);
        }
    }

    /// <summary>Window width in points (main: 30 = 4s buckets; tray popup: 60 = 5s buckets).
    /// Missing history is reserved on the right so the window stays this wide.</summary>
    public int MaxPoints { get; set; } = TrafficService.MaxBuckets;

    public void Draw(IReadOnlyList<BucketPoint> buckets)
    {
        _lastBuckets = buckets;
        ApplyColours();
        DownloadFill.Points.Clear();
        DownloadLine.Points.Clear();
        UploadLine.Points.Clear();

        var plot = ChartCanvas.RenderSize;
        if (plot.Width <= 0 || plot.Height <= 0 || buckets.Count == 0)
        {
            ScaleLabel.Text = "No data yet";
            return;
        }

        var max = buckets.Max(b => Math.Max(b.DownloadBytesPerSecond, b.UploadBytesPerSecond));
        if (max <= 0) max = 1;
        var scaleMax = max * 1.1; // headroom
        ScaleLabel.Text = $"Scale: {FormatRate(scaleMax)}";

        // Reserve right slots for missing history so the window stays 30-wide:
        // x is anchored to the right edge (latest bucket at the right).
        var slotWidth = plot.Width / MaxPoints;
        double Y(double value) => plot.Height - (value / scaleMax) * plot.Height;
        double X(int index) => plot.Width - (MaxPoints - index) * slotWidth + slotWidth / 2;

        for (var i = 0; i < buckets.Count; i++)
        {
            var x = X(i);
            DownloadLine.Points.Add(new Point(x, Y(buckets[i].DownloadBytesPerSecond)));
            UploadLine.Points.Add(new Point(x, Y(buckets[i].UploadBytesPerSecond)));
            DownloadFill.Points.Add(new Point(x, Y(buckets[i].DownloadBytesPerSecond)));
        }
        // Close the download fill along the baseline.
        DownloadFill.Points.Add(new Point(X(buckets.Count - 1), plot.Height));
        DownloadFill.Points.Add(new Point(X(0), plot.Height));
    }

    private void ApplyColours()
    {
        try
        {
            DownloadLine.Stroke = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(Colours.Download));
            UploadLine.Stroke = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(Colours.Upload));
            var fillHex = Colours.Download.Length == 7 ? Colours.Download + "33" : Colours.Download;
            DownloadFill.Fill = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(fillHex));
        }
        catch { /* invalid hex: keep XAML defaults */ }
    }

    internal static string FormatRate(double bytesPerSecond) => RateFormatter.Format(bytesPerSecond);
}
