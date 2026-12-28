using NetMon.Core;

namespace NetMon.Tests;

/// <summary>Issue #7: tray popup buckets are 5-second averages, capped at 120
/// (600s / last 10 minutes), Internet only, independent of the main 4s/300 buckets.</summary>
public sealed class TrayBucketTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 27, 0, 0, 0, TimeSpan.Zero);

    private static AdapterSnapshot Internet(long sent, long received) =>
        new("eth0", "Ethernet", sent, received, HasDefaultGateway: true);

    private static AdapterSnapshot Lan(long sent, long received) =>
        new("lan0", "LAN", sent, received, HasDefaultGateway: false);

    private sealed class FakeSource : ICounterSource
    {
        public IReadOnlyList<AdapterSnapshot> TakeSnapshot() => Array.Empty<AdapterSnapshot>();
    }

    private static TrafficService Service() => new(new FakeSource());

    private static void Feed(TrafficService svc, int samples, Func<int, IReadOnlyList<AdapterSnapshot>> snapshotAt)
    {
        svc.Ingest(snapshotAt(0), T0); // baseline
        for (var i = 1; i <= samples; i++)
            svc.Ingest(snapshotAt(i), T0.AddSeconds(i));
    }

    [Fact]
    public void TrayBuckets_FlushOnFifthSample_AsFiveSecondAverage_InternetOnly()
    {
        var svc = Service();
        // Internet: 1000 B/s down, 100 B/s up. LAN: 2000 B/s down, 200 B/s up (excluded).
        Feed(svc, 4, i => new[] { Internet(100L * i, 1000L * i), Lan(200L * i, 2000L * i) });
        Assert.Empty(svc.GetTrayBuckets()); // not flushed at 4 samples

        svc.Ingest(new[] { Internet(500, 5000), Lan(1000, 10000) }, T0.AddSeconds(5));
        var bucket = Assert.Single(svc.GetTrayBuckets());
        Assert.Equal(1000, bucket.DownloadBytesPerSecond);
        Assert.Equal(100, bucket.UploadBytesPerSecond);
    }

    [Fact]
    public void TrayBuckets_LanOnlyTraffic_FlushesZeroBucket()
    {
        var svc = Service();
        Feed(svc, 5, i => new[] { Lan(200L * i, 2000L * i) });
        Assert.Equal(0, Assert.Single(svc.GetTrayBuckets()).DownloadBytesPerSecond);
    }

    [Fact]
    public void TrayBucketFlushed_RaisedOncePerFiveSamples()
    {
        var svc = Service();
        var flushed = new List<IReadOnlyList<BucketPoint>>();
        svc.TrayBucketFlushed += buckets => flushed.Add(buckets);

        Feed(svc, 9, i => new[] { Internet(100L * i, 1000L * i) });
        Assert.Single(flushed); // 1 flush (5 samples); 4 pending
        Assert.Single(flushed[0]);
    }

    [Fact]
    public void TrayBuckets_CapAtOneHundredTwenty_IndependentOfMainBuckets()
    {
        var svc = Service();
        svc.Ingest(new[] { Internet(0, 0) }, T0);
        for (var i = 1; i <= (TrafficService.MaxBuckets + 1) * 4; i++) // enough flushes for both caps
            svc.Ingest(new[] { Internet(0, 1000L * i) }, T0.AddSeconds(i));

        Assert.Equal(TrafficService.MaxTrayBuckets, svc.GetTrayBuckets().Count);
        Assert.Equal(120, TrafficService.MaxTrayBuckets);
        Assert.Equal(1000, svc.GetTrayBuckets()[^1].DownloadBytesPerSecond);
        Assert.Equal(TrafficService.MaxBuckets, svc.GetBuckets(TrafficTab.Internet).Count);
    }

    [Fact]
    public void TrayBuckets_DoNotDisturbMainFourSecondSchedule()
    {
        var svc = Service();
        Feed(svc, 4, i => new[] { Internet(100L * i, 1000L * i) });
        Assert.Single(svc.GetBuckets(TrafficTab.Internet)); // main flushed at 4s
        Assert.Empty(svc.GetTrayBuckets());                  // tray still pending
    }
}
