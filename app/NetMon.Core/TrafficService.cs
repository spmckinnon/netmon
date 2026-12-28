namespace NetMon.Core;

/// <summary>Instantaneous (per-poll) rates, bytes per second, summed per tab.</summary>
public sealed record TrafficRates(
    double InternetDownloadBytesPerSecond,
    double InternetUploadBytesPerSecond,
    double LanDownloadBytesPerSecond,
    double LanUploadBytesPerSecond);

/// <summary>Session totals: bytes transferred since app start (or last manual
/// reset), accumulated from counter deltas, summed per tab. Separate from
/// history; reset touches these only.</summary>
public sealed record SessionTotals(
    long InternetDownloadBytes,
    long InternetUploadBytes,
    long LanDownloadBytes,
    long LanUploadBytes);

/// <summary>One flushed 4-second bucket: the average rate over its samples.
/// The main graph keeps the last 30 buckets (120 seconds).</summary>
public sealed record BucketPoint(
    DateTimeOffset BucketStartUtc,
    double DownloadBytesPerSecond,
    double UploadBytesPerSecond);

/// <summary>
/// Polls counter snapshots, computes rate = counter delta / elapsed time, and
/// flushes 4-second average buckets for the main graph.
///
/// Pure and synchronous via <see cref="Ingest"/>; <see cref="PollOnce"/> and
/// <see cref="Start"/> are thin wrappers over an injected <see cref="ICounterSource"/>.
/// Numbers update on every poll; buckets (and therefore the graph) only on flush.
/// </summary>
public sealed class TrafficService
{
    public const int BucketSeconds = 4;
    public const int MaxBuckets = 300; // 300 x 4s = 1200s (last 20 minutes)

    /// <summary>Tray popup window (#7): 5-second averages, 120 points = last 10 minutes.
    /// Internet only, on its own schedule independent of the main 4s/300 buckets.</summary>
    public const int TrayBucketSeconds = 5;
    public const int MaxTrayBuckets = 120; // 120 x 5s = 600s window

    private readonly ICounterSource _source;
    private readonly Func<DateTimeOffset> _clock;
    private readonly IHistorySink? _history;
    private readonly Func<string?>? _lanAdapterIdProvider;
    private string? _lanAdapterIdOverride;
    private readonly string? _internetAdapterId;
    private readonly Dictionary<string, (AdapterSnapshot Snapshot, DateTimeOffset AtUtc)> _previous = new();

    private readonly Dictionary<TrafficTab, BucketState> _bucketStates = new()
    {
        [TrafficTab.Internet] = new(),
        [TrafficTab.Lan] = new(),
    };
    private long _sessionInternetDown, _sessionInternetUp, _sessionLanDown, _sessionLanUp;
    private DateTimeOffset? _bucketStartUtc;
    private readonly BucketState _trayState = new();
    private DateTimeOffset? _trayBucketStartUtc;

    private CancellationTokenSource? _cts;
    private Task? _pollTask;
    private int _pollIntervalSeconds = 1;

    /// <param name="internetAdapterId">Explicit first-run pick: that adapter is
    /// Internet, in addition to the LAN-override / gateway classification of
    /// every other adapter. Null = auto-detect only.</param>
    public TrafficService(ICounterSource source, Func<DateTimeOffset>? clock = null,
        IHistorySink? history = null, Func<string?>? lanAdapterIdProvider = null,
        string? internetAdapterId = null)
    {
        _source = source ?? throw new ArgumentNullException(nameof(source));
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
        _history = history;
        _lanAdapterIdProvider = lanAdapterIdProvider;
        _internetAdapterId = internetAdapterId;
    }

    /// <summary>Current LAN override in effect: the provider's value when one was
    /// supplied (e.g. a settings store, read live on every poll), else the value
    /// set via <see cref="SetLanAdapterId"/>. Null = auto-detect by gateway.</summary>
    public string? LanAdapterIdOverride => _lanAdapterIdProvider?.Invoke() ?? _lanAdapterIdOverride;

    /// <summary>Change the LAN adapter. Applies on the next <see cref="Ingest"/> —
    /// baselines are kept, so the next delta is reclassified, not dropped.
    /// When a provider was supplied, prefer changing the provider's source
    /// (e.g. <see cref="SettingsStore.LanAdapterId"/>) instead.</summary>
    public void SetLanAdapterId(string? lanAdapterId) => _lanAdapterIdOverride = lanAdapterId;

