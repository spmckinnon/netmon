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
}
