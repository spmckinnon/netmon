using System.Text.Json;

namespace NetMon.Core;

/// <summary>Persisted app settings, JSON at a single file. Only the LAN
/// adapter override lives here for now; colours/theme (#9) extend this file.</summary>
public sealed class SettingsStore
{
    private sealed class PersistedSettings
    {
        public string? LanAdapterId { get; set; }
    }

    private readonly string _path;
    private readonly object _lock = new();

    public SettingsStore(string path)
    {
        _path = path ?? throw new ArgumentNullException(nameof(path));
        LanAdapterId = Load();
    }

    /// <summary>Id of the adapter treated as LAN, or null for auto-detect
    /// (adapter without a default gateway). Setting it persists immediately.</summary>
    public string? LanAdapterId
    {
        get { lock (_lock) return _value; }
        set
        {
            lock (_lock)
            {
                if (_value == value) return;
                _value = value;
                Save();
            }
            Changed?.Invoke(value);
        }
    }

    private string? _value;

    /// <summary>Raised after a persisted change, with the new LAN adapter id.</summary>
    public event Action<string?>? Changed;

    private string? Load()
    {
        try
        {
            if (!File.Exists(_path)) return null;
            return JsonSerializer.Deserialize<PersistedSettings>(File.ReadAllText(_path))?.LanAdapterId;
        }
        catch
        {
            return null; // missing/corrupt file: defaults, don't block startup
        }
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, JsonSerializer.Serialize(new PersistedSettings { LanAdapterId = _value }));
        }
        catch
        {
            // Best-effort: a failed write keeps the in-memory value for this run.
        }
    }
}
