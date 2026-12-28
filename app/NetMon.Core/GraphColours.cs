namespace NetMon.Core;

/// <summary>A named download/upload colour pair offered as a Settings preset.</summary>
public sealed record GraphColourPreset(string Name, GraphColours Colours);

/// <summary>
/// The single source for download/upload graph colours (spec: Settings graph
/// colours applied everywhere at once). Defaults are the values previously
/// hardcoded in LiveChart / MainWindow / the tray icon.
/// </summary>
public sealed record GraphColours(string Download, string Upload)
{
    public const string DefaultDownload = "#4CAF50";
    public const string DefaultUpload = "#FF9800";

    public static GraphColours Defaults { get; } = new(DefaultDownload, DefaultUpload);

    /// <summary>Sensible download/upload pairs for the Settings preset list.</summary>
    public static IReadOnlyList<GraphColourPreset> Presets { get; } = new[]
    {
        new GraphColourPreset("Default (green / orange)", Defaults),
        new GraphColourPreset("Blue / red", new GraphColours("#2196F3", "#E53935")),
        new GraphColourPreset("Cyan / yellow", new GraphColours("#00BCD4", "#FFEB3B")),
        new GraphColourPreset("Purple / lime", new GraphColours("#9C27B0", "#8BC34A")),
        new GraphColourPreset("Magenta / teal", new GraphColours("#E91E63", "#009688")),
    };

    /// <summary>True for a #RRGGBB (or bare RRGGBB) hex colour.</summary>
    public static bool IsValidHex(string? hex)
    {
        if (string.IsNullOrEmpty(hex)) return false;
        var digits = hex.StartsWith('#') ? hex[1..] : hex;
        return digits.Length == 6 && digits.All(c => Uri.IsHexDigit(c));
    }

    /// <summary>Normalizes to uppercase #RRGGBB, or null when invalid.</summary>
    public static string? NormalizeHex(string? hex)
        => IsValidHex(hex) ? ("#" + (hex!.StartsWith('#') ? hex[1..] : hex).ToUpperInvariant()) : null;
}
