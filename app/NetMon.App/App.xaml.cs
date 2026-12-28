using System.Windows;
using Application = System.Windows.Application;
using NetMon.Core;

namespace NetMon.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var store = new SettingsStore(SettingsStore.DefaultFilePath());
        var settings = store.Load();
        AppTheme.Apply(settings.Theme);

        if (!settings.HasCompletedFirstRun)
        {
            var firstRun = new FirstRunWindow(store, new WindowsStartupEntry());
            if (firstRun.ShowDialog() != true || !firstRun.Completed)
            {
                Shutdown();
                return;
            }
            settings = store.Load(); // first-run choices just saved
        }

        var main = new MainWindow(store, settings);
        MainWindow = main;
        main.Show();
        if (e.Args.Contains("--minimized", StringComparer.OrdinalIgnoreCase))
            main.Hide(); // started with Windows: live in the tray
    }
}

