using System.Globalization;
using System.IO;
using System.Windows;
using Microsoft.Win32;
using NetMon.Core;

namespace NetMon.App;

/// <summary>Hourly history for the Internet tab only (#3); the store is tab-aware,
/// the LAN tab arrives in #5. Ranges aggregate UTC calendar day/week/month.</summary>
public partial class HistoryWindow : Window
{
    private readonly HistoryStore _store;

    public HistoryWindow(HistoryStore store)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        InitializeComponent();
        RangeCombo.SelectionChanged += (_, _) => Refresh();
        ExportButton.Click += (_, _) => Export();
        Loaded += (_, _) => Refresh();
    }

    private HistoryRange SelectedRange => RangeCombo.SelectedIndex switch
    {
        1 => HistoryRange.Week,
        2 => HistoryRange.Month,
        _ => HistoryRange.Day,
    };

    private void Refresh()
    {
        var range = SelectedRange;
        var now = DateTimeOffset.UtcNow;
        var summary = _store.Aggregate(TrafficTab.Internet, range, now);
        var (start, end) = HistoryPeriods.For(range, now);
        var hours = _store.GetRange(TrafficTab.Internet, start, end);
        HoursGrid.ItemsSource = hours.Select(h => new HourRow(h)).ToArray();
        TotalsText.Text =
            $"{summary.PeriodStartUtc:yyyy-MM-dd} → {summary.PeriodEndUtcExclusive:yyyy-MM-dd}  " +
            $"Download: {RateFormatter.FormatBytes(summary.DownBytes)}  " +
            $"Upload: {RateFormatter.FormatBytes(summary.UpBytes)}  ({summary.HourCount} hours recorded)";
        StatusText.Text = hours.Count == 0 ? "No traffic recorded in this period yet." : "";
    }

    private void Export()
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "CSV files (*.csv)|*.csv",
            FileName = $"netmon-internet-{SelectedRange.ToString().ToLowerInvariant()}.csv",
        };
        if (dialog.ShowDialog(this) != true) return;
        File.WriteAllText(dialog.FileName, _store.ExportCsv(TrafficTab.Internet, SelectedRange, DateTimeOffset.UtcNow));
        StatusText.Text = $"Exported: {dialog.FileName}";
    }

    private sealed record HourRow(HistoryHour Hour)
    {
        public string HourDisplay => Hour.HourStartUtc.ToString("yyyy-MM-dd HH:mm UTC", CultureInfo.InvariantCulture);
        public string DownDisplay => RateFormatter.FormatBytes(Hour.DownBytes);
        public string UpDisplay => RateFormatter.FormatBytes(Hour.UpBytes);
    }
}
