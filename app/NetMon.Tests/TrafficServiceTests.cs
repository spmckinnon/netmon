using NetMon.Core;

namespace NetMon.Tests;

public sealed class TrafficServiceTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 27, 0, 0, 0, TimeSpan.Zero);

    private static AdapterSnapshot Internet(long sent, long received, string id = "eth0") =>
        new(id, "Ethernet", sent, received, HasDefaultGateway: true);

    private static AdapterSnapshot Lan(long sent, long received, string id = "lan0") =>
        new(id, "LAN", sent, received, HasDefaultGateway: false);

    private sealed class FakeSource : ICounterSource
    {
        private readonly Queue<IReadOnlyList<AdapterSnapshot>> _queue = new();
        public void Enqueue(params AdapterSnapshot[] snapshot) => _queue.Enqueue(snapshot);
        public IReadOnlyList<AdapterSnapshot> TakeSnapshot() => _queue.Dequeue();
    }

    [Fact]
    public void FirstSnapshot_EstablishesBaseline_ZeroRates()
    {
        var svc = new TrafficService(new FakeSource());
        svc.Ingest(new[] { Internet(1_000, 2_000) }, T0);
        Assert.Equal(0, svc.CurrentRates.InternetDownloadBytesPerSecond);
        Assert.Equal(0, svc.CurrentRates.InternetUploadBytesPerSecond);
    }

    [Fact]
    public void RateDelta_ComputesBytesPerSecondFromCounterDelta()
    {
        var svc = new TrafficService(new FakeSource());
        svc.Ingest(new[] { Internet(sent: 1_000, received: 2_000) }, T0);
        svc.Ingest(new[] { Internet(sent: 1_400, received: 3_000) }, T0.AddSeconds(1));

        Assert.Equal(1_000, svc.CurrentRates.InternetDownloadBytesPerSecond);
        Assert.Equal(400, svc.CurrentRates.InternetUploadBytesPerSecond);
        Assert.Equal(0, svc.CurrentRates.LanDownloadBytesPerSecond);
    }

    [Fact]
    public void RateDelta_DividesByElapsedTime()
    {
        var svc = new TrafficService(new FakeSource());
        svc.Ingest(new[] { Internet(0, 0) }, T0);
        svc.Ingest(new[] { Internet(500, 2_000) }, T0.AddSeconds(2));
        Assert.Equal(1_000, svc.CurrentRates.InternetDownloadBytesPerSecond);
        Assert.Equal(250, svc.CurrentRates.InternetUploadBytesPerSecond);
    }

    [Fact]
    public void CounterReset_DeltaIsNewValue()
    {
        var svc = new TrafficService(new FakeSource());
        svc.Ingest(new[] { Internet(sent: 5_000, received: 9_000) }, T0);
        svc.Ingest(new[] { Internet(sent: 300, received: 700) }, T0.AddSeconds(1));
        Assert.Equal(700, svc.CurrentRates.InternetDownloadBytesPerSecond);
        Assert.Equal(300, svc.CurrentRates.InternetUploadBytesPerSecond);
    }

    [Fact]
    public void Classification_GatewayIsInternet_NoGatewayIsLan()
    {
        var svc = new TrafficService(new FakeSource());
        svc.Ingest(new[] { Internet(0, 0), Lan(0, 0) }, T0);
        svc.Ingest(new[] { Internet(100, 1_000), Lan(200, 2_000) }, T0.AddSeconds(1));
        Assert.Equal(1_000, svc.CurrentRates.InternetDownloadBytesPerSecond);
        Assert.Equal(100, svc.CurrentRates.InternetUploadBytesPerSecond);
        Assert.Equal(2_000, svc.CurrentRates.LanDownloadBytesPerSecond);
        Assert.Equal(200, svc.CurrentRates.LanUploadBytesPerSecond);
    }

    [Fact]
    public void MultipleInternetAdapters_Sum()
    {
        var svc = new TrafficService(new FakeSource());
        svc.Ingest(new[] { Internet(0, 0, "a"), Internet(0, 0, "b") }, T0);
        svc.Ingest(new[] { Internet(0, 100, "a"), Internet(0, 200, "b") }, T0.AddSeconds(1));
        Assert.Equal(300, svc.CurrentRates.InternetDownloadBytesPerSecond);
    }

    [Fact]
    public void Bucket_FlushesAfterFourSamples_AsAverage()
    {
        var svc = new TrafficService(new FakeSource());
        var flushes = new List<IReadOnlyList<BucketPoint>>();
        svc.BucketFlushed += (tab, b) => { if (tab == TrafficTab.Internet) flushes.Add(b); };

        // Baseline, then 4 polls with download deltas 100, 300, 100, 300 -> avg 200.
        svc.Ingest(new[] { Internet(0, 0) }, T0);
        long received = 0;
        var deltas = new long[] { 100, 300, 100, 300 };
        for (var i = 0; i < deltas.Length; i++)
        {
            received += deltas[i];
            svc.Ingest(new[] { Internet(0, received) }, T0.AddSeconds(1 + i));
        }
        Assert.Single(flushes);
        var bucket = Assert.Single(svc.Buckets);
        Assert.Equal(200, bucket.DownloadBytesPerSecond);
        Assert.Equal(0, bucket.UploadBytesPerSecond);
        Assert.Equal(T0.AddSeconds(1), bucket.BucketStartUtc);
    }

    [Fact]
    public void Bucket_DoesNotFlushBeforeFourSamples()
    {
        var svc = new TrafficService(new FakeSource());
        svc.Ingest(new[] { Internet(0, 0) }, T0);
        long received = 0;
        for (var i = 0; i < 3; i++)
        {
            received += 100;
            svc.Ingest(new[] { Internet(0, received) }, T0.AddSeconds(1 + i));
        }
        Assert.Empty(svc.Buckets);
    }

    [Fact]
    public void Buckets_CappedAtMax_OldestDropped()
    {
        var svc = new TrafficService(new FakeSource());
        svc.Ingest(new[] { Internet(0, 0) }, T0);
        long received = 0;
        // MaxBuckets+1 flushes (4 samples each), constant 100 B/s.
        for (var i = 1; i <= (TrafficService.MaxBuckets + 1) * 4; i++)
        {
            received += 100;
            svc.Ingest(new[] { Internet(0, received) }, T0.AddSeconds(i));
        }
        Assert.Equal(TrafficService.MaxBuckets, svc.Buckets.Count);
        Assert.Equal(T0.AddSeconds(5), svc.Buckets[0].BucketStartUtc); // first flush (t+1..t+4) dropped
    }

    [Fact]
    public void SessionTotals_StartAtZero_AndBaselineAloneAddsNothing()
    {
        var svc = new TrafficService(new FakeSource());
        Assert.Equal(new SessionTotals(0, 0, 0, 0), svc.SessionTotals);
        svc.Ingest(new[] { Internet(1_000, 2_000) }, T0);
        Assert.Equal(new SessionTotals(0, 0, 0, 0), svc.SessionTotals);
    }

    [Fact]
    public void SessionTotals_AccumulateDeltas_PerTab()
    {
        var svc = new TrafficService(new FakeSource());
        svc.Ingest(new[] { Internet(0, 0), Lan(0, 0) }, T0);
        svc.Ingest(new[] { Internet(100, 1_000), Lan(200, 2_000) }, T0.AddSeconds(1));
        svc.Ingest(new[] { Internet(300, 1_500), Lan(250, 2_100) }, T0.AddSeconds(2));
        Assert.Equal(new SessionTotals(1_500, 300, 2_100, 250), svc.SessionTotals);
    }

    [Fact]
    public void SessionTotals_CounterReset_CountsNewValueAlone()
    {
        var svc = new TrafficService(new FakeSource());
        svc.Ingest(new[] { Internet(sent: 5_000, received: 9_000) }, T0);
        svc.Ingest(new[] { Internet(sent: 300, received: 700) }, T0.AddSeconds(1));
        Assert.Equal(new SessionTotals(700, 300, 0, 0), svc.SessionTotals);
    }

    [Fact]
    public void ResetSession_ZeroesTotals_OnlyFromLastSeenCounters()
    {
        var svc = new TrafficService(new FakeSource());
        svc.Ingest(new[] { Internet(0, 0) }, T0);
        svc.Ingest(new[] { Internet(100, 1_000) }, T0.AddSeconds(1));
        svc.ResetSession();
        Assert.Equal(new SessionTotals(0, 0, 0, 0), svc.SessionTotals);
        // Next delta measured from last seen (1000/100), not from zero.
        svc.Ingest(new[] { Internet(150, 1_500) }, T0.AddSeconds(2));
        Assert.Equal(new SessionTotals(500, 50, 0, 0), svc.SessionTotals);
    }

    [Fact]
    public void ResetSession_DoesNotChangeCurrentRatesOrBuckets()
    {
        var svc = new TrafficService(new FakeSource());
        svc.Ingest(new[] { Internet(0, 0) }, T0);
        long received = 0;
        for (var i = 1; i <= 4; i++)
        {
            received += 100;
            svc.Ingest(new[] { Internet(0, received) }, T0.AddSeconds(i));
        }
        Assert.Single(svc.Buckets);
        var ratesBefore = svc.CurrentRates;
        svc.ResetSession();
        Assert.Equal(ratesBefore, svc.CurrentRates);
        Assert.Single(svc.Buckets);
        Assert.Equal(new SessionTotals(0, 0, 0, 0), svc.SessionTotals);
    }

    [Fact]
    public void PollOnce_UsesInjectedSourceAndClock()
    {
        var source = new FakeSource();
        source.Enqueue(Internet(0, 0));
        source.Enqueue(Internet(0, 1_000));
        var now = T0;
        var svc = new TrafficService(source, () => now);
        svc.PollOnce();
        now = T0.AddSeconds(1);
        svc.PollOnce();
        Assert.Equal(1_000, svc.CurrentRates.InternetDownloadBytesPerSecond);
    }
}
