using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ComboBox = System.Windows.Controls.ComboBox;
using SaveFileDialog = Microsoft.Win32.SaveFileDialog;
using Microsoft.Win32;
using NetMon.Core;
using Color = System.Windows.Media.Color;
using ColorConverter = System.Windows.Media.ColorConverter;
using Brushes = System.Windows.Media.Brushes;

namespace NetMon.App;

/// <summary>Hourly history over the tab-aware store (#5): Internet and LAN tabs
/// over the same buckets, never mixed. Ranges aggregate UTC calendar
/// day/week/month; each tab keeps its own range choice.</summary>
public partial class HistoryWindow : Window
{
    private readonly HistoryStore _store;
    private readonly SettingsStore? _settings;

    public HistoryWindow(HistoryStore store, SettingsStore? settings = null)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _settings = settings;
        InitializeComponent();
        if (_settings is not null)
        {
            SyncLegend(_settings.Colours);
            _settings.ColoursChanged += SyncLegend;
            Closed += (_, _) => _settings.ColoursChanged -= SyncLegend;
        }
        HistoryDatePicker.SelectedDate = DateTime.UtcNow.Date;
        HistoryDatePicker.SelectedDateChanged += (_, _) => { Refresh(TrafficTab.Internet); Refresh(TrafficTab.Lan); };
        InternetRangeCombo.SelectionChanged += (_, _) => Refresh(TrafficTab.Internet);
        LanRangeCombo.SelectionChanged += (_, _) => Refresh(TrafficTab.Lan);
        InternetExportButton.Click += (_, _) => Export(TrafficTab.Internet);
        LanExportButton.Click += (_, _) => Export(TrafficTab.Lan);
        Loaded += (_, _) => { Refresh(TrafficTab.Internet); Refresh(TrafficTab.Lan); };
    }

    private void SyncLegend(GraphColours colours)
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.Invoke(() => SyncLegend(colours)); return; }
        SetSwatch(DownloadSwatch, colours.Download);
        SetSwatch(UploadSwatch, colours.Upload);
        DownloadLegendText.Foreground = BrushFor(colours.Download);
        UploadLegendText.Foreground = BrushFor(colours.Upload);
    }

    private static void SetSwatch(Border swatch, string hex)
    {
        try { swatch.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); }
        catch { /* keep previous */ }
    }

    private static System.Windows.Media.Brush BrushFor(string hex)
    {
        try { return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); }
        catch { return Brushes.Gray; }
    }

    private static HistoryRange RangeFor(ComboBox combo) => combo.SelectedIndex switch
    {
        1 => HistoryRange.Week,
        2 => HistoryRange.Month,
        _ => HistoryRange.Day,
    };

    private (ComboBox Combo, DataGrid Grid, TextBlock Totals, TextBlock Status) PaneFor(TrafficTab tab) => tab switch
    {
        TrafficTab.Lan => (LanRangeCombo, LanHoursGrid, LanTotalsText, LanStatusText),
        _ => (InternetRangeCombo, InternetHoursGrid, InternetTotalsText, InternetStatusText),
    };

    private void Refresh(TrafficTab tab)
    {
        var (combo, grid, totals, status) = PaneFor(tab);
        var range = RangeFor(combo);
        var reference = ReferenceUtc();
        var summary = _store.Aggregate(tab, range, reference);
        var (start, end) = HistoryPeriods.For(range, reference);
        var hours = _store.GetRange(tab, start, end);
        grid.ItemsSource = hours.Select(h => new HourRow(h)).ToArray();
        totals.Text =
            $"{summary.PeriodStartUtc:yyyy-MM-dd} → {summary.PeriodEndUtcExclusive:yyyy-MM-dd}  " +
            $"Download: {RateFormatter.FormatBytes(summary.DownBytes)}  " +
            $"Upload: {RateFormatter.FormatBytes(summary.UpBytes)}  ({summary.HourCount} hours recorded)";
        status.Text = hours.Count == 0 ? "No traffic recorded in this period yet." : "";
    }

    private void Export(TrafficTab tab)
    {
        var (combo, _, _, status) = PaneFor(tab);
        var range = RangeFor(combo);
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "CSV files (*.csv)|*.csv",
            FileName = $"netmon-{tab.ToString().ToLowerInvariant()}-{range.ToString().ToLowerInvariant()}.csv",
        };
        if (dialog.ShowDialog(this) != true) return;
        File.WriteAllText(dialog.FileName, _store.ExportCsv(tab, range, ReferenceUtc()));
        status.Text = $"Exported: {dialog.FileName}";
    }

    /// <summary>Reference instant for range aggregation: the picked date at UTC
    /// midnight, or now when no date is picked (default = today).</summary>
    private DateTimeOffset ReferenceUtc()
        => HistoryDatePicker.SelectedDate is { } picked
            ? new DateTimeOffset(DateTime.SpecifyKind(picked.Date, DateTimeKind.Utc), TimeSpan.Zero)
            : DateTimeOffset.UtcNow;

    private sealed record HourRow(HistoryHour Hour)
    {
        public string HourDisplay => Hour.HourStartUtc.ToString("yyyy-MM-dd HH:mm UTC", CultureInfo.InvariantCulture);
        public string DownDisplay => RateFormatter.FormatBytes(Hour.DownBytes);
        public string UpDisplay => RateFormatter.FormatBytes(Hour.UpBytes);
    }
}
