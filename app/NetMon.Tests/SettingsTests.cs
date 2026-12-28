using NetMon.Core;

namespace NetMon.Tests;

public sealed class SettingsStoreTests
{
    private static string TempFile() => Path.Combine(
        Path.GetTempPath(), "netmon-tests-" + Guid.NewGuid().ToString("N"), "settings.json");

    [Fact]
    public void Load_MissingFile_ReturnsDefaults()
    {
        var loaded = new SettingsStore(TempFile()).Load();
        Assert.Equal(AppSettings.Defaults, loaded);
        Assert.False(loaded.HasCompletedFirstRun);
        Assert.Equal(ThemeMode.Dark, loaded.Theme);
    }

    [Fact]
    public void SaveLoad_RoundTripsAllFields()
    {
        var store = new SettingsStore(TempFile());
        var settings = new AppSettings(
            HasCompletedFirstRun: true, Theme: ThemeMode.Light,
            StartWithWindows: false, HideToTrayOnClose: false,
            SelectedAdapterId: "adapter-42");

        store.Save(settings);

        Assert.Equal(settings, store.Load());
    }

    [Fact]
    public void Load_CorruptFile_ReturnsDefaults()
    {
        var path = TempFile();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "{ not json");
        Assert.Equal(AppSettings.Defaults, new SettingsStore(path).Load());
    }

    [Fact]
    public void Save_CreatesParentDirectory()
    {
        var path = TempFile();
        new SettingsStore(path).Save(AppSettings.Defaults);
        Assert.True(File.Exists(path));
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("adapter-1", false)]
    public void UseAutoDetectAdapter_OnlyWhenNoSelection(string? selected, bool expected)
        => Assert.Equal(expected, new AppSettings(SelectedAdapterId: selected).UseAutoDetectAdapter);
}

public sealed class StartupAndAdapterTests
{
    [Fact]
    public void FormatCommand_QuotesPathAndAddsMinimizedFlag()
        => Assert.Equal("\"C:\\Program Files\\NetMon\\NetMon.exe\" --minimized",
            StartupRegistry.FormatCommand(@"C:\Program Files\NetMon\NetMon.exe"));

    [Theory]
    [InlineData("\"C:\\NetMon.exe\" --minimized", true)]
    [InlineData("\"c:\\netmon.exe\" --minimized", true)] // case-insensitive
    [InlineData("\"C:\\NetMon.exe\"", true)]            // bare form accepted
    [InlineData("\"C:\\Other.exe\" --minimized", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsOurCommand_MatchesOnlyThisExe(string? stored, bool expected)
        => Assert.Equal(expected, StartupRegistry.IsOurCommand(stored, @"C:\NetMon.exe"));

    [Fact]
    public void Recommend_PrefersGatewayAdapter()
    {
        var adapters = new[]
        {
            new AdapterInfo("lan", "Home LAN", HasDefaultGateway: false),
            new AdapterInfo("wan", "Ethernet", HasDefaultGateway: true),
        };
        Assert.Equal("wan", AdapterPicker.Recommend(adapters)?.Id);
    }

    [Fact]
    public void Recommend_FallsBackToFirst_ThenNullWhenEmpty()
    {
        Assert.Equal("only", AdapterPicker.Recommend(new[]
        {
            new AdapterInfo("only", "Only", HasDefaultGateway: false),
        })?.Id);
        Assert.Null(AdapterPicker.Recommend(Array.Empty<AdapterInfo>()));
    }
}

public sealed class TrafficServiceAdapterOverrideTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 27, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ExplicitAdapterId_TreatedAsInternetRegardlessOfGateway()
    {
        var svc = new TrafficService(new Fake(), internetAdapterId: "picked");
        svc.Ingest(new[] { new AdapterSnapshot("picked", "Picked", 0, 0, false) }, T0);
        svc.Ingest(new[] { new AdapterSnapshot("picked", "Picked", 100, 1_000, false) }, T0.AddSeconds(1));
        Assert.Equal(1_000, svc.CurrentRates.InternetDownloadBytesPerSecond);
        Assert.Equal(0, svc.CurrentRates.LanDownloadBytesPerSecond);
    }

    private sealed class Fake : ICounterSource
    {
        public IReadOnlyList<AdapterSnapshot> TakeSnapshot() => Array.Empty<AdapterSnapshot>();
    }
}
