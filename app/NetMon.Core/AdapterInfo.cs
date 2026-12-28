namespace NetMon.Core;

/// <summary>One adapter as offered on first run / in settings (no counters needed).</summary>
public sealed record AdapterInfo(string Id, string Name, bool HasDefaultGateway);

public static class AdapterPicker
{
    /// <summary>
    /// Auto-detect recommendation: the adapter with a default gateway (the
    /// Internet one, per ADR 0004); first adapter as fallback; null if none.
    /// </summary>
    public static AdapterInfo? Recommend(IReadOnlyList<AdapterInfo> adapters)
    {
        if (adapters is null || adapters.Count == 0) return null;
        return adapters.FirstOrDefault(a => a.HasDefaultGateway) ?? adapters[0];
    }
}
