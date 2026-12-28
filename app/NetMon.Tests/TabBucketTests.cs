using NetMon.Core;

namespace NetMon.Tests;

/// <summary>Issue #5: Live buckets are tab-aware. LAN and Internet flush on the
/// same 4-second schedule but never mix; multiple adapters sum within a tab.</summary>
public sealed class TabBucketTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 27, 0, 0, 0, TimeSpan.Zero);

    private static AdapterSnapshot Internet(long sent, long received, string id = "eth0") =>
        new(id, "Ethernet", sent, received, HasDefaultGateway: true);

    private static AdapterSnapshot Lan(long sent, long received, string id = "lan0") =>
        new(id, "LAN", sent, received, HasDefaultGateway: false);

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
    public void Buckets_AreTabAware_InternetAndLanNeverMix()
    {
        var svc = Service();
        // Internet: 1000 B/s down, 100 B/s up. LAN: 2000 B/s down, 200 B/s up.
        Feed(svc, 4, i => new[]
        {
            Internet(sent: 100L * i, received: 1000L * i),
            Lan(sent: 200L * i, received: 2000L * i),
        });

        var internet = Assert.Single(svc.GetBuckets(TrafficTab.Internet));
        Assert.Equal(1000, internet.DownloadBytesPerSecond);
        Assert.Equal(100, internet.UploadBytesPerSecond);

        var lan = Assert.Single(svc.GetBuckets(TrafficTab.Lan));
        Assert.Equal(2000, lan.DownloadBytesPerSecond);
        Assert.Equal(200, lan.UploadBytesPerSecond);
    }

    [Fact]
    public void Buckets_LegacyProperty_IsInternet()
    {
        var svc = Service();
        Feed(svc, 4, i => new[] { Internet(0, 1000L * i), Lan(0, 2000L * i) });
        Assert.Equal(svc.GetBuckets(TrafficTab.Internet), svc.Buckets);
        Assert.Equal(1000, Assert.Single(svc.Buckets).DownloadBytesPerSecond);
    }

    [Fact]
    public void Buckets_LanOnlyTraffic_FlushesZeroInternetBucket()
    {
        var svc = Service();
        Feed(svc, 4, i => new[] { Lan(sent: 0, received: 2000L * i) });

        Assert.Equal(0, Assert.Single(svc.GetBuckets(TrafficTab.Internet)).DownloadBytesPerSecond);
        Assert.Equal(2000, Assert.Single(svc.GetBuckets(TrafficTab.Lan)).DownloadBytesPerSecond);
    }

    [Fact]
    public void Buckets_MultipleLanAdapters_SumWithinLanTabOnly()
    {
        var svc = Service();
        Feed(svc, 4, i => new[]
        {
            Internet(0, 1000L * i),
            Lan(0, 100L * i, "lan-a"),
            Lan(0, 200L * i, "lan-b"),
        });

        Assert.Equal(300, Assert.Single(svc.GetBuckets(TrafficTab.Lan)).DownloadBytesPerSecond);
        Assert.Equal(1000, Assert.Single(svc.GetBuckets(TrafficTab.Internet)).DownloadBytesPerSecond);
    }

    [Fact]
    public void BucketFlushed_CarriesTab_ForEachTab()
    {
        var svc = Service();
        var flushedTabs = new List<TrafficTab>();
        svc.BucketFlushed += (tab, _) => flushedTabs.Add(tab);

        Feed(svc, 4, i => new[] { Internet(0, 1000L * i), Lan(0, 2000L * i) });

        Assert.Equal(new[] { TrafficTab.Internet, TrafficTab.Lan }, flushedTabs);
    }

    [Fact]
    public void Buckets_PerTabCapAtThirty_Independently()
    {
        var svc = Service();
        // 35 polls after baseline = 8 flushes of 4 samples + 3 leftover; use 121 polls for 30 flushes + overflow check via cap.
        svc.Ingest(new[] { Internet(0, 0), Lan(0, 0) }, T0);
        for (var i = 1; i <= 124; i++)
            svc.Ingest(new[] { Internet(0, 1000L * i), Lan(0, 2000L * i) }, T0.AddSeconds(i));

        Assert.Equal(TrafficService.MaxBuckets, svc.GetBuckets(TrafficTab.Internet).Count);
        Assert.Equal(TrafficService.MaxBuckets, svc.GetBuckets(TrafficTab.Lan).Count);
        Assert.Equal(1000, svc.GetBuckets(TrafficTab.Internet)[^1].DownloadBytesPerSecond);
        Assert.Equal(2000, svc.GetBuckets(TrafficTab.Lan)[^1].DownloadBytesPerSecond);
    }
}