    public TrafficRates CurrentRates { get; private set; } = new(0, 0, 0, 0);

    /// <summary>Flushed buckets for <paramref name="tab"/>, oldest first, at most
    /// <see cref="MaxBuckets"/>. Tabs accumulate and flush independently.</summary>
    public IReadOnlyList<BucketPoint> GetBuckets(TrafficTab tab) => _bucketStates[tab].Buckets.ToArray();

    /// <summary>Flushed buckets (legacy alias for <see cref="GetBuckets(TrafficTab.Internet)"/>).</summary>
    public IReadOnlyList<BucketPoint> Buckets => GetBuckets(TrafficTab.Internet);

    /// <summary>Flushed 5-second Internet buckets for the tray popup, oldest first,
    /// at most <see cref="MaxTrayBuckets"/> (last 10 minutes).</summary>
    public IReadOnlyList<BucketPoint> GetTrayBuckets() => _trayState.Buckets.ToArray();

    /// <summary>Bytes since app start or last <see cref="ResetSession"/>, per tab.</summary>
    public SessionTotals SessionTotals => new(
        _sessionInternetDown, _sessionInternetUp, _sessionLanDown, _sessionLanUp);

    /// <summary>Zeroes session totals only: rates, buckets, and last-seen
    /// counters are untouched, so the next delta is measured from the last poll.</summary>
    public void ResetSession()
    {
        _sessionInternetDown = _sessionInternetUp = _sessionLanDown = _sessionLanUp = 0;
        SessionReset?.Invoke(SessionTotals);
    }

    /// <summary>Raised by <see cref="ResetSession"/> so the UI zeroes immediately.</summary>
    public event Action<SessionTotals>? SessionReset;

    /// <summary>Raised once per poll, before any bucket flush.</summary>
    public event Action<TrafficRates>? RatesUpdated;

    /// <summary>Raised only when a 4-second bucket flushes (graph redraw trigger),
    /// once per tab, Internet first.</summary>
    public event Action<TrafficTab, IReadOnlyList<BucketPoint>>? BucketFlushed;

    /// <summary>Raised only when a 5-second tray (Internet) bucket flushes.</summary>
    public event Action<IReadOnlyList<BucketPoint>>? TrayBucketFlushed;

    public void PollOnce() => Ingest(_source.TakeSnapshot(), _clock());

    /// <summary>Background polling every <paramref name="intervalSeconds"/> seconds
    /// (clamped to 1..10). No-op if already running at that interval; restarts if
    /// the interval changed. Polls immediately, then waits.</summary>
    public void Start(int intervalSeconds = 1)
    {
        var interval = Math.Clamp(intervalSeconds, 1, 10);
        if (_pollTask is { IsCompleted: false })
        {
            if (_pollIntervalSeconds == interval) return;
            Stop();
        }
        _pollIntervalSeconds = interval;
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        _pollTask = Task.Run(async () =>
        {
            while (!ct.IsCancellationRequested)
            {
                try { PollOnce(); } catch { /* transient adapter errors: keep polling */ }
                try { await Task.Delay(TimeSpan.FromSeconds(interval), ct).ConfigureAwait(false); }
                catch (OperationCanceledException) { break; }
            }
        }, ct);
    }

    public void Stop()
    {
        _cts?.Cancel();
        _cts = null;
    }

