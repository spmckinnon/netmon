namespace NetMon.Core;

/// <summary>A single raw counter reading for one adapter, as reported by the OS.</summary>
public sealed record AdapterSnapshot(
    string Id,
    string Name,
    long BytesSent,
    long BytesReceived,
    bool HasDefaultGateway);

/// <summary>Source of counter snapshots. Injectable/fakeable: tests supply sequences,
/// the app supplies <see cref="NetworkInterfaceProvider"/>.</summary>
public interface ICounterSource
{
    IReadOnlyList<AdapterSnapshot> TakeSnapshot();
}

/// <summary>Which tab an adapter belongs to. Classification is by adapter
/// (ADR 0004): an adapter with a default gateway is Internet, otherwise LAN.</summary>
public enum TrafficTab { Internet, Lan }

public static class TabClassifier
{
    public static TrafficTab Classify(AdapterSnapshot snapshot) =>
        Classify(snapshot, lanAdapterIdOverride: null);

    /// <summary>
    /// Auto-detect: no default gateway = LAN, gateway = Internet. When
    /// <paramref name="lanAdapterIdOverride"/> is set it replaces auto-detection
    /// entirely: exactly that adapter is LAN and every other adapter is Internet
    /// (even one without a gateway). Classification is by adapter, not destination IP.
    /// </summary>
    public static TrafficTab Classify(AdapterSnapshot snapshot, string? lanAdapterIdOverride) =>
        lanAdapterIdOverride is not null
            ? snapshot.Id == lanAdapterIdOverride ? TrafficTab.Lan : TrafficTab.Internet
            : snapshot.HasDefaultGateway ? TrafficTab.Internet : TrafficTab.Lan;
}

/// <summary>Auto-detect helper: the first adapter without a default gateway,
/// or null when there is none (e.g. single-gateway setups).</summary>
public static class AdapterClassifier
{
    public static string? DetectLanAdapterId(IEnumerable<AdapterSnapshot> snapshots) =>
        snapshots.FirstOrDefault(s => !s.HasDefaultGateway)?.Id;
}
