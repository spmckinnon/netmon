using NetMon.Core;

namespace NetMon.Tests;

public sealed class HistoryStoreTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 27, 10, 15, 30, TimeSpan.Zero); // Sunday, hour 10
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"netmon-history-{Guid.NewGuid():N}.db");
    private readonly HistoryStore _store;

    public HistoryStoreTests() => _store = new HistoryStore(_path);

    public void Dispose()
    {
        _store.Dispose();
        if (File.Exists(_path)) File.Delete(_path);
    }

    private static DateTimeOffset Hour(int y, int mo, int d, int h) => new(y, mo, d, h, 0, 0, TimeSpan.Zero);

    [Fact]
    public void RecordDelta_RollsUpIntoHourBucket_AndAccumulates()
    {
        _store.RecordDelta(TrafficTab.Internet, T0, downBytes: 100, upBytes: 10); // 10:15
        _store.RecordDelta(TrafficTab.Internet, T0.AddMinutes(20), downBytes: 50, upBytes: 5); // same hour

        var rows = _store.GetRange(TrafficTab.Internet, Hour(2026, 12, 27, 10), Hour(2026, 12, 27, 11));
        var row = Assert.Single(rows);
        Assert.Equal(Hour(2026, 12, 27, 10), row.HourStartUtc);
        Assert.Equal(150, row.DownBytes);
        Assert.Equal(15, row.UpBytes);
    }

    [Fact]
    public void RecordDelta_SeparateHours_AndTabs_AreSeparateBuckets()
    {
        _store.RecordDelta(TrafficTab.Internet, Hour(2026, 12, 27, 10).AddMinutes(5), 100, 10);
        _store.RecordDelta(TrafficTab.Internet, Hour(2026, 12, 27, 11).AddMinutes(5), 200, 20);
        _store.RecordDelta(TrafficTab.Lan, Hour(2026, 12, 27, 10).AddMinutes(5), 999, 99);

        var internet = _store.GetRange(TrafficTab.Internet, Hour(2026, 12, 27, 10), Hour(2026, 12, 27, 12));
        Assert.Equal(2, internet.Count);
        Assert.Equal(100, internet[0].DownBytes);
        Assert.Equal(200, internet[1].DownBytes);

        var lan = _store.GetRange(TrafficTab.Lan, Hour(2026, 12, 27, 10), Hour(2026, 12, 27, 12));
        var lanRow = Assert.Single(lan);
        Assert.Equal(999, lanRow.DownBytes);
    }

    [Fact]
    public void RecordInterval_SplitsDeltaAcrossHourBoundaryProportionally()
    {
        // 2s interval 10:59:59 -> 11:00:01, 200 bytes down: 1s in each hour.
        _store.RecordInterval(TrafficTab.Internet, Hour(2026, 12, 27, 10).AddSeconds(3599), Hour(2026, 12, 27, 11).AddSeconds(1), downBytes: 200, upBytes: 20);

        var rows = _store.GetRange(TrafficTab.Internet, Hour(2026, 12, 27, 10), Hour(2026, 12, 27, 12));
        Assert.Equal(2, rows.Count);
        Assert.Equal(100, rows[0].DownBytes);
        Assert.Equal(100, rows[1].DownBytes);
        Assert.Equal(10, rows[0].UpBytes);
        Assert.Equal(10, rows[1].UpBytes);
    }

    [Fact]
    public void GetRange_IsStartInclusive_EndExclusive_AndOrdered()
    {
        _store.RecordDelta(TrafficTab.Internet, Hour(2026, 12, 27, 9).AddMinutes(1), 1, 1);
        _store.RecordDelta(TrafficTab.Internet, Hour(2026, 12, 27, 10).AddMinutes(1), 2, 2);
        _store.RecordDelta(TrafficTab.Internet, Hour(2026, 12, 27, 11).AddMinutes(1), 3, 3);

        var rows = _store.GetRange(TrafficTab.Internet, Hour(2026, 12, 27, 10), Hour(2026, 12, 27, 11));
        var row = Assert.Single(rows);
        Assert.Equal(2, row.DownBytes);
    }

    [Theory]
    [InlineData(HistoryRange.Day, "2026-12-27T00:00:00Z", "2026-12-28T00:00:00Z")]
    [InlineData(HistoryRange.Week, "2026-12-21T00:00:00Z", "2026-12-28T00:00:00Z")] // Mon-Sun ISO week
    [InlineData(HistoryRange.Month, "2026-12-01T00:00:00Z", "2027-01-01T00:00:00Z")]
    public void PeriodFor_ReturnsCalendarPeriodContainingReference(HistoryRange range, string expectedStart, string expectedEnd)
    {
        var (start, end) = HistoryPeriods.For(range, T0); // 2026-12-27 10:15 UTC, a Sunday
        Assert.Equal(DateTimeOffset.Parse(expectedStart, null, System.Globalization.DateTimeStyles.RoundtripKind), start);
        Assert.Equal(DateTimeOffset.Parse(expectedEnd, null, System.Globalization.DateTimeStyles.RoundtripKind), end);
    }

    [Fact]
    public void Aggregate_SumsOnlyHoursInsidePeriod()
    {
        _store.RecordDelta(TrafficTab.Internet, Hour(2026, 12, 26, 23), 1_000, 100); // yesterday: out of Day, in Week
        _store.RecordDelta(TrafficTab.Internet, Hour(2026, 12, 27, 9), 200, 20); // in Day
        _store.RecordDelta(TrafficTab.Internet, Hour(2026, 12, 27, 10), 300, 30); // in Day
        _store.RecordDelta(TrafficTab.Internet, Hour(2026, 12, 28, 0), 5_000, 500); // tomorrow: out of both
        _store.RecordDelta(TrafficTab.Lan, Hour(2026, 12, 27, 10), 9_999, 999); // wrong tab

        var day = _store.Aggregate(TrafficTab.Internet, HistoryRange.Day, T0);
        Assert.Equal(500, day.DownBytes);
        Assert.Equal(50, day.UpBytes);
        Assert.Equal(2, day.HourCount);

        var week = _store.Aggregate(TrafficTab.Internet, HistoryRange.Week, T0);
        Assert.Equal(1_500, week.DownBytes);
        Assert.Equal(150, week.UpBytes);
    }

    [Fact]
    public void ExportCsv_OneRowPerHour_ZeroFillsMissingHours_InternetOnly()
    {
        _store.RecordDelta(TrafficTab.Internet, Hour(2026, 12, 27, 10).AddMinutes(3), 100, 10);
        _store.RecordDelta(TrafficTab.Lan, Hour(2026, 12, 27, 10).AddMinutes(3), 777, 77);

        var csv = _store.ExportCsv(TrafficTab.Internet, Hour(2026, 12, 27, 10), Hour(2026, 12, 27, 13));

        var lines = csv.TrimEnd('\n', '\r').Split('\n').Select(l => l.TrimEnd('\r')).ToArray();
        Assert.Equal(4, lines.Length); // header + 3 hours
        Assert.Equal("hour_start_utc,down_bytes,up_bytes", lines[0]);
        Assert.Equal("2026-12-27T10:00:00Z,100,10", lines[1]);
        Assert.Equal("2026-12-27T11:00:00Z,0,0", lines[2]);
        Assert.Equal("2026-12-27T12:00:00Z,0,0", lines[3]);
    }

    [Fact]
    public void TrafficService_WritesPerSecondDeltasToHistorySink()
    {
        var sink = new RecordingSink();
        var svc = new TrafficService(new FakeSource(), history: sink);
        var t0 = new DateTimeOffset(2026, 12, 27, 10, 59, 59, TimeSpan.Zero);

        svc.Ingest(new[] { Internet(0, 0) }, t0); // baseline
        svc.Ingest(new[] { Internet(sent: 20, received: 200) }, t0.AddSeconds(2)); // straddles 11:00

        Assert.Single(sink.Intervals);
        var (tab, from, to, down, up) = sink.Intervals[0];
        Assert.Equal(TrafficTab.Internet, tab);
        Assert.Equal(t0, from);
        Assert.Equal(t0.AddSeconds(2), to);
        Assert.Equal(200, down);
        Assert.Equal(20, up);
    }

    [Fact]
    public void TrafficService_AndHistoryStore_RollUpAcrossHourBoundary()
    {
        var svc = new TrafficService(new FakeSource(), history: _store);
        var t0 = new DateTimeOffset(2026, 12, 27, 10, 59, 59, TimeSpan.Zero);

        svc.Ingest(new[] { Internet(0, 0) }, t0);
        svc.Ingest(new[] { Internet(sent: 20, received: 200) }, t0.AddSeconds(2));

        var rows = _store.GetRange(TrafficTab.Internet, Hour(2026, 12, 27, 10), Hour(2026, 12, 27, 12));
        Assert.Equal(2, rows.Count);
        Assert.Equal(100, rows[0].DownBytes); // 1 of 2 seconds in hour 10
        Assert.Equal(100, rows[1].DownBytes);
    }

    [Fact]
    public void TrafficService_WithoutHistorySink_StillComputesRates()
    {
        var svc = new TrafficService(new FakeSource());
        svc.Ingest(new[] { Internet(0, 0) }, T0);
        svc.Ingest(new[] { Internet(10, 100) }, T0.AddSeconds(1));
        Assert.Equal(100, svc.CurrentRates.InternetDownloadBytesPerSecond);
    }

    private static AdapterSnapshot Internet(long sent, long received) =>
        new("eth0", "Ethernet", sent, received, HasDefaultGateway: true);

    private sealed class FakeSource : ICounterSource
    {
        public IReadOnlyList<AdapterSnapshot> TakeSnapshot() => Array.Empty<AdapterSnapshot>();
    }

    private sealed class RecordingSink : IHistorySink
    {
        public List<(TrafficTab Tab, DateTimeOffset From, DateTimeOffset To, long Down, long Up)> Intervals { get; } = new();
        public void Record(TrafficTab tab, DateTimeOffset fromUtc, DateTimeOffset toUtc, long downBytes, long upBytes)
            => Intervals.Add((tab, fromUtc, toUtc, downBytes, upBytes));
    }
}