    public void Ingest(IReadOnlyList<AdapterSnapshot> snapshots, DateTimeOffset nowUtc)
    {
        if (snapshots is null) throw new ArgumentNullException(nameof(snapshots));

        double internetDown = 0, internetUp = 0, lanDown = 0, lanUp = 0;
        var hadRate = false;

        foreach (var snapshot in snapshots)
        {
            if (!_previous.TryGetValue(snapshot.Id, out var prev))
            {
                // First sighting: establish a baseline, no rate yet.
                _previous[snapshot.Id] = (snapshot, nowUtc);
                continue;
            }

            var dt = (nowUtc - prev.AtUtc).TotalSeconds;
            if (dt <= 0)
            {
                _previous[snapshot.Id] = (snapshot, nowUtc);
                continue;
            }

            // Counter reset (went backwards): delta is the new value alone.
            var downDelta = snapshot.BytesReceived < prev.Snapshot.BytesReceived
                ? snapshot.BytesReceived
                : snapshot.BytesReceived - prev.Snapshot.BytesReceived;
            var upDelta = snapshot.BytesSent < prev.Snapshot.BytesSent
                ? snapshot.BytesSent
                : snapshot.BytesSent - prev.Snapshot.BytesSent;

            var downRate = downDelta / dt;
            var upRate = upDelta / dt;
            hadRate = true;
            // The first-run pick only promotes that one adapter to Internet;
            // every other adapter still uses the LAN override / gateway rule.
            var isInternet = (_internetAdapterId is not null
                    && snapshot.Id.Equals(_internetAdapterId, StringComparison.OrdinalIgnoreCase))
                || TabClassifier.Classify(snapshot, LanAdapterIdOverride) == TrafficTab.Internet;
            var tab = isInternet ? TrafficTab.Internet : TrafficTab.Lan;
            _history?.Record(tab, prev.AtUtc, nowUtc, downDelta, upDelta);
            if (isInternet)
            {
                internetDown += downRate; internetUp += upRate;
                _sessionInternetDown += downDelta; _sessionInternetUp += upDelta;
            }
            else
            {
                lanDown += downRate; lanUp += upRate;
                _sessionLanDown += downDelta; _sessionLanUp += upDelta;
            }

            _previous[snapshot.Id] = (snapshot, nowUtc);
        }

        CurrentRates = new TrafficRates(internetDown, internetUp, lanDown, lanUp);
        RatesUpdated?.Invoke(CurrentRates);

        // Bucket both tabs on the same 4-second schedule (idle tab flushes zeros),
        // so each tab's graph timeline stays aligned and never borrows the other's
        // traffic. Only bucket when at least one adapter produced a rate this poll.
        if (hadRate)
        {
            _bucketStartUtc ??= nowUtc;
            _bucketStates[TrafficTab.Internet].Add(internetDown, internetUp);
            _bucketStates[TrafficTab.Lan].Add(lanDown, lanUp);

            if (_bucketStates[TrafficTab.Internet].SampleCount >= BucketSeconds ||
                (nowUtc - _bucketStartUtc.Value).TotalSeconds >= BucketSeconds)
            {
                FlushBuckets();
            }

            // Tray popup: separate 5s/Internet-only accumulation, flushed on its own schedule.
            _trayBucketStartUtc ??= nowUtc;
            _trayState.Add(internetDown, internetUp);
            if (_trayState.SampleCount >= TrayBucketSeconds ||
                (nowUtc - _trayBucketStartUtc.Value).TotalSeconds >= TrayBucketSeconds)
            {
                FlushTrayBuckets();
            }
        }
    }

    private void FlushBuckets()
    {
        var start = _bucketStartUtc ?? DateTimeOffset.UtcNow;
        foreach (var tab in new[] { TrafficTab.Internet, TrafficTab.Lan })
        {
            var state = _bucketStates[tab];
            if (state.SampleCount == 0) continue;
            state.Buckets.Enqueue(new BucketPoint(start, state.AverageDown, state.AverageUp));
            while (state.Buckets.Count > MaxBuckets) state.Buckets.Dequeue();
            state.Reset();
            BucketFlushed?.Invoke(tab, state.Buckets.ToArray());
        }
        _bucketStartUtc = null;
    }

    private void FlushTrayBuckets()
    {
        if (_trayState.SampleCount == 0) { _trayBucketStartUtc = null; return; }
        _trayState.Buckets.Enqueue(new BucketPoint(_trayBucketStartUtc ?? DateTimeOffset.UtcNow,
            _trayState.AverageDown, _trayState.AverageUp));
        while (_trayState.Buckets.Count > MaxTrayBuckets) _trayState.Buckets.Dequeue();
        _trayState.Reset();
        _trayBucketStartUtc = null;
        TrayBucketFlushed?.Invoke(_trayState.Buckets.ToArray());
    }
    private sealed class BucketState
    {
        public Queue<BucketPoint> Buckets { get; } = new();
        public int SampleCount { get; private set; }
        public double AverageDown => SampleCount == 0 ? 0 : _downSum / SampleCount;
        public double AverageUp => SampleCount == 0 ? 0 : _upSum / SampleCount;
        private double _downSum, _upSum;

        public void Add(double down, double up) { _downSum += down; _upSum += up; SampleCount++; }
        public void Reset() { _downSum = 0; _upSum = 0; SampleCount = 0; }
    }
}
