using NetMon.Core;

namespace NetMon.Tests;

public sealed class LanSettingsStoreTests
{
    private static string TempPath() =>
        Path.Combine(Path.GetTempPath(), $"netmon-lan-settings-{Guid.NewGuid():N}.json");

    [Fact]
    public void NewStore_LanAdapterIdIsNull()
    {
        var store = new SettingsStore(TempPath());
        Assert.Null(store.LanAdapterId);
    }

    [Fact]
    public void SettingLanAdapterId_PersistsAcrossInstances()
    {
        var path = TempPath();
        new SettingsStore(path).LanAdapterId = "lan0";
        Assert.Equal("lan0", new SettingsStore(path).LanAdapterId);
    }

    [Fact]
    public void ClearingLanAdapterId_PersistsAsNull()
    {
        var path = TempPath();
        var store = new SettingsStore(path);
        store.LanAdapterId = "lan0";
        store.LanAdapterId = null;
        Assert.Null(new SettingsStore(path).LanAdapterId);
    }

    [Fact]
    public void MissingOrCorruptFile_LoadsAsDefaults()
    {
        var missing = new SettingsStore(TempPath());
        Assert.Null(missing.LanAdapterId);

        var path = TempPath();
        File.WriteAllText(path, "{not json");
        Assert.Null(new SettingsStore(path).LanAdapterId);
    }

    [Fact]
    public void SettingLanAdapterId_RaisesChanged()
    {
        var store = new SettingsStore(TempPath());
        var seen = new List<string?>();
        store.Changed += id => seen.Add(id);
        store.LanAdapterId = "lan0";
        store.LanAdapterId = "lan0"; // unchanged: no second event
        store.LanAdapterId = null;
        Assert.Equal(new string?[] { "lan0", null }, seen);
    }


    [Fact]
    public void PollIntervalSeconds_DefaultsToOne()
    {
        Assert.Equal(1, new SettingsStore(TempPath()).PollIntervalSeconds);
        Assert.Equal(1, AppSettings.Defaults.PollIntervalSeconds);
    }

    [Fact]
    public void PollIntervalSeconds_ClampsToOneToTen()
    {
        var store = new SettingsStore(TempPath());
        store.PollIntervalSeconds = 0;
        Assert.Equal(1, store.PollIntervalSeconds);
        store.PollIntervalSeconds = 99;
        Assert.Equal(10, store.PollIntervalSeconds);
        store.PollIntervalSeconds = 5;
        Assert.Equal(5, store.PollIntervalSeconds);
    }

    [Fact]
    public void PollIntervalSeconds_PersistsAcrossInstances_AndRaisesOnlyOnChange()
    {
        var path = TempPath();
        var store = new SettingsStore(path);
        var seen = new List<int>();
        store.PollIntervalChanged += v => seen.Add(v);
        store.PollIntervalSeconds = 3;
        store.PollIntervalSeconds = 3;
        Assert.Equal(new[] { 3 }, seen);
        Assert.Equal(3, new SettingsStore(path).PollIntervalSeconds);
    }

    [Fact]
    public void AppSettings_PollIntervalSeconds_ClampsOnConstruction()
    {
        Assert.Equal(1, (new AppSettings() with { PollIntervalSeconds = 0 }).PollIntervalSeconds);
        Assert.Equal(10, (new AppSettings() with { PollIntervalSeconds = 42 }).PollIntervalSeconds);
    }

    [Fact]
    public void IconThresholdMbps_DefaultsTo100_AndClampsTo1To1000()
    {
        Assert.Equal(100, new SettingsStore(TempPath()).IconThresholdMbps);
        var store = new SettingsStore(TempPath());
        store.IconThresholdMbps = 0;
        Assert.Equal(1, store.IconThresholdMbps);
        store.IconThresholdMbps = 5000;
        Assert.Equal(1000, store.IconThresholdMbps);
        store.IconThresholdMbps = 250;
        Assert.Equal(250, store.IconThresholdMbps);
    }

    [Fact]
    public void IconThresholdMbps_PersistsAcrossInstances_AndRaisesOnlyOnChange()
    {
        var path = TempPath();
        var store = new SettingsStore(path);
        var seen = new List<int>();
        store.IconThresholdMbpsChanged += v => seen.Add(v);
        store.IconThresholdMbps = 100; // already default
        store.IconThresholdMbps = 50;
        Assert.Equal(new[] { 50 }, seen);
        Assert.Equal(50, new SettingsStore(path).IconThresholdMbps);
    }
}
