using NetMon.Core;

namespace NetMon.Tests;

public sealed class TrayIconTests
{
    private const double OneGbpsBytesPerSecond = 125_000_000; // 1e9 bits / 8

    [Theory]
    [InlineData(0, 0.0)]
    [InlineData(-100, 0.0)] // negative clamps, never negative fill
    [InlineData(OneGbpsBytesPerSecond / 2, 0.5)]
    [InlineData(OneGbpsBytesPerSecond, 1.0)]
    [InlineData(OneGbpsBytesPerSecond * 2, 1.0)] // capped at 100%
    public void FillFraction_IsRateOverOneGbpsCappedAt100Percent(double rate, double expected)
        => Assert.Equal(expected, TrayIconModel.FillFraction(rate));

    [Fact]
    public void Build_UsesInternetRatesDownloadOverUploadWithFillsAndLabels()
    {
        var data = TrayIconModel.Build(
            downloadBytesPerSecond: OneGbpsBytesPerSecond / 4,
            uploadBytesPerSecond: OneGbpsBytesPerSecond / 2,
            availableWidthPx: 160,
            colours: GraphColours.Defaults);

        Assert.Equal(TrayMode.Bars, data.Mode);
        Assert.Equal(0.25, data.DownloadFill);
        Assert.Equal(0.5, data.UploadFill);
        Assert.Equal("31.3M", data.DownloadLabel);
        Assert.Equal("62.5M", data.UploadLabel);
        Assert.Equal(GraphColours.DefaultDownload, data.DownloadColour);
        Assert.Equal(GraphColours.DefaultUpload, data.UploadColour);
    }

    [Theory]
    [InlineData(109, TrayMode.Pills)]
    [InlineData(110, TrayMode.Bars)]
    [InlineData(160, TrayMode.Bars)]
    public void Build_FallsBackToPillsBelow110Px(int availableWidthPx, TrayMode expected)
    {
        var data = TrayIconModel.Build(0, 0, availableWidthPx, GraphColours.Defaults);
        Assert.Equal(expected, data.Mode);
    }

    [Theory]
    [InlineData(0, "0")]
    [InlineData(512, "512")]
    [InlineData(1_024, "1.0K")]
    [InlineData(12_345, "12.3K")]
    [InlineData(15_000, "15K")]
    [InlineData(1_000_000, "1.0M")]
    [InlineData(62_500_000, "62.5M")]
    [InlineData(1_000_000_000, "1.0G")]
    public void FormatTrayRate_CompactNumberBesideBar(double rate, string expected)
        => Assert.Equal(expected, TrayIconModel.FormatTrayRate(rate));

    [Fact]
    public void GraphColours_DefaultsMatchPreviousHardcodedValues()
    {
        Assert.Equal("#4CAF50", GraphColours.DefaultDownload);
        Assert.Equal("#FF9800", GraphColours.DefaultUpload);
        Assert.Equal(GraphColours.Defaults, new AppSettings().Colours);
    }

    [Fact]
    public void Settings_ColourOverrideRoundTrips()
    {
        var store = new SettingsStore(Path.Combine(Path.GetTempPath(),
            "netmon-tests-" + Guid.NewGuid().ToString("N"), "settings.json"));
        var settings = new AppSettings() with { Colours = new GraphColours("#111111", "#EEEEEE") };
        store.Save(settings);
        Assert.Equal(settings, store.Load());
    }
}
