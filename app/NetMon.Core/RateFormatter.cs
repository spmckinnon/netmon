namespace NetMon.Core;

/// <summary>Human-readable rates/totals. Bytes mode is binary (KiB/MiB);
/// Megabits mode converts to decimal bits (kbit/Mbit/Gbit, 1000-based).</summary>
public static class RateFormatter
{
    public static string Format(double bytesPerSecond, DisplayUnits units)
        => units == DisplayUnits.Megabits ? FormatBits(bytesPerSecond * 8) : FormatBytesRate(bytesPerSecond);

    private static string FormatBytesRate(double bytesPerSecond)
    {
        if (bytesPerSecond <= 0) return "0 B/s";
        var units = new[] { "B", "KiB", "MiB", "GiB", "TiB" };
        var unit = 0;
        var value = bytesPerSecond;
        while (value >= 1024 && unit < units.Length - 1) { value /= 1024; unit++; }
        return unit == 0 ? $"{value:0} {units[unit]}/s" : $"{value:0.0} {units[unit]}/s";
    }

    private static string FormatBits(double bitsPerSecond)
    {
        if (bitsPerSecond <= 0) return "0 bit/s";
        var units = new[] { "bit", "kbit", "Mbit", "Gbit", "Tbit" };
        var unit = 0;
        var value = bitsPerSecond;
        while (value >= 1000 && unit < units.Length - 1) { value /= 1000; unit++; }
        return unit == 0 ? $"{value:0} {units[unit]}/s" : $"{value:0.0} {units[unit]}/s";
    }

    /// <summary>Human-readable byte totals, e.g. 1536 B, 1.5 KiB (always bytes).</summary>
    public static string FormatBytes(long bytes)
    {
        if (bytes <= 0) return "0 B";
        var units = new[] { "B", "KiB", "MiB", "GiB", "TiB" };
        var unit = 0;
        var value = (double)bytes;
        while (value >= 1024 && unit < units.Length - 1) { value /= 1024; unit++; }
        return unit == 0 ? $"{value:0} {units[unit]}" : $"{value:0.0} {units[unit]}";
    }
}
