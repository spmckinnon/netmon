using System.IO;
using System.Windows;
using NetMon.Core;

namespace NetMon.App;

public partial class MainWindow : Window
{
    private readonly HistoryStore _history;
    private readonly NetworkInterfaceProvider _provider = new();
    private readonly SettingsStore _settings = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "NetMon", "settings.json"));
    private readonly TrafficService _service;

    public MainWindow()
    {
        InitializeComponent();
        // Hourly history lives in the service loop, not the window: polling runs on a
        // background thread, so buckets accrue while this window is hidden/minimized.
        _history = new HistoryStore(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "NetMon", "history.db"));
        _service = new TrafficService(_provider, history: _history,
            lanAdapterIdProvider: () => _settings.LanAdapterId);

        // Numbers tick every second; the graph redraws only on bucket flush.
        // Service events fire on the poll thread, so marshal to the UI thread.
        _service.RatesUpdated += rates => Dispatcher.Invoke(() =>
        {
            DownloadText.Text = RateFormatter.Format(rates.InternetDownloadBytesPerSecond);
            UploadText.Text = RateFormatter.Format(rates.InternetUploadBytesPerSecond);
            UpdateSessionDisplay(_service.SessionTotals);
            StatusText.Text = "Polling every 1s (Internet only; graph updates every 4s).";
        });
        _service.SessionReset += totals => Dispatcher.Invoke(() => UpdateSessionDisplay(totals));
        _service.BucketFlushed += buckets => Dispatcher.Invoke(() => Chart.Draw(buckets));

        HistoryButton.Click += (_, _) => new HistoryWindow(_history) { Owner = this }.Show();

        _service.Start();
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

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        new SettingsWindow(_provider, _settings) { Owner = this }.ShowDialog();
    }
    protected override void OnClosed(EventArgs e)
    {
        _service.Stop();
        _history.Dispose();
        base.OnClosed(e);
    }
}
