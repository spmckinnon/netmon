using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using NetMon.Core;
using Color = System.Windows.Media.Color;
using Point = System.Windows.Point;

namespace NetMon.App;

/// <summary>HSV colour wheel picker: hue by angle, saturation by radius,
/// brightness on the slider. Returns the chosen colour via <see cref="PickedColor"/>.</summary>
public partial class ColorWheelWindow : Window
{
    private const int WheelSize = 260;
    private static BitmapSource? _wheelBitmap;

    private double _hue;        // 0..360
    private double _saturation; // 0..1
    private int _brightness;    // 0..255
    private bool _dragging;

    public Color PickedColor { get; private set; }

    public ColorWheelWindow(Color initial)
    {
        InitializeComponent();
        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            CornerRadius = new CornerRadius(0),
            ResizeBorderThickness = new Thickness(6),
            GlassFrameThickness = new Thickness(0),
            CaptionHeight = 40,
        });
        PickedColor = initial;
        (_hue, _saturation, _brightness) = HsvFromColor(initial);
        BrightnessSlider.Value = _brightness;
        WheelImage.Source = _wheelBitmap ??= BuildWheelBitmap();
        UpdatePreview();
    }

    private static BitmapSource BuildWheelBitmap()
    {
        var bitmap = new WriteableBitmap(WheelSize, WheelSize, 96, 96, PixelFormats.Bgra32, null);
        var pixels = new byte[WheelSize * WheelSize * 4];
        var center = WheelSize / 2.0;
        for (var y = 0; y < WheelSize; y++)
        for (var x = 0; x < WheelSize; x++)
        {
            var dx = x - center + 0.5;
            var dy = y - center + 0.5;
            var radius = Math.Sqrt(dx * dx + dy * dy);
            if (radius > center) continue; // transparent outside the wheel
            // Hue clockwise from the top (red at top, green at 120°, blue at 240°).
            var hue = (Math.Atan2(dx, -dy) * 180 / Math.PI + 360) % 360;
            var (r, g, b) = HsvToRgb(hue, radius / center, 1.0);
            var i = (y * WheelSize + x) * 4;
            pixels[i] = (byte)b; pixels[i + 1] = (byte)g; pixels[i + 2] = (byte)r; pixels[i + 3] = 255;
        }
        bitmap.WritePixels(new Int32Rect(0, 0, WheelSize, WheelSize), pixels, WheelSize * 4, 0);
        bitmap.Freeze();
        return bitmap;
    }

    private void Wheel_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        var p = e.GetPosition(WheelCanvas);
        _dragging = true;
        WheelCanvas.CaptureMouse();
        PickFromWheel(p);
        e.Handled = true;
    }

    private void Wheel_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (_dragging && e.LeftButton == MouseButtonState.Pressed) PickFromWheel(e.GetPosition(WheelCanvas));
    }

    private void Wheel_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        _dragging = false;
        WheelCanvas.ReleaseMouseCapture();
    }

    private void PickFromWheel(Point pos)
    {
        var dx = pos.X - WheelSize / 2.0;
        var dy = pos.Y - WheelSize / 2.0;
        var radius = Math.Min(Math.Sqrt(dx * dx + dy * dy), WheelSize / 2.0);
        _hue = (Math.Atan2(dx, -dy) * 180 / Math.PI + 360) % 360;
        _saturation = radius / (WheelSize / 2.0);
        System.IO.File.WriteAllText("wheel_debug.txt", $"pos=({pos.X:F1},{pos.Y:F1}) hue={_hue:F1} sat={_saturation:F3}");
        UpdatePreview();
    }

    private void BrightnessSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        _brightness = (int)e.NewValue;
        UpdatePreview();
    }

    private void HexBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter) ApplyHex();
    }

    private void HexBox_LostFocus(object sender, RoutedEventArgs e) => ApplyHex();

    private void ApplyHex()
    {
        var normalized = GraphColours.NormalizeHex(HexBox.Text);
        if (normalized is null) { HexBox.Text = ToHex(PickedColor); return; }
        var color = (Color)System.Windows.Media.ColorConverter.ConvertFromString(normalized);
        (_hue, _saturation, _brightness) = HsvFromColor(color);
        BrightnessSlider.Value = _brightness;
        UpdatePreview();
    }

    private void UpdatePreview()
    {
        if (Preview is null || HexBox is null || Selector is null) return; // slider fires during XAML load, before later controls exist
        var (r, g, b) = HsvToRgb(_hue, _saturation, _brightness / 255.0);
        PickedColor = Color.FromRgb((byte)r, (byte)g, (byte)b);
        Preview.Background = new SolidColorBrush(PickedColor);
        HexBox.Text = ToHex(PickedColor);
        // Selection ring on the wheel (angle/radius from hue/saturation).
        var angle = _hue * Math.PI / 180;
        var radius = _saturation * WheelSize / 2.0;
        Canvas.SetLeft(Selector, WheelSize / 2.0 + Math.Sin(angle) * radius - 8);
        Canvas.SetTop(Selector, WheelSize / 2.0 - Math.Cos(angle) * radius - 8);
    }

    private void Ok_Click(object sender, RoutedEventArgs e) => DialogResult = true;
    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    private static string ToHex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    private static (double hue, double saturation, int brightness) HsvFromColor(Color c)
    {
        var r = c.R / 255.0; var g = c.G / 255.0; var b = c.B / 255.0;
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var delta = max - min;
        var hue = delta == 0 ? 0 : max switch
        {
            var _ when max == r => (60 * ((g - b) / delta) + 360) % 360,
            var _ when max == g => 60 * ((b - r) / delta + 2),
            _ => 60 * ((r - g) / delta + 4),
        };
        return (hue, max == 0 ? 0 : delta / max, (int)Math.Round(max * 255));
    }

    private static (int r, int g, int b) HsvToRgb(double hue, double saturation, double value)
    {
        var c = value * saturation;
        var x = c * (1 - Math.Abs((hue / 60.0) % 2 - 1));
        var m = value - c;
        var (r, g, b) = (hue switch
        {
            < 60 => (c, x, 0.0),
            < 120 => (x, c, 0.0),
            < 180 => (0.0, c, x),
            < 240 => (0.0, x, c),
            < 300 => (x, 0.0, c),
            _ => (c, 0.0, x),
        });
        return ((int)Math.Round((r + m) * 255), (int)Math.Round((g + m) * 255), (int)Math.Round((b + m) * 255));
    }
}
