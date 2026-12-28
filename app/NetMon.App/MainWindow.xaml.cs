using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Media;
using System.Windows.Threading;
using NetMon.Core;
using Color = System.Windows.Media.Color;
using ColorConverter = System.Windows.Media.ColorConverter;
using Brushes = System.Windows.Media.Brushes;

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
    private bool _syncingTheme;
    private double _lastInternetDownload;
    private double _lastInternetUpload;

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
        ApplyRateColours(_store.Current.Colours);
        SyncSettingsControls();
        _store.ColoursChanged += OnColoursChanged;
        _store.ThemeChanged += OnThemeChanged;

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
            _lastInternetDownload = rates.InternetDownloadBytesPerSecond;
            _lastInternetUpload = rates.InternetUploadBytesPerSecond;
            _trayIcon.Text = $"NetMon - down {RateFormatter.Format(rates.InternetDownloadBytesPerSecond)}, up {RateFormatter.Format(rates.InternetUploadBytesPerSecond)}";
            UpdateTrayIcon(rates.InternetDownloadBytesPerSecond, rates.InternetUploadBytesPerSecond);
            UpdateSessionDisplay(_service.SessionTotals);
            StatusText.Text = "Polling every 1s (graph updates every 4s).";
        });
        _service.SessionReset += totals => Dispatcher.Invoke(() => UpdateSessionDisplay(totals));
        _service.BucketFlushed += (tab, buckets) => Dispatcher.Invoke(() =>
        {
            if (tab == TrafficTab.Internet) InternetChart.Draw(buckets);
            else LanChart.Draw(buckets);
        });

        HistoryButton.Click += (_, _) => new HistoryWindow(_history, _store) { Owner = this }.Show();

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

    private void OnColoursChanged(GraphColours colours)
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.Invoke(() => OnColoursChanged(colours)); return; }
        InternetChart.Colours = colours;
        LanChart.Colours = colours;
        ApplyRateColours(colours);
        UpdateTrayIcon(_lastInternetDownload, _lastInternetUpload);
    }

    private void OnThemeChanged(ThemeMode theme)
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.Invoke(() => OnThemeChanged(theme)); return; }
        AppTheme.Apply(theme);
        _settings = _store.Current;
        _syncingTheme = true;
        try
        {
            DarkThemeRadio.IsChecked = theme != ThemeMode.Light;
            LightThemeRadio.IsChecked = theme == ThemeMode.Light;
        }
        finally { _syncingTheme = false; }
    }

    private static System.Windows.Media.Brush BrushFor(string hex)
    {
        try { return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); }
        catch { return Brushes.Gray; }
    }

    private void ApplyRateColours(GraphColours colours)
    {
        var down = BrushFor(colours.Download);
        var up = BrushFor(colours.Upload);
        foreach (var tb in new[] { InternetDownloadLabel, InternetDownloadText, InternetSessionDownloadText,
                                  LanDownloadLabel, LanDownloadText, LanSessionDownloadText }) tb.Foreground = down;
        foreach (var tb in new[] { InternetUploadLabel, InternetUploadText, InternetSessionUploadText,
                                  LanUploadLabel, LanUploadText, LanSessionUploadText }) tb.Foreground = up;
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
        if (_syncingTheme || !_settingsLoaded) return;
        _store.Theme = LightThemeRadio.IsChecked == true ? ThemeMode.Light : ThemeMode.Dark;
        _settings = _store.Current;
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
        _store.ColoursChanged -= OnColoursChanged;
        _store.ThemeChanged -= OnThemeChanged;
        _timer.Stop();
        _trayIcon.Visible = false;
        _trayIcon.Dispose();
        _history.Dispose();
        base.OnClosed(e);
    }
}
