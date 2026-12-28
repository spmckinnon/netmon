using System.Windows;
using Application = System.Windows.Application;
using NetMon.Core;

namespace NetMon.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // Memory: the pool otherwise keeps several idle worker threads alive
        // (each with a 1 MB stack); two is plenty for a 1 Hz poll loop.
        System.Threading.ThreadPool.SetMinThreads(2, 2);
        // Memory: trim the working set every minute so Task Manager shows the
        // real footprint, not every page the runtime ever touched. Pages come
        // back on demand; this is the standard tray-app trim.
        var trimTimer = new System.Windows.Threading.DispatcherTimer
        { Interval = TimeSpan.FromSeconds(60) };
        trimTimer.Tick += (_, _) => TrimWorkingSet();
        trimTimer.Start();
        // A stray UI exception (popup close race, tray redraw, ...) shouldn't
        // kill the whole app — log it and keep polling.
        DispatcherUnhandledException += (_, args) =>
        {
            try
            {
                var path = System.IO.Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "NetMon", "crash.log");
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
                System.IO.File.AppendAllText(path,
                    $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {args.Exception}\n\n");
            }
            catch { /* logging must never throw */ }
            args.Handled = true;
        };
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

    [System.Runtime.InteropServices.DllImport("psapi.dll")]
    private static extern bool EmptyWorkingSet(IntPtr hProcess);

    private static void TrimWorkingSet()
    {
        try { EmptyWorkingSet(System.Diagnostics.Process.GetCurrentProcess().Handle); }
        catch { /* trim is best-effort */ }
    }
}

