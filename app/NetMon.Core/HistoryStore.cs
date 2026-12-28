using System.Globalization;
using System.Text;
using Microsoft.Data.Sqlite;

namespace NetMon.Core;

public enum HistoryRange { Day, Week, Month }

/// <summary>Calendar period (UTC) for a <see cref="HistoryRange"/> containing a reference instant.
/// Day = UTC calendar day; Week = ISO week Monday–Sunday; Month = UTC calendar month.</summary>
public static class HistoryPeriods
{
    public static (DateTimeOffset StartUtc, DateTimeOffset EndUtcExclusive) For(HistoryRange range, DateTimeOffset referenceUtc)
    {
        var utc = referenceUtc.UtcDateTime;
        return range switch
        {
            HistoryRange.Day => (new DateTimeOffset(utc.Date, TimeSpan.Zero),
                                 new DateTimeOffset(utc.Date.AddDays(1), TimeSpan.Zero)),
            HistoryRange.Week => Week(utc),
            HistoryRange.Month => (new DateTimeOffset(new DateTime(utc.Year, utc.Month, 1), TimeSpan.Zero),
                                   new DateTimeOffset(new DateTime(utc.Year, utc.Month, 1).AddMonths(1), TimeSpan.Zero)),
            _ => throw new ArgumentOutOfRangeException(nameof(range)),
        };
    }

    private static (DateTimeOffset, DateTimeOffset) Week(DateTime utc)
    {
        // Days since Monday (Sunday = 6).
        var daysSinceMonday = ((int)utc.DayOfWeek + 6) % 7;
        var start = utc.Date.AddDays(-daysSinceMonday);
        return (new DateTimeOffset(start, TimeSpan.Zero), new DateTimeOffset(start.AddDays(7), TimeSpan.Zero));
    }
}

public sealed record HistoryHour(DateTimeOffset HourStartUtc, long DownBytes, long UpBytes);

public sealed record HistoryPeriodSummary(
    HistoryRange Range,
    DateTimeOffset PeriodStartUtc,
    DateTimeOffset PeriodEndUtcExclusive,
    long DownBytes,
    long UpBytes,
    int HourCount);

/// <summary>Receives per-poll byte deltas so hourly history is written by the service loop,
/// not by any window. <see cref="HistoryStore"/> is the SQLite implementation.</summary>
public interface IHistorySink
{
    void Record(TrafficTab tab, DateTimeOffset fromUtc, DateTimeOffset toUtc, long downBytes, long upBytes);
}

/// <summary>
/// Hourly history in local SQLite, kept forever:
/// <c>history(tab, hour_start_utc, down_bytes, up_bytes)</c>, PK (tab, hour_start_utc).
/// Hours are stored as Unix epoch seconds (UTC, hour-aligned) so ranges sort/compare numerically.
/// Tab-aware: both Internet and LAN buckets are stored identically and shown on their own tabs.
/// </summary>
public sealed class HistoryStore : IHistorySink, IDisposable
{
    private readonly string _connectionString;
    private readonly object _lock = new();
    private bool _disposed;

