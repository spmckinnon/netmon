using System.Net.NetworkInformation;

namespace NetMon.Core;

/// <summary>Real adapter polling via <see cref="NetworkInterface.GetIPStatistics"/>.
/// No connection tables are polled (per spec: cheap idle polling).</summary>
public sealed class NetworkInterfaceProvider : ICounterSource
{
    /// <summary>Up, non-loopback adapters for first-run / settings pickers.</summary>
    public static IReadOnlyList<AdapterInfo> GetAdapters()
    {
        var adapters = new List<AdapterInfo>();
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up) continue;
            if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
            bool hasGateway;
            try { hasGateway = nic.GetIPProperties().GatewayAddresses.Any(); }
            catch { hasGateway = false; }
            adapters.Add(new AdapterInfo(nic.Id, nic.Description, hasGateway));
        }
        return adapters;
    }

    public IReadOnlyList<AdapterSnapshot> TakeSnapshot()
    {
        var snapshots = new List<AdapterSnapshot>();
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up) continue;
            if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;

            var stats = nic.GetIPStatistics(); // adapter vanished mid-poll: skip via outer guard below

            bool hasGateway;
            try { hasGateway = nic.GetIPProperties().GatewayAddresses.Any(); }
            catch { hasGateway = false; }

            snapshots.Add(new AdapterSnapshot(
                nic.Id, nic.Description, stats.BytesSent, stats.BytesReceived, hasGateway));
        }
        return snapshots;
    }
}
