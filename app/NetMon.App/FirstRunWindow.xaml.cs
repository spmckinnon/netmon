using System.Windows;
using NetMon.Core;

namespace NetMon.App;

/// <summary>One-screen first run: interface (auto-detect recommended) + theme,
/// then monitoring starts. No account. Persists via the injected store.</summary>
public partial class FirstRunWindow : Window
{
    private readonly SettingsStore _store;
    private readonly IStartupEntry _startupEntry;
    private readonly List<AdapterInfo> _adapters = new();

    public FirstRunWindow(SettingsStore store, IStartupEntry startupEntry)
    {
        _store = store;
        _startupEntry = startupEntry;
        InitializeComponent();
        LoadAdapters();
    }

    public bool Completed { get; private set; }

    private void LoadAdapters()
    {
        try { _adapters.AddRange(NetworkInterfaceProvider.GetAdapters()); }
        catch { /* first run still works with auto-detect only */ }

        var recommended = AdapterPicker.Recommend(_adapters);
        if (recommended is not null)
            RecommendedText.Text = $"use {recommended.Name} (the adapter with a default gateway).";
        foreach (var adapter in _adapters)
            AdapterCombo.Items.Add(adapter);
        AdapterCombo.DisplayMemberPath = nameof(AdapterInfo.Name);
        // Pre-select the gateway recommendation, not the first listed adapter.
        if (recommended is not null)
            AdapterCombo.SelectedItem = _adapters.FirstOrDefault(a => a.Id == recommended.Id);
    }

    private void AutoDetectRadio_Checked(object sender, RoutedEventArgs e)
    {
        if (AdapterCombo is not null) AdapterCombo.IsEnabled = false;
    }

    private void ManualRadio_Checked(object sender, RoutedEventArgs e)
    {
        if (AdapterCombo is not null) AdapterCombo.IsEnabled = true;
    }

    private void ThemeRadio_Checked(object sender, RoutedEventArgs e)
    {
        if (LightThemeRadio is not null)
            AppTheme.Apply(LightThemeRadio.IsChecked == true ? ThemeMode.Light : ThemeMode.Dark);
    }

    private void StartButton_Click(object sender, RoutedEventArgs e)
    {
        // Only a manual pick saves an adapter; auto-detect clears any prior pick.
        string? selectedAdapterId = ManualRadio.IsChecked == true
            && AdapterCombo.SelectedItem is AdapterInfo picked ? picked.Id : null;

        // Start from existing settings so graph colours / LAN override survive first run.
        var settings = _store.Current with
        {
            HasCompletedFirstRun = true,
            Theme = LightThemeRadio.IsChecked == true ? ThemeMode.Light : ThemeMode.Dark,
            StartWithWindows = StartWithWindowsCheck.IsChecked == true,
            HideToTrayOnClose = HideToTrayCheck.IsChecked == true,
            SelectedAdapterId = selectedAdapterId,
        };
        _store.Save(settings);
        if (settings.StartWithWindows)
            _startupEntry.SetEnabled(true, Environment.ProcessPath!);
        Completed = true;
        DialogResult = true;
        Close();
    }
}
