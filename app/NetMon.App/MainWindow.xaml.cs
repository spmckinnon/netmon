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
    private readonly DispatcherTimer _hoverTimer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private readonly SettingsStore _store;
    private readonly IStartupEntry _startupEntry = new WindowsStartupEntry();
    private readonly NotifyIcon _trayIcon;
    private TrayPopupWindow? _trayPopup;
    private DateTime _lastTrayClickUtc = DateTime.MinValue;
    private OverlayWindow? _overlay;
    private readonly HoverCardWindow _hoverCard = new();
    private double _lastInternetDownloadBytesPerSecond;
    private double _lastInternetUploadBytesPerSecond;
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
        // Settings dialog toggles the overlay through the store, not this window.
        _store.OverlayChanged += enabled => Dispatcher.Invoke(() =>
        {
            if (_settingsLoaded) OverlayCheck.IsChecked = enabled;
            SyncOverlay();
        });
        SyncOverlay();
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
        // #11 hover card: NotifyIcon has no MouseHover/MouseLeave, so MouseMove
        // opens it and _hoverTimer (cursor vs TrayNotifyWnd) closes it on
        // mouse-out. No Click here, so hovering never opens the #7 5-min popup.
        _trayIcon.MouseMove += (_, _) => Dispatcher.Invoke(() =>
        {
            ShowHoverCard();
            if (!_hoverTimer.IsEnabled) _hoverTimer.Start();
        });
        _hoverTimer.Tick += (_, _) =>
        {
            if (!TrayAnchor.ContainsCursor()) { _hoverCard.HideCard(); _hoverTimer.Stop(); }
        };

        // Numbers tick every second; the graph redraws only on bucket flush.
        // Each tab shows only its own rates/session/buckets; the tray stays
        // Internet-only. Both panes are kept current, so switching is instant.
        _service.RatesUpdated += rates => Dispatcher.Invoke(() =>
        {
            _lastInternetDownloadBytesPerSecond = rates.InternetDownloadBytesPerSecond;
            _lastInternetUploadBytesPerSecond = rates.InternetUploadBytesPerSecond;
            if (_hoverCard.IsVisible)
                _hoverCard.UpdateRates(_lastInternetDownloadBytesPerSecond, _lastInternetUploadBytesPerSecond);
            InternetDownloadText.Text = RateFormatter.Format(rates.InternetDownloadBytesPerSecond);
            InternetUploadText.Text = RateFormatter.Format(rates.InternetUploadBytesPerSecond);
            LanDownloadText.Text = RateFormatter.Format(rates.LanDownloadBytesPerSecond);
            LanUploadText.Text = RateFormatter.Format(rates.LanUploadBytesPerSecond);
            _lastInternetDownload = rates.InternetDownloadBytesPerSecond;
            _lastInternetUpload = rates.InternetUploadBytesPerSecond;
            _trayIcon.Text = $"NetMon - down {RateFormatter.Format(rates.InternetDownloadBytesPerSecond)}, up {RateFormatter.Format(rates.InternetUploadBytesPerSecond)}";
            UpdateTrayIcon(rates.InternetDownloadBytesPerSecond, rates.InternetUploadBytesPerSecond);
            _overlay?.UpdateRates(rates.InternetDownloadBytesPerSecond,
                rates.InternetUploadBytesPerSecond, _store.Current.Colours);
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

<<<<<<< HEAD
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

    private void ShowHoverCard()
    {
        _hoverCard.UpdateRates(_lastInternetDownloadBytesPerSecond, _lastInternetUploadBytesPerSecond);
        _hoverCard.ShowNearTray();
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
        OverlayCheck.IsChecked = _settings.OverlayEnabled;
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

    private void OverlayCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (!_settingsLoaded) return; // SyncSettingsControls sets this before _settingsLoaded
        var enabled = OverlayCheck.IsChecked == true;
        _settings = _settings with { OverlayEnabled = enabled };
        // Going through the store persists and raises OverlayChanged -> SyncOverlay;
        // guard against a duplicate sync when the store value is unchanged.
        _store.OverlayEnabled = enabled;
        _settings = _store.Current;
    }

    private void SyncOverlay()
    {
        if (_store.Current.OverlayEnabled)
        {
            if (_overlay is null)
            {
                _overlay = new OverlayWindow();
                _overlay.Closed += (_, _) => _overlay = null;
            }
            if (!_overlay.IsVisible) _overlay.Show();
        }
        else if (_overlay is not null)
        {
            _overlay.Close(); // Closed handler clears _overlay
        }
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
        CloseTrayPopup();
        _store.ColoursChanged -= OnColoursChanged;
        _store.ThemeChanged -= OnThemeChanged;
        _timer.Stop();
        _overlay?.Close();
        _hoverTimer.Stop();
        _hoverCard.HideCard();
        _hoverCard.Close();
        _trayIcon.Visible = false;
        _trayIcon.Dispose();
        _history.Dispose();
        base.OnClosed(e);
    }
}
