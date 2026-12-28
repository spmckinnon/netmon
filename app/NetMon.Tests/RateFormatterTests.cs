using NetMon.Core;

namespace NetMon.Tests;

public sealed class RateFormatterTests
{
    [Theory]
    [InlineData(0, "0 B/s")]
    [InlineData(500, "500 B/s")]
    [InlineData(1536, "1.5 KiB/s")]
    [InlineData(2_097_152, "2.0 MiB/s")] // 2 MiB/s
    public void Bytes_UsesBinaryUnits(double bytesPerSecond, string expected)
        => Assert.Equal(expected, RateFormatter.Format(bytesPerSecond, DisplayUnits.Bytes));

    [Theory]
    [InlineData(0, "0 bit/s")]
    [InlineData(100, "800 bit/s")] // 100 B/s = 800 bit/s
    [InlineData(125, "1.0 kbit/s")]
    [InlineData(262_144, "2.1 Mbit/s")] // 256 KiB/s = 2.097 Mbit/s
    [InlineData(12_500_000, "100.0 Mbit/s")]
    public void Megabits_ConvertsBytesToDecimalBits(double bytesPerSecond, string expected)
        => Assert.Equal(expected, RateFormatter.Format(bytesPerSecond, DisplayUnits.Megabits));

    [Fact]
    public void Totals_AlwaysBytes()
    {
        Assert.Equal("1.5 KiB", RateFormatter.FormatBytes(1536));
        Assert.Equal("2.0 MiB", RateFormatter.FormatBytes(2_097_152));
    }

    [Fact]
    public void Units_DefaultMegabits_PersistsAndFires()
    {
        var store = new SettingsStore(Path.Combine(Path.GetTempPath(),
            "netmon-tests-" + Guid.NewGuid().ToString("N"), "settings.json"));
        Assert.Equal(DisplayUnits.Megabits, new AppSettings().Units);
        Assert.Equal(DisplayUnits.Megabits, store.Units);

        var seen = new List<DisplayUnits>();
        store.UnitsChanged += seen.Add;
        store.Units = DisplayUnits.Megabits; // already default: no event
        store.Units = DisplayUnits.Bytes;
        Assert.Equal(new[] { DisplayUnits.Bytes }, seen);
        Assert.Equal(DisplayUnits.Bytes, new SettingsStore(store.FilePath).Load().Units);
    }
}
