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
    public const int MaxBuckets = 30; // 30 x 4s = 120s window

    private readonly ICounterSource _source;
    private readonly Func<DateTimeOffset> _clock;
    private readonly IHistorySink? _history;
    private readonly Func<string?>? _lanAdapterIdProvider;
    private string? _lanAdapterIdOverride;
    private readonly string? _internetAdapterId;
    private readonly Dictionary<string, (AdapterSnapshot Snapshot, DateTimeOffset AtUtc)> _previous = new();

    private readonly Queue<BucketPoint> _buckets = new();
    private long _sessionInternetDown, _sessionInternetUp, _sessionLanDown, _sessionLanUp;
    private double _bucketDownSum;
    private double _bucketUpSum;
    private int _bucketSampleCount;
    private DateTimeOffset? _bucketStartUtc;

    private CancellationTokenSource? _cts;
    private Task? _pollTask;

    /// <param name="internetAdapterId">Explicit first-run pick: that adapter is
    /// Internet and every other adapter is LAN, regardless of gateway. Null =
    /// auto-detect by default gateway / LAN override.</param>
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

    /// <summary>Flushed buckets, oldest first, at most <see cref="MaxBuckets"/>.</summary>
    public IReadOnlyList<BucketPoint> Buckets => _buckets.ToArray();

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

    /// <summary>Raised only when a 4-second bucket flushes (graph redraw trigger).</summary>
    public event Action<IReadOnlyList<BucketPoint>>? BucketFlushed;

    public void PollOnce() => Ingest(_source.TakeSnapshot(), _clock());

    /// <summary>Background 1-second polling. No-op if already running.</summary>
    public void Start()
    {
        if (_pollTask is { IsCompleted: false }) return;
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        _pollTask = Task.Run(async () =>
        {
            while (!ct.IsCancellationRequested)
            {
                try { PollOnce(); } catch { /* transient adapter errors: keep polling */ }
                try { await Task.Delay(TimeSpan.FromSeconds(1), ct).ConfigureAwait(false); }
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
            _history?.Record(TabClassifier.Classify(snapshot, LanAdapterIdOverride), prev.AtUtc, nowUtc, downDelta, upDelta);
            var isInternet = _internetAdapterId is not null
                ? snapshot.Id.Equals(_internetAdapterId, StringComparison.OrdinalIgnoreCase)
                : TabClassifier.Classify(snapshot, LanAdapterIdOverride) == TrafficTab.Internet;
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

        // Bucket Internet rates (main graph is Internet-only for this issue;
        // LAN bucketing rides the same flush seam in a later ticket).
        // Only bucket when at least one adapter produced a rate this poll.
        if (hadRate)
        {
            _bucketStartUtc ??= nowUtc;
            _bucketDownSum += internetDown;
            _bucketUpSum += internetUp;
            _bucketSampleCount++;

            if (_bucketSampleCount >= BucketSeconds ||
                (nowUtc - _bucketStartUtc.Value).TotalSeconds >= BucketSeconds)
            {
                FlushBucket();
            }
        }
    }

    private void FlushBucket()
    {
        if (_bucketSampleCount == 0) return;
        _buckets.Enqueue(new BucketPoint(
            _bucketStartUtc ?? DateTimeOffset.UtcNow,
            _bucketDownSum / _bucketSampleCount,
            _bucketUpSum / _bucketSampleCount));
        while (_buckets.Count > MaxBuckets) _buckets.Dequeue();
        _bucketDownSum = 0;
        _bucketUpSum = 0;
        _bucketSampleCount = 0;
        _bucketStartUtc = null;
        BucketFlushed?.Invoke(_buckets.ToArray());
    }
}
