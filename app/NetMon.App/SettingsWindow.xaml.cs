using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using NetMon.Core;
using Color = System.Windows.Media.Color;
using ColorConverter = System.Windows.Media.ColorConverter;
using ComboBox = System.Windows.Controls.ComboBox;
using TextBox = System.Windows.Controls.TextBox;

namespace NetMon.App;

/// <summary>Settings: theme + download/upload graph colours (presets, palette
/// or hex) and the LAN adapter override. All changes persist in
/// <see cref="SettingsStore"/> and apply immediately via its events.</summary>
public partial class SettingsWindow : Window
{
    private sealed record AdapterRow(string Name, string Gateway, string Classification);
    private sealed record LanChoice(string Display, string? Id);

    private static readonly string[] Palette =
    {
        "#4CAF50", "#2196F3", "#00BCD4", "#9C27B0", "#E91E63", "#FF9800",
        "#FFEB3B", "#8BC34A", "#009688", "#E53935", "#FF5722", "#607D8B",
    };

    private readonly ICounterSource _provider;
    private readonly SettingsStore _store;
    private readonly List<AdapterSnapshot> _adapters = new();
    private bool _syncing;

    public SettingsWindow(ICounterSource provider, SettingsStore store)
    {
        InitializeComponent();
        _provider = provider;
        _store = store;
        PresetCombo.ItemsSource = GraphColours.Presets;
        DownloadPalette.ItemsSource = Palette;
        UploadPalette.ItemsSource = Palette;
        OverlayCheck.IsChecked = _store.OverlayEnabled;
        SyncOverlayOpacity(_store.OverlayOpacity);
        _store.OverlayOpacityChanged += SyncOverlayOpacity;
        _store.ColoursChanged += SyncColours;
        _store.ThemeChanged += SyncTheme;
        SyncTheme(_store.Theme);
        SyncColours(_store.Colours);
        SyncPollInterval(_store.PollIntervalSeconds);
        RefreshAdapters();
        Closed += (_, _) => { _store.ColoursChanged -= SyncColours; _store.ThemeChanged -= SyncTheme; _store.OverlayOpacityChanged -= SyncOverlayOpacity; };
    }

    private void SyncTheme(ThemeMode theme)
    {
        _syncing = true;
        try
        {
            DarkThemeRadio.IsChecked = theme != ThemeMode.Light;
            LightThemeRadio.IsChecked = theme == ThemeMode.Light;
        }
        finally { _syncing = false; }
    }

    private void SyncColours(GraphColours colours)
    {
        _syncing = true;
        try
        {
            DownloadHexBox.Text = colours.Download;
            UploadHexBox.Text = colours.Upload;
            SetSwatch(DownloadSwatch, colours.Download);
            SetSwatch(UploadSwatch, colours.Upload);
            DownloadPalette.SelectedItem = Palette.Contains(colours.Download) ? colours.Download : null;
            UploadPalette.SelectedItem = Palette.Contains(colours.Upload) ? colours.Upload : null;
            PresetCombo.SelectedItem = GraphColours.Presets.FirstOrDefault(p => p.Colours == colours);
        }
        finally { _syncing = false; }
    }

    private static void SetSwatch(Border swatch, string hex)
    {
        try { swatch.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); }
        catch { /* invalid: keep previous */ }
    }

    private void ThemeRadio_Checked(object sender, RoutedEventArgs e)
    {
        if (_syncing || !IsLoaded) return;
        _store.Theme = LightThemeRadio.IsChecked == true ? ThemeMode.Light : ThemeMode.Dark;
    }

    private void PresetCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing || PresetCombo.SelectedItem is not GraphColourPreset preset) return;
        _store.Colours = preset.Colours; // SyncColours follows via ColoursChanged
    }

    private void Palette_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing || sender is not ComboBox { SelectedItem: string hex }) return;
        ApplyHex((sender as ComboBox)?.Tag as string == "Upload", hex);
    }

    private void HexBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter && sender is TextBox box) { ApplyHex(box.Tag as string == "Upload", box.Text); box.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next)); }
    }

    private void HexBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_syncing || sender is not TextBox box) return;
        ApplyHex(box.Tag as string == "Upload", box.Text);
    }

    private void ApplyHex(bool upload, string text)
    {
        var normalized = GraphColours.NormalizeHex(text);
        if (normalized is null) { SyncColours(_store.Colours); return; } // revert to stored value
        _store.Colours = upload
            ? _store.Colours with { Upload = normalized }
            : _store.Colours with { Download = normalized };
    }

    private void SyncPollInterval(int seconds)
    {
        foreach (ComboBoxItem item in PollIntervalCombo.Items)
            if (item.Content?.ToString() == seconds.ToString()) PollIntervalCombo.SelectedItem = item;
    }

    private void PollIntervalCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (PollIntervalCombo.SelectedItem is ComboBoxItem { Content: string text }
            && int.TryParse(text, out var seconds) && _store.PollIntervalSeconds != seconds)
            _store.PollIntervalSeconds = seconds; // clamped + persisted; MainWindow restarts polling
    }

    private List<AdapterRow> BuildAdapterRows()
        => _adapters.GroupBy(a => a.Id).Select(g => g.First())
            .Select(a => new AdapterRow(a.Name, a.HasDefaultGateway ? "Yes" : "No",
                TabClassifier.Classify(a, _store.LanAdapterId) == TrafficTab.Lan ? "LAN" : "Internet"))
            .ToList();

    private void RefreshAdapters()
    {
        try { _adapters.Clear(); _adapters.AddRange(_provider.TakeSnapshot()); }
        catch { /* adapters unavailable: combo still offers Auto */ }

        var choices = new List<LanChoice> { new("Auto — adapter without a default gateway", null) };
        foreach (var a in _adapters.GroupBy(a => a.Id).Select(g => g.First()))
            choices.Add(new LanChoice($"{a.Name} (id: {a.Id})", a.Id));
        LanAdapterCombo.ItemsSource = choices;
        LanAdapterCombo.SelectedItem = choices.FirstOrDefault(c => c.Id == _store.LanAdapterId) ?? choices[0];

        AdapterList.ItemsSource = BuildAdapterRows();
    }

    private void LanAdapterCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (LanAdapterCombo.SelectedItem is not LanChoice choice) return;
        _store.LanAdapterId = choice.Id; // persists; TrafficService reads it live
        AdapterList.ItemsSource = BuildAdapterRows();
    }

    private void OverlayCheck_Changed(object sender, RoutedEventArgs e)
        => _store.OverlayEnabled = OverlayCheck.IsChecked == true; // persists; MainWindow reacts via OverlayChanged

    private void SyncOverlayOpacity(double opacity)
    {
        _syncing = true;
        try
        {
            OverlayOpacitySlider.Value = opacity * 100;
            OverlayOpacityText.Text = $"{(int)Math.Round(opacity * 100)}%";
        }
        finally { _syncing = false; }
    }

    private void OverlayOpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_syncing || !IsLoaded) return;
        var opacity = AppSettings.ClampOverlayOpacity(OverlayOpacitySlider.Value / 100.0);
        OverlayOpacityText.Text = $"{(int)Math.Round(opacity * 100)}%";
        _store.OverlayOpacity = opacity; // persists; overlay reacts via OverlayOpacityChanged
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
