using System.Net.NetworkInformation;

namespace NetMon.Core;

/// <summary>Real adapter polling via <see cref="NetworkInterface.GetIPStatistics"/>.
/// No connection tables are polled (per spec: cheap idle polling).
///
/// CPU: the adapter enumeration (GetAllNetworkInterfaces + GetIPProperties per
/// NIC, the expensive part) is cached and refreshed every 15s or when an
/// adapter throws mid-poll; each poll only reads the cheap counter structs.</summary>
public sealed class NetworkInterfaceProvider : ICounterSource
{
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(15);

    private NetworkInterface[] _cachedNics = Array.Empty<NetworkInterface>();
    private bool[] _cachedGateways = Array.Empty<bool>();
    private DateTimeOffset _nextRefreshUtc = DateTimeOffset.MinValue;
    private bool _forceRefresh = true;

    /// <summary>Up, non-loopback adapters for first-run / settings pickers.</summary>
    public static IReadOnlyList<AdapterInfo> GetAdapters()
    {
        var adapters = new List<AdapterInfo>();
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up) continue;
            if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
            bool hasGateway;
            try { hasGateway = HasGateway(nic); }
            catch { hasGateway = false; }
            adapters.Add(new AdapterInfo(nic.Id, nic.Description, hasGateway));
        }
        return adapters;
    }

    private static bool HasGateway(NetworkInterface nic)
    {
        foreach (var _ in nic.GetIPProperties().GatewayAddresses) return true;
        return false;
    }

    public IReadOnlyList<AdapterSnapshot> TakeSnapshot()
    {
        var now = DateTimeOffset.UtcNow;
        if (_forceRefresh || now >= _nextRefreshUtc) Refresh(now);

        var snapshots = new List<AdapterSnapshot>(_cachedNics.Length);
        for (var i = 0; i < _cachedNics.Length; i++)
        {
            try
            {
                var stats = _cachedNics[i].GetIPStatistics(); // adapter vanished mid-poll: re-enumerate next poll
                snapshots.Add(new AdapterSnapshot(
                    _cachedNics[i].Id, _cachedNics[i].Description,
                    stats.BytesSent, stats.BytesReceived, _cachedGateways[i]));
            }
            catch { _forceRefresh = true; }
        }
        return snapshots;
    }

    private void Refresh(DateTimeOffset nowUtc)
    {
        _forceRefresh = false;
        _nextRefreshUtc = nowUtc + RefreshInterval;
        var nics = new List<NetworkInterface>();
        var gateways = new List<bool>();
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up) continue;
            if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
            bool hasGateway;
            try { hasGateway = HasGateway(nic); }
            catch { hasGateway = false; }
            nics.Add(nic);
            gateways.Add(hasGateway);
        }
        _cachedNics = nics.ToArray();
        _cachedGateways = gateways.ToArray();
    }
}
