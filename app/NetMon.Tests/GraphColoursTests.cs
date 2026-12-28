using NetMon.Core;

namespace NetMon.Tests;

public sealed class GraphColoursTests
{
    private static string TempPath() =>
        Path.Combine(Path.GetTempPath(), $"netmon-colours-{Guid.NewGuid():N}.json");

    [Fact]
    public void Defaults_AreThePreviousHardcodedColours()
        => Assert.Equal(new GraphColours(GraphColours.DefaultDownload, GraphColours.DefaultUpload),
            GraphColours.Defaults);

    [Fact]
    public void Presets_IncludeDefaultsAndSeveralSensiblePairs()
    {
        var presets = GraphColours.Presets;
        Assert.True(presets.Count >= 4, $"expected >=4 presets, got {presets.Count}");
        Assert.Contains(presets, p => p.Colours == GraphColours.Defaults);
        foreach (var p in presets)
        {
            Assert.False(string.IsNullOrWhiteSpace(p.Name), "preset needs a name");
            Assert.True(GraphColours.IsValidHex(p.Colours.Download), $"{p.Name} download invalid");
            Assert.True(GraphColours.IsValidHex(p.Colours.Upload), $"{p.Name} upload invalid");
            Assert.NotEqual(p.Colours.Download, p.Colours.Upload);
        }
    }

    [Theory]
    [InlineData("#4CAF50", true)] [InlineData("4caf50", true)] [InlineData("#FF9800", true)]
    [InlineData("red", false)] [InlineData("#12345", false)] [InlineData("#GGGGGG", false)]
    [InlineData("", false)] [InlineData(null, false)]
    public void IsValidHex_OnlyAcceptsSixDigitHex(string? hex, bool expected)
        => Assert.Equal(expected, GraphColours.IsValidHex(hex));

    [Fact]
    public void NormalizeHex_UppercasesAndAddsHash()
    {
        Assert.Equal("#4CAF50", GraphColours.NormalizeHex("4caf50"));
        Assert.Null(GraphColours.NormalizeHex("nope"));
        Assert.Null(GraphColours.NormalizeHex(null));
    }

    [Fact]
    public void Store_NewStore_HasDefaultColoursAndDarkTheme()
    {
        var store = new SettingsStore(TempPath());
        Assert.Equal(GraphColours.Defaults, store.Colours);
        Assert.Equal(ThemeMode.Dark, store.Theme);
    }

    [Fact]
    public void Store_SetColours_PersistsAcrossInstances()
    {
        var path = TempPath();
        new SettingsStore(path).Colours = new GraphColours("#2196F3", "#E53935");
        var reloaded = new SettingsStore(path);
        Assert.Equal(new GraphColours("#2196F3", "#E53935"), reloaded.Colours);
        Assert.Equal(new GraphColours("#2196F3", "#E53935"), reloaded.Load().Colours);
    }

    [Fact]
    public void Store_SetColours_NormalizesAndKeepsPreviousOnInvalid()
    {
        var store = new SettingsStore(TempPath());
        store.Colours = new GraphColours("2196f3", "bad");
        Assert.Equal(new GraphColours("#2196F3", GraphColours.DefaultUpload), store.Colours);
    }

    [Fact]
    public void Store_SetColours_RaisesChangedOnlyOnRealChange()
    {
        var store = new SettingsStore(TempPath());
        var seen = new List<GraphColours>();
        store.ColoursChanged += c => seen.Add(c);
        store.Colours = GraphColours.Defaults; // unchanged
        store.Colours = new GraphColours("#2196F3", "#E53935");
        store.Colours = new GraphColours("#2196F3", "#E53935"); // unchanged
        Assert.Equal(new[] { new GraphColours("#2196F3", "#E53935") }, seen);
    }

    [Fact]
    public void Store_SetTheme_PersistsAndRaisesOnlyOnRealChange()
    {
        var path = TempPath();
        var store = new SettingsStore(path);
        var seen = new List<ThemeMode>();
        store.ThemeChanged += t => seen.Add(t);
        store.Theme = ThemeMode.Dark; // unchanged
        store.Theme = ThemeMode.Light;
        Assert.Equal(new[] { ThemeMode.Light }, seen);
        Assert.Equal(ThemeMode.Light, new SettingsStore(path).Theme);
    }

    [Fact]
    public void SaveLoad_RoundTripsCustomColoursAndTheme()
    {
        var store = new SettingsStore(TempPath());
        var settings = AppSettings.Defaults with
        {
            Theme = ThemeMode.Light,
            Colours = new GraphColours("#00BCD4", "#FFEB3B"),
        };
        store.Save(settings);
        Assert.Equal(settings, store.Load());
    }
}