    public HistoryStore(string dbPath)
    {
        if (string.IsNullOrWhiteSpace(dbPath)) throw new ArgumentException("Path required.", nameof(dbPath));
        var dir = Path.GetDirectoryName(Path.GetFullPath(dbPath));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        _connectionString = new SqliteConnectionStringBuilder { DataSource = dbPath, Pooling = false }.ToString();
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS history (
                tab TEXT NOT NULL,
                hour_start_utc INTEGER NOT NULL,
                down_bytes INTEGER NOT NULL,
                up_bytes INTEGER NOT NULL,
                PRIMARY KEY (tab, hour_start_utc)
            );
            """;
        cmd.ExecuteNonQuery();
    }

    public void Record(TrafficTab tab, DateTimeOffset fromUtc, DateTimeOffset toUtc, long downBytes, long upBytes) =>
        RecordInterval(tab, fromUtc, toUtc, downBytes, upBytes);

    /// <summary>Attributes a delta to the hour(s) it accrued over, splitting proportionally
    /// by elapsed time when an interval straddles an hour boundary.</summary>
    public void RecordInterval(TrafficTab tab, DateTimeOffset fromUtc, DateTimeOffset toUtc, long downBytes, long upBytes)
    {
        if (toUtc <= fromUtc) { RecordDelta(tab, toUtc, downBytes, upBytes); return; }
        var totalSeconds = (toUtc - fromUtc).TotalSeconds;
        var cursor = fromUtc;
        while (cursor < toUtc)
        {
            var hourEnd = FloorToHour(cursor).AddHours(1);
            var segmentEnd = hourEnd < toUtc ? hourEnd : toUtc;
            var fraction = (segmentEnd - cursor).TotalSeconds / totalSeconds;
            var segmentDown = (long)Math.Round(downBytes * fraction, MidpointRounding.AwayFromZero);
            var segmentUp = (long)Math.Round(upBytes * fraction, MidpointRounding.AwayFromZero);
            AddToHour(tab, FloorToHour(cursor), segmentDown, segmentUp);
            cursor = segmentEnd;
        }
    }

    public void RecordDelta(TrafficTab tab, DateTimeOffset atUtc, long downBytes, long upBytes) =>
        AddToHour(tab, FloorToHour(atUtc), downBytes, upBytes);

    private void AddToHour(TrafficTab tab, DateTimeOffset hourStartUtc, long downBytes, long upBytes)
    {
        if (downBytes == 0 && upBytes == 0) return;
        lock (_lock)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO history (tab, hour_start_utc, down_bytes, up_bytes)
                VALUES ($tab, $hour, $down, $up)
                ON CONFLICT (tab, hour_start_utc) DO UPDATE SET
                    down_bytes = down_bytes + excluded.down_bytes,
                    up_bytes = up_bytes + excluded.up_bytes;
                """;
            cmd.Parameters.AddWithValue("$tab", tab.ToString());
            cmd.Parameters.AddWithValue("$hour", hourStartUtc.ToUnixTimeSeconds());
            cmd.Parameters.AddWithValue("$down", downBytes);
            cmd.Parameters.AddWithValue("$up", upBytes);
            cmd.ExecuteNonQuery();
        }
    }

    /// <summary>Buckets with hour_start &gt;= <paramref name="startUtc"/> and &lt; <paramref name="endUtcExclusive"/>, oldest first.</summary>
    public IReadOnlyList<HistoryHour> GetRange(TrafficTab tab, DateTimeOffset startUtc, DateTimeOffset endUtcExclusive)
    {
        lock (_lock)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT hour_start_utc, down_bytes, up_bytes FROM history
                WHERE tab = $tab AND hour_start_utc >= $start AND hour_start_utc < $end
                ORDER BY hour_start_utc;
                """;
            cmd.Parameters.AddWithValue("$tab", tab.ToString());
            cmd.Parameters.AddWithValue("$start", FloorToHour(startUtc).ToUnixTimeSeconds());
            cmd.Parameters.AddWithValue("$end", endUtcExclusive.ToUnixTimeSeconds());
            var rows = new List<HistoryHour>();
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
                rows.Add(new HistoryHour(DateTimeOffset.FromUnixTimeSeconds(reader.GetInt64(0)), reader.GetInt64(1), reader.GetInt64(2)));
            return rows;
        }
    }

    public HistoryPeriodSummary Aggregate(TrafficTab tab, HistoryRange range, DateTimeOffset referenceUtc)
    {
        var (start, end) = HistoryPeriods.For(range, referenceUtc);
        lock (_lock)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT COALESCE(SUM(down_bytes),0), COALESCE(SUM(up_bytes),0), COUNT(*)
                FROM history
                WHERE tab = $tab AND hour_start_utc >= $start AND hour_start_utc < $end;
                """;
            cmd.Parameters.AddWithValue("$tab", tab.ToString());
            cmd.Parameters.AddWithValue("$start", start.ToUnixTimeSeconds());
            cmd.Parameters.AddWithValue("$end", end.ToUnixTimeSeconds());
            using var reader = cmd.ExecuteReader();
            reader.Read();
            return new HistoryPeriodSummary(range, start, end, reader.GetInt64(0), reader.GetInt64(1), reader.GetInt32(2));
        }
    }

    /// <summary>CSV with header <c>hour_start_utc,down_bytes,up_bytes</c> and exactly one row per
    /// hour in [start, end) — missing hours are zero-filled.</summary>
    public string ExportCsv(TrafficTab tab, DateTimeOffset startUtc, DateTimeOffset endUtcExclusive)
    {
        var stored = GetRange(tab, startUtc, endUtcExclusive).ToDictionary(r => r.HourStartUtc, r => r);
        var sb = new StringBuilder();
        sb.AppendLine("hour_start_utc,down_bytes,up_bytes");
        for (var hour = FloorToHour(startUtc); hour < endUtcExclusive; hour = hour.AddHours(1))
        {
            var row = stored.GetValueOrDefault(hour);
            sb.Append(hour.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture))
              .Append(',').Append(row?.DownBytes ?? 0)
              .Append(',').Append(row?.UpBytes ?? 0)
              .AppendLine();
        }
        return sb.ToString();
    }

    public string ExportCsv(TrafficTab tab, HistoryRange range, DateTimeOffset referenceUtc)
    {
        var (start, end) = HistoryPeriods.For(range, referenceUtc);
        return ExportCsv(tab, start, end);
    }

    public void Dispose() => _disposed = true;

    private SqliteConnection Open()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(HistoryStore));
        var conn = new SqliteConnection(_connectionString);
        conn.Open();
        return conn;
    }

    public static DateTimeOffset FloorToHour(DateTimeOffset utc) =>
        new(utc.UtcDateTime.Date.AddHours(utc.UtcDateTime.Hour), TimeSpan.Zero);
}
