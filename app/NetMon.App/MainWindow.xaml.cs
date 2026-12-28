using System.Windows;
using System.Windows.Threading;
using NetMon.Core;

namespace NetMon.App;

public partial class MainWindow : Window
{
    private readonly TrafficService _service = new(new NetworkInterfaceProvider());
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };

    public MainWindow()
    {
        InitializeComponent();

        // Numbers tick every second; the graph redraws only on bucket flush.
        _service.RatesUpdated += rates =>
        {
            DownloadText.Text = RateFormatter.Format(rates.InternetDownloadBytesPerSecond);
            UploadText.Text = RateFormatter.Format(rates.InternetUploadBytesPerSecond);
            UpdateSessionDisplay(_service.SessionTotals);
            StatusText.Text = "Polling every 1s (Internet only; graph updates every 4s).";
        };
        _service.SessionReset += UpdateSessionDisplay;
        _service.BucketFlushed += buckets => Chart.Draw(buckets);

        // Poll on the UI thread so event handlers run on it; no background thread needed.
        _timer.Tick += (_, _) => _service.PollOnce();
        _timer.Start();
        _service.PollOnce(); // establish baseline immediately
        Loaded += (_, _) =>
        {
            if (_service.Buckets.Count > 0) Chart.Draw(_service.Buckets); // first layout has real size
        };
    }

    private void UpdateSessionDisplay(SessionTotals totals)
    {
        // Main window is Internet-only (as #1); LAN totals live in the service for later tabs.
        SessionDownloadText.Text = RateFormatter.FormatBytes(totals.InternetDownloadBytes);
        SessionUploadText.Text = RateFormatter.FormatBytes(totals.InternetUploadBytes);
    }

    private void ResetSession_Click(object sender, RoutedEventArgs e) => _service.ResetSession();

    protected override void OnClosed(EventArgs e)
    {
        _timer.Stop();
        base.OnClosed(e);
    }
}
