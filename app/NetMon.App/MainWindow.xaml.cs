using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;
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
    private readonly SettingsStore _store;
    private readonly IStartupEntry _startupEntry = new WindowsStartupEntry();
    private readonly NotifyIcon _trayIcon;
    private TrayPopupWindow? _trayPopup;
    // Tray icon highlight: an arrow lights up when its rate stays >= the
    // threshold for over 2s (poll-driven; see UpdateTrayHighlight).
    private DateTime? _downAboveSince, _upAboveSince;
    private bool _downHighlighted, _upHighlighted;
    private bool _pulseOn = true;
    private readonly DispatcherTimer _pulseTimer = new() { Interval = TimeSpan.FromMilliseconds(350) };
    // Single-click popup toggles are debounced: a second click within the
    // double-click window opens the main window instead, no popup flash.
    private readonly DispatcherTimer _clickTimer = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private enum ClickIntent { None, OpenPopup, ClosePopup }
    private ClickIntent _clickIntent;
    private const int HighlightHoldSeconds = 2;
    private AppSettings _settings;
    private bool _exiting;
    private bool _settingsLoaded;
    private bool _syncingTheme;

    public MainWindow(SettingsStore store, AppSettings settings)
    {
        _store = store;
        _settings = settings;
        InitializeComponent();
        // Square (unrounded) window frame, overriding Windows 11's DWM rounding.
        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            CornerRadius = new CornerRadius(0),
            ResizeBorderThickness = new Thickness(6),
            GlassFrameThickness = new Thickness(0),
            // No caption strip: the header row drags the window itself (see
            // Header_PreviewMouseLeftButtonDown), which keeps the X button
            // clickable — a 40px caption swallowed its clicks as drags.
            CaptionHeight = 0,
        });

        // Hourly history lives in the service loop, not the window: polling runs on
        // TrafficService.Start()'s background loop, so buckets accrue while this
        // window is hidden/minimized. Events already Dispatcher.Invoke.
        _history = new HistoryStore(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "NetMon", "history.db"));
        _service = new TrafficService(_provider, history: _history,
            lanAdapterIdProvider: () => _store.LanAdapterId,
            internetAdapterId: settings.SelectedAdapterId);

        InternetChart.Colours = _store.Current.Colours;
        LanChart.Colours = _store.Current.Colours;
        InternetChart.Units = _store.Units;
        LanChart.Units = _store.Units;
        ApplyRateColours(_store.Current.Colours);
        SyncSettingsControls();
        _store.ColoursChanged += OnColoursChanged;
        _store.ThemeChanged += OnThemeChanged;
        _store.PollIntervalChanged += interval => _service.Start(interval);
        _store.UnitsChanged += OnUnitsChanged;
        _store.IconThresholdMbpsChanged += OnIconThresholdChanged;

        _trayIcon = new NotifyIcon
        {
            Icon = TrayIconFactory.Create(highlightDownload: false, highlightUpload: false),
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
        _pulseTimer.Tick += (_, _) =>
        {
            _pulseOn = !_pulseOn;
            if (_downHighlighted || _upHighlighted) RefreshTrayIcon();
        };
        _trayIcon.ContextMenuStrip = menu;
        _clickTimer.Tick += (_, _) =>
        {
            _clickTimer.Stop();
            if (_clickIntent == ClickIntent.OpenPopup) OpenTrayPopup();
            else if (_clickIntent == ClickIntent.ClosePopup) CloseTrayPopup();
            _clickIntent = ClickIntent.None;
        };
        _trayIcon.DoubleClick += (_, _) => { _clickTimer.Stop(); _clickIntent = ClickIntent.None; ShowFromTray(); };
        // Click fires for right-click too; only left-click toggles the popup.
        // Right-click is just the ContextMenuStrip (Open / toggles / Exit).
        _trayIcon.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) HandleTrayClick(); };
        // Numbers tick every second; the graph redraws only on bucket flush.
        // Each tab shows only its own rates/session/buckets; the tray stays
        // Internet-only. Both panes are kept current, so switching is instant.
        _service.RatesUpdated += rates => Dispatcher.Invoke(() =>
        {
            InternetDownloadText.Text = RateFormatter.Format(rates.InternetDownloadBytesPerSecond, _store.Units);
            InternetUploadText.Text = RateFormatter.Format(rates.InternetUploadBytesPerSecond, _store.Units);
            LanDownloadText.Text = RateFormatter.Format(rates.LanDownloadBytesPerSecond, _store.Units);
            LanUploadText.Text = RateFormatter.Format(rates.LanUploadBytesPerSecond, _store.Units);
            _trayIcon.Text = $"NetMon - down {RateFormatter.Format(rates.InternetDownloadBytesPerSecond, _store.Units)}, up {RateFormatter.Format(rates.InternetUploadBytesPerSecond, _store.Units)}";
            UpdateTrayHighlight(rates);
            UpdateSessionDisplay(_service.SessionTotals);
            StatusText.Text = $"Polling every {_store.PollIntervalSeconds}s (graph updates every 4s).";
            if (_trayPopup is { IsVisible: true }) { _trayPopup.UpdateRates(rates); _trayPopup.RefreshTransparency(); }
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

        _service.Start(_store.PollIntervalSeconds);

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
    }

    private void OnUnitsChanged(DisplayUnits units)
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.Invoke(() => OnUnitsChanged(units)); return; }
        InternetChart.Units = units;
        LanChart.Units = units;
        if (_trayPopup is { IsVisible: true }) _trayPopup.ApplyUnits(units);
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

    private void OnIconThresholdChanged(int _) => Dispatcher.Invoke(() =>
    {
        _downAboveSince = _upAboveSince = null;
        UpdateTrayHighlight(_service.CurrentRates);
    });

    private void UpdateTrayHighlight(TrafficRates rates)
    {
        var thresholdBytes = _store.IconThresholdMbps * 1_000_000.0 / 8;
        var now = DateTime.UtcNow;
        _downAboveSince = rates.InternetDownloadBytesPerSecond >= thresholdBytes ? _downAboveSince ?? now : null;
        _upAboveSince = rates.InternetUploadBytesPerSecond >= thresholdBytes ? _upAboveSince ?? now : null;
        var downHot = _downAboveSince is { } d && (now - d).TotalSeconds > HighlightHoldSeconds;
        var upHot = _upAboveSince is { } u && (now - u).TotalSeconds > HighlightHoldSeconds;
        if (downHot == _downHighlighted && upHot == _upHighlighted) return;
        _downHighlighted = downHot; _upHighlighted = upHot;
        _pulseOn = true;
        RefreshTrayIcon();
        if (downHot || upHot) _pulseTimer.Start(); else _pulseTimer.Stop();
    }

    private void RefreshTrayIcon()
    {
        _trayIcon.Icon?.Dispose();
        _trayIcon.Icon = TrayIconFactory.Create(_downHighlighted, _upHighlighted, _pulseOn);
    }

    private void HandleTrayClick()
    {
        if (_clickTimer.IsEnabled)
        {
            // Second click inside the window: a double-click. Open the main
            // window and leave the popup exactly as it was.
            _clickTimer.Stop();
            _clickIntent = ClickIntent.None;
            ShowFromTray();
        }
        else
        {
            // First click: remember what a lone click should do, and wait
            // out the double-click window before doing it.
            _clickIntent = _trayPopup is { IsVisible: true }
                ? ClickIntent.ClosePopup
                : ClickIntent.OpenPopup;
            _clickTimer.Start();
        }
    }

    private void OpenTrayPopup()
    {
        _trayPopup = new TrayPopupWindow(_store); // restores saved bounds, or defaults bottom-right
        _trayPopup.Closed += (_, _) => _trayPopup = null;
        _trayPopup.Show();
        _trayPopup.Focus(); // keep it on top; it closes only on the next tray click
        _trayPopup.ApplyColours(_store.Current.Colours, _service.GetTrayBuckets());
        _trayPopup.UpdateRates(_service.CurrentRates);
    }

    private void CloseTrayPopup() { if (_trayPopup is { IsVisible: true }) _trayPopup.Close(); }

    private void UpdateSessionDisplay(SessionTotals totals)
    {
        InternetSessionDownloadText.Text = RateFormatter.FormatBytes(totals.InternetDownloadBytes);
        InternetSessionUploadText.Text = RateFormatter.FormatBytes(totals.InternetUploadBytes);
        LanSessionDownloadText.Text = RateFormatter.FormatBytes(totals.LanDownloadBytes);
        LanSessionUploadText.Text = RateFormatter.FormatBytes(totals.LanUploadBytes);
    }

    private void ResetSession_Click(object sender, RoutedEventArgs e) => _service.ResetSession();

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    // Title/accent-line area is the drag handle; the X button sits outside
    // this StackPanel, so its clicks are never turned into a window drag.
    private void Header_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e) => DragMove();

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
        CloseTrayPopup();
        _store.ColoursChanged -= OnColoursChanged;
        _store.ThemeChanged -= OnThemeChanged;
        _store.UnitsChanged -= OnUnitsChanged;
        _store.IconThresholdMbpsChanged -= OnIconThresholdChanged;
        _pulseTimer.Stop();
        _clickTimer.Stop();
        _service.Stop();
        _trayIcon.Visible = false;
        _trayIcon.Dispose();
        _history.Dispose();
        base.OnClosed(e);
    }
}
