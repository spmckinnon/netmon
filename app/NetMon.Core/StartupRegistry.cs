namespace NetMon.Core;

/// <summary>
/// Start-with-Windows entry: HKCU\...\Run value "NetMon". The registry itself is
/// read/written by the WPF app; these pure helpers own the value's shape so
/// quoting / matching is testable without the registry.
/// </summary>
public static class StartupRegistry
{
    public const string ValueName = "NetMon";
    public const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";

    /// <summary>Quoted exe path plus <c>--minimized</c>, so the app opens hidden to the tray.</summary>
    public static string FormatCommand(string executablePath) =>
        $"\"{executablePath}\" --minimized";

    public static bool IsOurCommand(string? storedValue, string executablePath)
    {
        if (string.IsNullOrWhiteSpace(storedValue)) return false;
        // Accept either our quoted form or a bare quoted path (e.g. written by a prior version).
        return storedValue.Trim().Equals(FormatCommand(executablePath), StringComparison.OrdinalIgnoreCase)
            || storedValue.Trim().Equals($"\"{executablePath}\"", StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>Testable seam over the HKCU Run value.</summary>
public interface IStartupEntry
{
    bool IsEnabled(string executablePath);
    void SetEnabled(bool enabled, string executablePath);
}
