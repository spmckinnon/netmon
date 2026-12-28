namespace NetMon.App;

/// <summary>Human-readable byte rates, e.g. 1536 B/s, 1.5 KiB/s, 2.0 MiB/s.</summary>
internal static class RateFormatter
{
    public static string Format(double bytesPerSecond) => FormatUnits(bytesPerSecond, suffix: "/s");

    public static string FormatBytes(long bytes) => FormatUnits(bytes, suffix: "");

    private static string FormatUnits(double value, string suffix)
    {
        if (value <= 0) return $"0 B{suffix}";
        var units = new[] { "B", "KiB", "MiB", "GiB", "TiB" };
        var unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }
        return unit == 0 ? $"{value:0} {units[unit]}{suffix}" : $"{value:0.0} {units[unit]}{suffix}";
    }

    /// <summary>Human-readable byte totals, e.g. 1536 B, 1.5 KiB.</summary>
    public static string FormatBytes(long bytes)
    {
        if (bytes <= 0) return "0 B";
        var units = new[] { "B", "KiB", "MiB", "GiB", "TiB" };
        var value = (double)bytes;
        var unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }
        return unit == 0 ? $"{value:0} {units[unit]}" : $"{value:0.0} {units[unit]}";
    }
}
