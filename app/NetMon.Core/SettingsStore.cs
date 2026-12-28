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

    /// <summary>Graph colours for every chart/bar. Setting persists immediately
    /// and raises <see cref="ColoursChanged"/> on a real change. Each colour is
    /// normalized to #RRGGBB; an invalid value keeps the current one.</summary>
    public GraphColours Colours
    {
        get => Current.Colours;
        set
        {
            var next = new GraphColours(
                GraphColours.NormalizeHex(value.Download) ?? Current.Colours.Download,
                GraphColours.NormalizeHex(value.Upload) ?? Current.Colours.Upload);
            if (Current.Colours == next) return;
            Current = Current with { Colours = next };
            Save(Current);
            ColoursChanged?.Invoke(next);
        }
    }

    public event Action<GraphColours>? ColoursChanged;

    /// <summary>Polling interval in seconds (1..10, default 1). Setting it
    /// persists immediately and raises <see cref="PollIntervalChanged"/> on a real change.</summary>
    public int PollIntervalSeconds
    {
        get => Current.PollIntervalSeconds;
        set
        {
            var clamped = AppSettings.ClampPollIntervalSeconds(value);
            if (Current.PollIntervalSeconds == clamped) return;
            Current = Current with { PollIntervalSeconds = clamped };
            Save(Current);
            PollIntervalChanged?.Invoke(clamped);
        }
    }

    public event Action<int>? PollIntervalChanged;

    /// <summary>Theme (dark default / classic light). Setting persists
    /// immediately and raises <see cref="ThemeChanged"/> on a real change.</summary>
    public ThemeMode Theme
    {
        get => Current.Theme;
        set
        {
            if (Current.Theme == value) return;
            Current = Current with { Theme = value };
            Save(Current);
            ThemeChanged?.Invoke(value);
        }
    }

    public event Action<ThemeMode>? ThemeChanged;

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

    /// <summary>Overlay opacity factor (0.15..1.0, default 0.85). Setting it
    /// persists immediately and raises <see cref="OverlayOpacityChanged"/>
    /// on a real change.</summary>
    public double OverlayOpacity
    {
        get => Current.OverlayOpacity;
        set
        {
            var clamped = AppSettings.ClampOverlayOpacity(value);
            if (Current.OverlayOpacity == clamped) return;
            Current = Current with { OverlayOpacity = clamped };
            Save(Current);
            OverlayOpacityChanged?.Invoke(clamped);
        }
    }

    public event Action<double>? OverlayOpacityChanged;

    /// <summary>Saved overlay placement. Setting it persists immediately
    /// (written debounced by the overlay, and on close); no event needed —
    /// the overlay reads it once at construction.</summary>
    public OverlayBounds? OverlayBounds
    {
        get => Current.OverlayBounds;
        set
        {
            if (Current.OverlayBounds == value) return;
            Current = Current with { OverlayBounds = value };
            Save(Current);
        }
    }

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
