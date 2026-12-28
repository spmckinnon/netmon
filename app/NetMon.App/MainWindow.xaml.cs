using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Threading;
using NetMon.Core;

namespace NetMon.App;

public partial class MainWindow : Window
{
    private readonly HistoryStore _history;
    private readonly NetworkInterfaceProvider _provider = new();
    private readonly TrafficService _service;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly SettingsStore _store;
    private readonly IStartupEntry _startupEntry = new WindowsStartupEntry();
    private readonly NotifyIcon _trayIcon;
    private AppSettings _settings;
    private bool _exiting;
    private bool _settingsLoaded;

    public MainWindow(SettingsStore store, AppSettings settings)
    {
        _store = store;
        _settings = settings;
        InitializeComponent();

        // Hourly history lives in the service loop, not the window: polling runs on a
        // 1s DispatcherTimer, so buckets accrue while this window is hidden/minimized.
        _history = new HistoryStore(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "NetMon", "history.db"));
        _service = new TrafficService(_provider, history: _history,
            lanAdapterIdProvider: () => _store.LanAdapterId,
            internetAdapterId: settings.SelectedAdapterId);

        Chart.Colours = _store.Current.Colours;
        SyncSettingsControls();

        _trayIcon = new NotifyIcon
        {
            Icon = TrayIconRenderer.Render(0, 0, _store.Current.Colours),
            Text = "NetMon",
            Visible = true,
        };
        var menu = new ContextMenuStrip();
        menu.Items.Add("Open", null, (_, _) => ShowFromTray());
        menu.Items.Add(new ToolStripMenuItem("Start with Windows", null, (_, _) =>
            StartWithWindowsCheck.IsChecked = !(StartWithWindowsCheck.IsChecked ?? false))
        { Checked = _settings.StartWithWindows });
        menu.Items.Add(new ToolStripMenuItem("Hide to tray on close", null, (_, _) =>
            HideToTrayCheck.IsChecked = !(HideToTrayCheck.IsChecked ?? false))
        { Checked = _settings.HideToTrayOnClose });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => ExitApp());
        _trayIcon.ContextMenuStrip = menu;
        _trayIcon.DoubleClick += (_, _) => ShowFromTray();
        _trayIcon.Click += (_, _) => HandleTrayClick();

        // Numbers tick every second; the graph redraws only on bucket flush.
        _service.RatesUpdated += rates => Dispatcher.Invoke(() =>
        {
            DownloadText.Text = RateFormatter.Format(rates.InternetDownloadBytesPerSecond);
            UploadText.Text = RateFormatter.Format(rates.InternetUploadBytesPerSecond);
            _trayIcon.Text = $"NetMon - down {RateFormatter.Format(rates.InternetDownloadBytesPerSecond)}, up {RateFormatter.Format(rates.InternetUploadBytesPerSecond)}";
            UpdateTrayIcon(rates.InternetDownloadBytesPerSecond, rates.InternetUploadBytesPerSecond);
            UpdateSessionDisplay(_service.SessionTotals);
            StatusText.Text = "Polling every 1s (Internet only; graph updates every 4s).";
        });
        _service.SessionReset += totals => Dispatcher.Invoke(() => UpdateSessionDisplay(totals));
        _service.BucketFlushed += buckets => Dispatcher.Invoke(() => Chart.Draw(buckets));

        HistoryButton.Click += (_, _) => new HistoryWindow(_history) { Owner = this }.Show();

        _timer.Tick += (_, _) => _service.PollOnce();
        _timer.Start();
        _service.PollOnce();

        Loaded += (_, _) =>
        {
            if (_service.Buckets.Count > 0) Chart.Draw(_service.Buckets); // first layout has real size
        };
    }

    private void UpdateTrayIcon(double downloadBytesPerSecond, double uploadBytesPerSecond)
    {
        var previous = _trayIcon.Icon;
        _trayIcon.Icon = TrayIconRenderer.Render(downloadBytesPerSecond, uploadBytesPerSecond, _store.Current.Colours);
        previous?.Dispose();
    }

    // Seam for #7 (single-click popup): intentionally empty until the popup exists.
    // Double-click already opens the main window via ShowFromTray.
    private void HandleTrayClick() { }

    private void UpdateSessionDisplay(SessionTotals totals)
    {
        // Main window is Internet-only for now; LAN totals live in the service for later tabs.
        SessionDownloadText.Text = RateFormatter.FormatBytes(totals.InternetDownloadBytes);
        SessionUploadText.Text = RateFormatter.FormatBytes(totals.InternetUploadBytes);
    }

    private void ResetSession_Click(object sender, RoutedEventArgs e) => _service.ResetSession();

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        new SettingsWindow(_provider, _store) { Owner = this }.ShowDialog();
    }

    private void SyncSettingsControls()
    {
        StartWithWindowsCheck.IsChecked = _settings.StartWithWindows;
        HideToTrayCheck.IsChecked = _settings.HideToTrayOnClose;
        DarkThemeRadio.IsChecked = _settings.Theme != ThemeMode.Light;
        LightThemeRadio.IsChecked = _settings.Theme == ThemeMode.Light;
        _settingsLoaded = true;
    }

    private void StartWithWindowsCheck_Changed(object sender, RoutedEventArgs e)
    {
        _settings = _settings with { StartWithWindows = StartWithWindowsCheck.IsChecked == true };
        if (_settingsLoaded) _startupEntry.SetEnabled(_settings.StartWithWindows, Environment.ProcessPath!);
        _store.Save(_settings);
        _store.Current = _settings;
    }

    private void HideToTrayCheck_Changed(object sender, RoutedEventArgs e)
    {
        _settings = _settings with { HideToTrayOnClose = HideToTrayCheck.IsChecked == true };
        _store.Save(_settings);
        _store.Current = _settings;
    }

    private void ThemeRadio_Checked(object sender, RoutedEventArgs e)
    {
        var theme = LightThemeRadio.IsChecked == true ? ThemeMode.Light : ThemeMode.Dark;
        if (_settings.Theme == theme) return;
        _settings = _settings with { Theme = theme };
        AppTheme.Apply(theme);
        _store.Save(_settings);
        _store.Current = _settings;
    }

    private void ShowFromTray()
    {
        Show();
        Activate();
        WindowState = WindowState.Normal;
    }

    private void ExitApp()
    {
        _exiting = true;
        Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_exiting && _settings.HideToTrayOnClose)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _timer.Stop();
        _trayIcon.Visible = false;
        _trayIcon.Dispose();
        _history.Dispose();
        base.OnClosed(e);
    }
}
