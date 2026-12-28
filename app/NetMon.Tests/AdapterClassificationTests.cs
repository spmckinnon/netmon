using NetMon.Core;

namespace NetMon.Tests;

public sealed class AdapterClassificationTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 27, 0, 0, 0, TimeSpan.Zero);

    private static AdapterSnapshot Snap(string id, bool gateway, long sent = 0, long received = 0)
        => new(id, id, sent, received, gateway);

    [Fact]
    public void Classify_Auto_NoGatewayIsLan_GatewayIsInternet()
    {
        Assert.Equal(TrafficTab.Lan, TabClassifier.Classify(Snap("lan0", gateway: false)));
        Assert.Equal(TrafficTab.Internet, TabClassifier.Classify(Snap("eth0", gateway: true)));
    }

    [Fact]
    public void Classify_WithOverride_NamedAdapterIsLan_EvenWithGateway()
    {
        Assert.Equal(TrafficTab.Lan,
            TabClassifier.Classify(Snap("eth0", gateway: true), lanAdapterIdOverride: "eth0"));
        Assert.Equal(TrafficTab.Internet,
            TabClassifier.Classify(Snap("lan0", gateway: false), lanAdapterIdOverride: "eth0"));
    }

    [Fact]
    public void Classify_WithOverride_OnlyNamedAdapterIsLan_OthersInternetEvenWithoutGateway()
    {
        // Override replaces auto-detection entirely: exactly one LAN adapter.
        Assert.Equal(TrafficTab.Internet,
            TabClassifier.Classify(Snap("other0", gateway: false), lanAdapterIdOverride: "lan0"));
        Assert.Equal(TrafficTab.Lan,
            TabClassifier.Classify(Snap("lan0", gateway: false), lanAdapterIdOverride: "lan0"));
    }

    [Fact]
    public void Classify_WithNullOverride_FallsBackToGatewayRule()
    {
        Assert.Equal(TrafficTab.Lan, TabClassifier.Classify(Snap("lan0", false), lanAdapterIdOverride: null));
        Assert.Equal(TrafficTab.Internet, TabClassifier.Classify(Snap("eth0", true), lanAdapterIdOverride: null));
    }

    [Fact]
    public void DetectLanAdapterId_ReturnsFirstNoGatewayAdapter_OrNull()
    {
        Assert.Equal("lan0", AdapterClassifier.DetectLanAdapterId(new[]
        {
            Snap("eth0", true), Snap("lan0", false), Snap("other0", false)
        }));
        Assert.Null(AdapterClassifier.DetectLanAdapterId(new[] { Snap("eth0", true) }));
        Assert.Null(AdapterClassifier.DetectLanAdapterId(Array.Empty<AdapterSnapshot>()));
    }

    [Fact]
    public void TrafficService_OverrideSetAfterBaseline_ReclassifiesNextPollWithoutLosingDelta()
    {
        var svc = new TrafficService(new FakeSource());
        svc.Ingest(new[] { Snap("eth0", gateway: true, received: 0) }, T0);
        svc.Ingest(new[] { Snap("eth0", gateway: true, received: 1_000) }, T0.AddSeconds(1));
        Assert.Equal(1_000, svc.CurrentRates.InternetDownloadBytesPerSecond);
        Assert.Equal(0, svc.CurrentRates.LanDownloadBytesPerSecond);

        svc.SetLanAdapterId("eth0");

        svc.Ingest(new[] { Snap("eth0", gateway: true, received: 3_000) }, T0.AddSeconds(2));
        Assert.Equal(0, svc.CurrentRates.InternetDownloadBytesPerSecond);
        Assert.Equal(2_000, svc.CurrentRates.LanDownloadBytesPerSecond);
    }

    [Fact]
    public void TrafficService_OverrideProvider_ReadLiveEachIngest()
    {
        string? overrideId = null;
        var svc = new TrafficService(new FakeSource(), lanAdapterIdProvider: () => overrideId);
        svc.Ingest(new[] { Snap("lan0", gateway: false, received: 0) }, T0);
        svc.Ingest(new[] { Snap("lan0", gateway: false, received: 1_000) }, T0.AddSeconds(1));
        Assert.Equal(1_000, svc.CurrentRates.LanDownloadBytesPerSecond);

        overrideId = "some-other"; // no longer the LAN adapter under override
        svc.Ingest(new[] { Snap("lan0", gateway: false, received: 2_500) }, T0.AddSeconds(2));
        Assert.Equal(1_500, svc.CurrentRates.InternetDownloadBytesPerSecond);
        Assert.Equal(0, svc.CurrentRates.LanDownloadBytesPerSecond);
    }

    [Fact]
    public void TrafficService_ClearingOverride_RevertsToGatewayRule()
    {
        var svc = new TrafficService(new FakeSource());
        svc.Ingest(new[] { Snap("eth0", gateway: true, received: 0) }, T0);
        svc.SetLanAdapterId("eth0");
        svc.Ingest(new[] { Snap("eth0", gateway: true, received: 1_000) }, T0.AddSeconds(1));
        Assert.Equal(1_000, svc.CurrentRates.LanDownloadBytesPerSecond);

        svc.SetLanAdapterId(null);
        svc.Ingest(new[] { Snap("eth0", gateway: true, received: 2_000) }, T0.AddSeconds(2));
        Assert.Equal(1_000, svc.CurrentRates.InternetDownloadBytesPerSecond);
    }

    private sealed class FakeSource : ICounterSource
    {
        public IReadOnlyList<AdapterSnapshot> TakeSnapshot() => Array.Empty<AdapterSnapshot>();
    }


    [Fact]
    public void TrafficService_InternetPick_PromotesOnlyThatAdapter_WithoutOverride()
    {
        // Picked adapter has no gateway, so only the pick makes it Internet.
        var svc = new TrafficService(new FakeSource(), internetAdapterId: "picked");
        svc.Ingest(new[] { Snap("picked", gateway: false, received: 0), Snap("other", gateway: false, received: 0) }, T0);
        svc.Ingest(new[] { Snap("picked", gateway: false, received: 1_000), Snap("other", gateway: false, received: 2_000) }, T0.AddSeconds(1));
        Assert.Equal(1_000, svc.CurrentRates.InternetDownloadBytesPerSecond);
        Assert.Equal(2_000, svc.CurrentRates.LanDownloadBytesPerSecond);
    }

    [Fact]
    public void TrafficService_InternetPick_CoexistsWithLanOverride()
    {
        // Pick promotes "picked" (no gateway); LAN override still makes "lan0"
        // LAN (even though it has a gateway) and gateway adapter Internet.
        var svc = new TrafficService(new FakeSource(), internetAdapterId: "picked",
            lanAdapterIdProvider: () => "lan0");
        var snapshots = new[] { Snap("picked", gateway: false), Snap("lan0", gateway: true), Snap("gw0", gateway: true) };
        svc.Ingest(snapshots, T0);
        svc.Ingest(new[] { Snap("picked", gateway: false, received: 1_000), Snap("lan0", gateway: true, received: 2_000), Snap("gw0", gateway: true, received: 4_000) }, T0.AddSeconds(1));
        Assert.Equal(5_000, svc.CurrentRates.InternetDownloadBytesPerSecond); // picked + gw0
        Assert.Equal(2_000, svc.CurrentRates.LanDownloadBytesPerSecond); // lan0 only
        Assert.Equal(new SessionTotals(5_000, 0, 2_000, 0), svc.SessionTotals);
    }

    [Fact]
    public void TrafficService_InternetPick_CoexistsWithLanOverride_HistoryTabs()
    {
        var history = new CollectingHistory();
        var svc = new TrafficService(new FakeSource(), history: history, internetAdapterId: "picked",
            lanAdapterIdProvider: () => "lan0");
        svc.Ingest(new[] { Snap("picked", gateway: false), Snap("lan0", gateway: false) }, T0);
        svc.Ingest(new[] { Snap("picked", gateway: false, received: 100), Snap("lan0", gateway: false, received: 200) }, T0.AddSeconds(1));
        Assert.Equal(new[] { (TrafficTab.Internet, 100L), (TrafficTab.Lan, 200L) }, history.Records);
    }

    private sealed class CollectingHistory : IHistorySink
    {
        public List<(TrafficTab Tab, long DownBytes)> Records { get; } = new();
        public void Record(TrafficTab tab, DateTimeOffset fromUtc, DateTimeOffset toUtc, long downBytes, long upBytes)
            => Records.Add((tab, downBytes));
    }
}
