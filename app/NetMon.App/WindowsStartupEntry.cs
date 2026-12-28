using Microsoft.Win32;
using NetMon.Core;

namespace NetMon.App;

public sealed class WindowsStartupEntry : IStartupEntry
{
    public bool IsEnabled(string executablePath)
    {
        using var key = Registry.CurrentUser.OpenSubKey(StartupRegistry.RunKeyPath);
        return StartupRegistry.IsOurCommand(key?.GetValue(StartupRegistry.ValueName) as string, executablePath);
    }

    public void SetEnabled(bool enabled, string executablePath)
    {
        using var key = Registry.CurrentUser.CreateSubKey(StartupRegistry.RunKeyPath);
        if (enabled) key.SetValue(StartupRegistry.ValueName, StartupRegistry.FormatCommand(executablePath));
        else key.DeleteValue(StartupRegistry.ValueName, throwOnMissingValue: false);
    }
}
