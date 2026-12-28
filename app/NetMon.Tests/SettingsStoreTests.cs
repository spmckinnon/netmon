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
}
