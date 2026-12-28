using System.IO;
using System.Windows;
using System.Windows.Threading;
using NetMon.Core;

namespace NetMon.App;

public partial class MainWindow : Window
{
    private readonly NetworkInterfaceProvider _provider = new();
    private readonly SettingsStore _settings = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "NetMon", "settings.json"));
    private readonly TrafficService _service;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };

    public MainWindow()
    {
        InitializeComponent();
        // LAN override read live from the persisted store on every poll.
        _service = new TrafficService(_provider, lanAdapterIdProvider: () => _settings.LanAdapterId);

        // Numbers tick every second; the graph redraws only on bucket flush.
        _service.RatesUpdated += rates =>
        {
            DownloadText.Text = RateFormatter.Format(rates.InternetDownloadBytesPerSecond);
            UploadText.Text = RateFormatter.Format(rates.InternetUploadBytesPerSecond);
            StatusText.Text = "Polling every 1s (Internet only; graph updates every 4s).";
        };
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

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        new SettingsWindow(_provider, _settings) { Owner = this }.ShowDialog();
    }

    protected override void OnClosed(EventArgs e)
    {
        _timer.Stop();
        base.OnClosed(e);
    }
}
