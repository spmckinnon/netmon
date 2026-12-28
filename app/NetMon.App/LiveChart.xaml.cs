using System.Windows;
using System.Windows.Media;
using System.Windows.Shapes;
using NetMon.Core;
using Point = System.Windows.Point;

namespace NetMon.App;

/// <summary>
/// Self-drawn main graph: download and upload overlaid on ONE shared auto
/// scale. Drawn only when a 4-second bucket flushes (300 points / 20 minutes).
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
            if (ChartCanvas.RenderSize.Width > 0)
                Draw(_lastBuckets ?? Array.Empty<BucketPoint>());
        };
    }

    private IReadOnlyList<BucketPoint>? _lastBuckets;
    private GraphColours _colours = GraphColours.Defaults;
    private DisplayUnits _units = DisplayUnits.Megabits;

    /// <summary>Rate units for the scale label (Settings single source). Redraws
    /// the last buckets so a Settings change shows without a flush.</summary>
    public DisplayUnits Units
    {
        get => _units;
        set
        {
            _units = value;
            if (_lastBuckets is { Count: > 0 } && ChartCanvas.RenderSize.Width > 0)
                Draw(_lastBuckets);
        }
    }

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

    /// <summary>Seconds per bucket (main 4, tray popup 5). Drives minute markers.</summary>
    public int BucketSeconds { get; set; } = 4;

    /// <summary>Pin the latest bucket to the right edge and grow history leftwards
    /// (tray popup). Default: left-anchored, growing rightwards.</summary>
    public bool AnchorRight { get; set; }

    private bool _showMinuteMarkers;

    /// <summary>Very subtle dotted vertical lines at each minute boundary
    /// (tray popup only). Redraws so toggling shows without a flush.</summary>
    public bool ShowMinuteMarkers
    {
        get => _showMinuteMarkers;
        set
        {
            if (_showMinuteMarkers == value) return;
            _showMinuteMarkers = value;
            if (ChartCanvas.RenderSize.Width > 0)
                Draw(_lastBuckets ?? Array.Empty<BucketPoint>());
        }
    }

    public void Draw(IReadOnlyList<BucketPoint> buckets)
    {
        _lastBuckets = buckets;
        ApplyColours();
        DownloadFill.Points.Clear();
        UploadFill.Points.Clear();
        DownloadLine.Points.Clear();
        UploadLine.Points.Clear();

        var plot = ChartCanvas.RenderSize;
        if (plot.Width <= 0 || plot.Height <= 0)
        {
            ScaleLabel.Text = "No data yet";
            return;
        }

        DrawMinuteMarkers(plot);

        if (buckets.Count == 0)
        {
            ScaleLabel.Text = "No data yet";
            return;
        }

        var max = buckets.Max(b => Math.Max(b.DownloadBytesPerSecond, b.UploadBytesPerSecond));
        if (max <= 0) max = 1;
        var scaleMax = max * 1.1; // headroom
        ScaleLabel.Text = $"Scale: {FormatRate(scaleMax)}";

        var slotWidth = plot.Width / MaxPoints;
        double Y(double value) => plot.Height - (value / scaleMax) * plot.Height;
        // AnchorRight (popup): latest bucket in the rightmost slot, history
        // extends left as buckets arrive. Otherwise left-anchored.
        double X(int index) => AnchorRight
            ? plot.Width - (buckets.Count - 1 - index) * slotWidth + slotWidth / 2
            : plot.Width - (MaxPoints - index) * slotWidth + slotWidth / 2;

        for (var i = 0; i < buckets.Count; i++)
        {
            var x = X(i);
            DownloadLine.Points.Add(new Point(x, Y(buckets[i].DownloadBytesPerSecond)));
            UploadLine.Points.Add(new Point(x, Y(buckets[i].UploadBytesPerSecond)));
            DownloadFill.Points.Add(new Point(x, Y(buckets[i].DownloadBytesPerSecond)));
            UploadFill.Points.Add(new Point(x, Y(buckets[i].UploadBytesPerSecond)));
        }
        // Close both fills along the baseline.
        DownloadFill.Points.Add(new Point(X(buckets.Count - 1), plot.Height));
        DownloadFill.Points.Add(new Point(X(0), plot.Height));
        UploadFill.Points.Add(new Point(X(buckets.Count - 1), plot.Height));
        UploadFill.Points.Add(new Point(X(0), plot.Height));
    }

    /// <summary>Dotted lines at each minute boundary, anchored to the right
    /// edge (now) and stepping back by 60/BucketSeconds slots. The outer
    /// edge itself is the plot border, so only minutes 1..(window-1) are drawn.</summary>
    private void DrawMinuteMarkers(System.Windows.Size plot)
    {
        GridCanvas.Children.Clear();
        if (!_showMinuteMarkers) return;
        GridCanvas.Width = plot.Width;
        GridCanvas.Height = plot.Height;
        var slotWidth = plot.Width / MaxPoints;
        var slotsPerMinute = 60 / BucketSeconds;
        for (var minutes = 1; minutes < MaxPoints / slotsPerMinute; minutes++)
        {
            var x = plot.Width - minutes * slotsPerMinute * slotWidth;
            if (x <= 0 || x >= plot.Width) continue;
            GridCanvas.Children.Add(new Line
            {
                X1 = x, X2 = x, Y1 = 0, Y2 = plot.Height,
                Stroke = new SolidColorBrush(System.Windows.Media.Color.FromArgb(28, 255, 255, 255)),
                StrokeThickness = 1,
                StrokeDashArray = new DoubleCollection { 1, 3 },
            });
        }
    }

    private void ApplyColours()
    {
        try
        {
            DownloadLine.Stroke = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(Colours.Download));
            UploadLine.Stroke = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(Colours.Upload));
            // ARGB: alpha first — appending it would shift the channels.
            var fillHex = Colours.Download.Length == 7 ? "#" + "66" + Colours.Download[1..] : Colours.Download;
            DownloadFill.Fill = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(fillHex));
            var uploadFillHex = Colours.Upload.Length == 7 ? "#" + "66" + Colours.Upload[1..] : Colours.Upload;
            UploadFill.Fill = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(uploadFillHex));
        }
        catch { /* invalid hex: keep XAML defaults */ }
    }

    private string FormatRate(double bytesPerSecond) => RateFormatter.Format(bytesPerSecond, _units);
}
