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
        snapshot.HasDefaultGateway ? TrafficTab.Internet : TrafficTab.Lan;
}
