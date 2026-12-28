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
    private TrayPopupWindow? _trayPopup;
    private DateTime _lastTrayClickUtc = DateTime.MinValue;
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

        InternetChart.Colours = _store.Current.Colours;
        LanChart.Colours = _store.Current.Colours;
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
        // Each tab shows only its own rates/session/buckets; the tray stays
        // Internet-only. Both panes are kept current, so switching is instant.
        _service.RatesUpdated += rates => Dispatcher.Invoke(() =>
        {
            InternetDownloadText.Text = RateFormatter.Format(rates.InternetDownloadBytesPerSecond);
            InternetUploadText.Text = RateFormatter.Format(rates.InternetUploadBytesPerSecond);
            LanDownloadText.Text = RateFormatter.Format(rates.LanDownloadBytesPerSecond);
            LanUploadText.Text = RateFormatter.Format(rates.LanUploadBytesPerSecond);
            _trayIcon.Text = $"NetMon - down {RateFormatter.Format(rates.InternetDownloadBytesPerSecond)}, up {RateFormatter.Format(rates.InternetUploadBytesPerSecond)}";
            UpdateTrayIcon(rates.InternetDownloadBytesPerSecond, rates.InternetUploadBytesPerSecond);
            UpdateSessionDisplay(_service.SessionTotals);
            StatusText.Text = "Polling every 1s (graph updates every 4s).";
            if (_trayPopup is { IsVisible: true }) _trayPopup.UpdateRates(rates);
        });
        _service.SessionReset += totals => Dispatcher.Invoke(() => UpdateSessionDisplay(totals));
        _service.BucketFlushed += (tab, buckets) => Dispatcher.Invoke(() =>
        {
            if (tab == TrafficTab.Internet) InternetChart.Draw(buckets);
            else LanChart.Draw(buckets);
        });
        _service.TrayBucketFlushed += buckets => Dispatcher.Invoke(() =>
        {
            if (_trayPopup is { IsVisible: true }) _trayPopup.ApplyColours(_store.Current.Colours, buckets);
        });

        HistoryButton.Click += (_, _) => new HistoryWindow(_history) { Owner = this }.Show();

        _timer.Tick += (_, _) => _service.PollOnce();
        _timer.Start();
        _service.PollOnce();

        Loaded += (_, _) =>
        {
            // First layout has real size: draw both tabs' buckets.
            if (_service.GetBuckets(TrafficTab.Internet).Count > 0) InternetChart.Draw(_service.GetBuckets(TrafficTab.Internet));
            if (_service.GetBuckets(TrafficTab.Lan).Count > 0) LanChart.Draw(_service.GetBuckets(TrafficTab.Lan));
        };
    }

    private void UpdateTrayIcon(double downloadBytesPerSecond, double uploadBytesPerSecond)
    {
        var previous = _trayIcon.Icon;
        _trayIcon.Icon = TrayIconRenderer.Render(downloadBytesPerSecond, uploadBytesPerSecond, _store.Current.Colours);
        previous?.Dispose();
    }

    // Single-click toggles the last-5-minutes popup; a second click within 350ms
    // is a double-click: close the popup and open the main window (the
    // NotifyIcon.DoubleClick handler also calls ShowFromTray, idempotently).
    private void HandleTrayClick()
    {
        var now = DateTime.UtcNow;
        var isDouble = (now - _lastTrayClickUtc).TotalMilliseconds < 350;
        _lastTrayClickUtc = now;
        if (isDouble)
        {
            CloseTrayPopup();
            ShowFromTray();
            return;
        }
        if (_trayPopup is { IsVisible: true }) CloseTrayPopup();
        else OpenTrayPopup();
    }

    private void OpenTrayPopup()
    {
        _trayPopup = new TrayPopupWindow();
        _trayPopup.Closed += (_, _) => _trayPopup = null;
        // Anchor above the taskbar, bottom-right of the working area
        // (NotifyIcon exposes no bounds; the tray sits there by convention).
        var wa = System.Windows.Forms.Screen.PrimaryScreen.WorkingArea;
        _trayPopup.Left = wa.Right - _trayPopup.Width - 8;
        _trayPopup.Top = wa.Bottom - _trayPopup.Height - 8;
        _trayPopup.Show();
        _trayPopup.Focus(); // click-away (Deactivated) then closes it
        _trayPopup.ApplyColours(_store.Current.Colours, _service.GetTrayBuckets());
        _trayPopup.UpdateRates(_service.CurrentRates);
    }

    private void CloseTrayPopup() => _trayPopup?.Close();

    private void UpdateSessionDisplay(SessionTotals totals)
    {
        InternetSessionDownloadText.Text = RateFormatter.FormatBytes(totals.InternetDownloadBytes);
        InternetSessionUploadText.Text = RateFormatter.FormatBytes(totals.InternetUploadBytes);
        LanSessionDownloadText.Text = RateFormatter.FormatBytes(totals.LanDownloadBytes);
        LanSessionUploadText.Text = RateFormatter.FormatBytes(totals.LanUploadBytes);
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
        CloseTrayPopup();
        _timer.Stop();
        _trayIcon.Visible = false;
        _trayIcon.Dispose();
        _history.Dispose();
        base.OnClosed(e);
    }
}
