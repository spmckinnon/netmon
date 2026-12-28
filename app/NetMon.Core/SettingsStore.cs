using System.Text.Json;

namespace NetMon.Core;

/// <summary>
/// JSON settings in <c>%LocalAppData%/NetMon/settings.json</c> by default.
/// Missing or corrupt file loads as <see cref="AppSettings.Defaults"/> (never throws).
/// </summary>
public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    public SettingsStore(string filePath)
    {
        FilePath = filePath ?? throw new ArgumentNullException(nameof(filePath));
        Current = Load();
    }

    public string FilePath { get; }

    /// <summary>Current settings, kept in sync with the file by <see cref="LanAdapterId"/>.</summary>
    public AppSettings Current { get; set; }

    /// <summary>Id of the adapter treated as LAN, or null for auto-detect.
    /// Setting it persists immediately and raises <see cref="Changed"/> on a real change.</summary>
    public string? LanAdapterId
    {
        get => Current.LanAdapterId;
        set
        {
            if (Current.LanAdapterId == value) return;
            Current = Current with { LanAdapterId = value };
            Save(Current);
            Changed?.Invoke(value);
        }
    }

    public event Action<string?>? Changed;

    /// <summary>Floating overlay on/off. Setting it persists immediately and
    /// raises <see cref="OverlayChanged"/> on a real change.</summary>
    public bool OverlayEnabled
    {
        get => Current.OverlayEnabled;
        set
        {
            if (Current.OverlayEnabled == value) return;
            Current = Current with { OverlayEnabled = value };
            Save(Current);
            OverlayChanged?.Invoke(value);
        }
    }

    public event Action<bool>? OverlayChanged;

    public static string DefaultFilePath() =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "NetMon", "settings.json");

    public AppSettings Load()
    {
        try
        {
            var json = File.ReadAllText(FilePath);
            return JsonSerializer.Deserialize<AppSettings>(json, JsonOptions)
                   ?? AppSettings.Defaults;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return AppSettings.Defaults;
        }
    }

    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var dir = Path.GetDirectoryName(FilePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        // Write to a temp file then move, so a crash mid-write can't corrupt settings.
        var tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(settings, JsonOptions));
        File.Move(tmp, FilePath, overwrite: true);
    }
}
