namespace NetMon.App;

/// <summary>Human-readable byte rates, e.g. 1536 B/s, 1.5 KiB/s, 2.0 MiB/s.</summary>
internal static class RateFormatter
{
    public static string Format(double bytesPerSecond)
    {
        if (bytesPerSecond <= 0) return "0 B/s";
        var units = new[] { "B/s", "KiB/s", "MiB/s", "GiB/s", "TiB/s" };
        var value = bytesPerSecond;
        var unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }
        return unit == 0 ? $"{value:0} {units[unit]}" : $"{value:0.0} {units[unit]}";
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
