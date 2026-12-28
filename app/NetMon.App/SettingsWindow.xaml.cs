using System.Windows;
using System.Windows.Controls;
using NetMon.Core;

namespace NetMon.App;

/// <summary>Minimal Settings: pick the LAN adapter (or Auto). The choice is
/// persisted in <see cref="SettingsStore"/> and reclassifies traffic live.</summary>
public partial class SettingsWindow : Window
{
    private sealed record AdapterRow(string Name, string Gateway, string Classification);
    private sealed record LanChoice(string Display, string? Id);

    private readonly ICounterSource _provider;
    private readonly SettingsStore _store;
    private readonly List<AdapterSnapshot> _adapters = new();

    public SettingsWindow(ICounterSource provider, SettingsStore store)
    {
        InitializeComponent();
        _provider = provider;
        _store = store;
        OverlayCheck.IsChecked = _store.OverlayEnabled; // fires handler: store no-op, harmless
        RefreshAdapters();
    }

    private void RefreshAdapters()
    {
        try { _adapters.Clear(); _adapters.AddRange(_provider.TakeSnapshot()); }
        catch { /* adapters unavailable: combo still offers Auto */ }

        var choices = new List<LanChoice> { new("Auto — adapter without a default gateway", null) };
        foreach (var a in _adapters.GroupBy(a => a.Id).Select(g => g.First()))
            choices.Add(new LanChoice($"{a.Name} (id: {a.Id})", a.Id));
        LanAdapterCombo.ItemsSource = choices;
        LanAdapterCombo.SelectedItem = choices.FirstOrDefault(c => c.Id == _store.LanAdapterId) ?? choices[0];

        AdapterList.ItemsSource = _adapters
            .GroupBy(a => a.Id).Select(g => g.First())
            .Select(a => new AdapterRow(
                a.Name,
                a.HasDefaultGateway ? "Yes" : "No",
                TabClassifier.Classify(a, _store.LanAdapterId) == TrafficTab.Lan ? "LAN" : "Internet"))
            .ToList();
    }

    private void LanAdapterCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (LanAdapterCombo.SelectedItem is not LanChoice choice) return;
        _store.LanAdapterId = choice.Id; // persists; TrafficService reads it live
        // Refresh classifications without rebuilding the combo (avoid recursion).
        AdapterList.ItemsSource = _adapters
            .GroupBy(a => a.Id).Select(g => g.First())
            .Select(a => new AdapterRow(a.Name, a.HasDefaultGateway ? "Yes" : "No",
                TabClassifier.Classify(a, _store.LanAdapterId) == TrafficTab.Lan ? "LAN" : "Internet"))
            .ToList();
    }

    private void OverlayCheck_Changed(object sender, RoutedEventArgs e)
        => _store.OverlayEnabled = OverlayCheck.IsChecked == true; // persists; MainWindow reacts via OverlayChanged

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
