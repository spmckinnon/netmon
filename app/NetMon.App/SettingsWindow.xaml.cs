using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;
using NetMon.Core;
using Color = System.Windows.Media.Color;
using ColorConverter = System.Windows.Media.ColorConverter;
using ComboBox = System.Windows.Controls.ComboBox;
using Button = System.Windows.Controls.Button;
using TextBox = System.Windows.Controls.TextBox;

namespace NetMon.App;

/// <summary>Settings: theme + download/upload graph colours (presets, palette
/// or hex) and the LAN adapter override. All changes persist in
/// <see cref="SettingsStore"/> and apply immediately via its events.</summary>
public partial class SettingsWindow : Window
{
    private sealed record AdapterRow(string Name, string Gateway, string Classification);
    private sealed record LanChoice(string Display, string? Id);

    private readonly ICounterSource _provider;
    private readonly SettingsStore _store;
    private readonly List<AdapterSnapshot> _adapters = new();
    private bool _syncing;

    public SettingsWindow(ICounterSource provider, SettingsStore store)
    {
        InitializeComponent();
        // Same square look as the main window; larger 64px drag handle at the top.
        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            CornerRadius = new CornerRadius(0),
            ResizeBorderThickness = new Thickness(6),
            GlassFrameThickness = new Thickness(0),
            CaptionHeight = 64,
        });
        _provider = provider;
        _store = store;
        PresetCombo.ItemsSource = GraphColours.Presets;
        SyncPopupOpacity(_store.PopupOpacity);
        _store.PopupOpacityChanged += SyncPopupOpacity;
        _store.ColoursChanged += SyncColours;
        _store.UnitsChanged += SyncUnits;
        SyncUnits(_store.Units);
        _store.IconThresholdMbpsChanged += SyncIconThreshold;
        SyncIconThreshold(_store.IconThresholdMbps);
        SyncColours(_store.Colours);
        SyncPollInterval(_store.PollIntervalSeconds);
        RefreshAdapters();
        Closed += (_, _) => { _store.ColoursChanged -= SyncColours; _store.PopupOpacityChanged -= SyncPopupOpacity; _store.UnitsChanged -= SyncUnits; _store.IconThresholdMbpsChanged -= SyncIconThreshold; };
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
            PresetCombo.SelectedItem = GraphColours.Presets.FirstOrDefault(p => p.Colours == colours);
        }
        finally { _syncing = false; }
    }

    private static void SetSwatch(Border swatch, string hex)
    {
        try { swatch.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); }
        catch { /* invalid: keep previous */ }
    }

    private void SyncIconThreshold(int threshold) => IconThresholdBox.Text = threshold.ToString();

    private void IconThresholdBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter && sender is TextBox box) { ApplyIconThreshold(box.Text); box.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next)); }
    }

    private void IconThresholdBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (sender is TextBox box) ApplyIconThreshold(box.Text);
    }

    private void ApplyIconThreshold(string text)
    {
        if (!int.TryParse(text, out var value)) { SyncIconThreshold(_store.IconThresholdMbps); return; }
        _store.IconThresholdMbps = value; // clamped + persisted; SyncIconThreshold follows via event
    }

    private void SyncUnits(DisplayUnits units)
    {
        _syncing = true;
        try
        {
            MegabitsRadio.IsChecked = units == DisplayUnits.Megabits;
            MegabytesRadio.IsChecked = units == DisplayUnits.Bytes;
        }
        finally { _syncing = false; }
    }

    private void UnitsRadio_Checked(object sender, RoutedEventArgs e)
    {
        if (_syncing || !IsLoaded) return;
        _store.Units = MegabitsRadio.IsChecked == true ? DisplayUnits.Megabits : DisplayUnits.Bytes;
    }

    private void PresetCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing || PresetCombo.SelectedItem is not GraphColourPreset preset) return;
        _store.Colours = preset.Colours; // SyncColours follows via ColoursChanged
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

    private void Swatch_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string tag }) return;
        var upload = tag == "Upload";
        var current = upload ? _store.Colours.Upload : _store.Colours.Download;
        var picker = new ColorWheelWindow((Color)ColorConverter.ConvertFromString(current)) { Owner = this, Topmost = true };
        if (picker.ShowDialog() == true) ApplyHex(upload, ToHex(picker.PickedColor));
    }

    private static string ToHex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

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

    private void SyncPopupOpacity(double opacity)
    {
        _syncing = true;
        try
        {
            PopupOpacitySlider.Value = opacity * 100;
            PopupOpacityText.Text = $"{(int)Math.Round(opacity * 100)}%";
        }
        finally { _syncing = false; }
    }

    private void PopupOpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_syncing || !IsLoaded) return;
        var opacity = AppSettings.ClampPopupOpacity(PopupOpacitySlider.Value / 100.0);
        PopupOpacityText.Text = $"{(int)Math.Round(opacity * 100)}%";
        _store.PopupOpacity = opacity; // persists; popup reacts via PopupOpacityChanged
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
