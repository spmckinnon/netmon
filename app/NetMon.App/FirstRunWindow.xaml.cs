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
        if (AdapterCombo.Items.Count > 0) AdapterCombo.SelectedIndex = 0;
    }

    private void AutoDetectRadio_Checked(object sender, RoutedEventArgs e)
    {
        if (AdapterCombo is not null) AdapterCombo.IsEnabled = false;
    }

    private void ThemeRadio_Checked(object sender, RoutedEventArgs e)
    {
        if (LightThemeRadio is not null)
            AppTheme.Apply(LightThemeRadio.IsChecked == true ? ThemeMode.Light : ThemeMode.Dark);
    }

    private void StartButton_Click(object sender, RoutedEventArgs e)
    {
        string? selectedAdapterId = AutoDetectRadio.IsChecked == true
            ? null
            : AdapterCombo.SelectedItem as AdapterInfo is { } picked ? picked.Id : null;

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
