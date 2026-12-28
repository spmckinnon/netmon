using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using NetMon.Core;

namespace NetMon.App;

/// <summary>
/// Draws the tray icon dynamically (download over upload, arrow + number
/// beside each bar) against the fixed 1 Gbps scale in <see cref="TrayIconModel"/>.
/// Below ~110px of notify area it draws stacked colour pills instead.
/// </summary>
public static class TrayIconRenderer
{
    private const int BarCanvasWidth = 160;
    private const int PillCanvasWidth = 64;
    private const int CanvasHeight = 32;

    public static Icon Render(double downloadBytesPerSecond, double uploadBytesPerSecond, GraphColours colours)
    {
        var width = DetectNotifyAreaWidthPx();
        var data = TrayIconModel.Build(downloadBytesPerSecond, uploadBytesPerSecond,
            width < 0 ? int.MaxValue : width, colours); // undetectable: assume full-size bars
        return data.Mode == TrayMode.Pills ? RenderPills(data) : RenderBars(data);
    }

    private static Icon RenderBars(TrayBarData data)
    {
        using var bitmap = new Bitmap(BarCanvasWidth, CanvasHeight);
        using var g = Graphics.FromImage(bitmap);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        using var font = new Font("Segoe UI", 8f, FontStyle.Bold);

        DrawBar(g, y: 3, height: 12, fill: data.DownloadFill, colour: Parse(data.DownloadColour),
            arrow: "↓", label: data.DownloadLabel, font: font);
        DrawBar(g, y: 17, height: 12, fill: data.UploadFill, colour: Parse(data.UploadColour),
            arrow: "↑", label: data.UploadLabel, font: font);

        return Icon.FromHandle(bitmap.GetHicon());
    }

    private static void DrawBar(Graphics g, int y, int height, double fill, Color colour,
        string arrow, string label, Font font)
    {
        const int trackX = 2, trackWidth = 92;
        using var trackBrush = new SolidBrush(Color.FromArgb(120, 120, 120));
        using var fillBrush = new SolidBrush(colour);
        using var pen = new Pen(Color.FromArgb(200, 200, 200));
        var track = new Rectangle(trackX, y, trackWidth, height);
        g.FillRectangle(trackBrush, track);
        if (fill > 0)
            g.FillRectangle(fillBrush, new Rectangle(trackX, y, Math.Max(1, (int)(trackWidth * fill)), height));
        g.DrawRectangle(pen, track);

        using var textBrush = new SolidBrush(Color.White);
        var text = $"{arrow} {label}";
        var textRect = new Rectangle(trackX + trackWidth + 4, y - 1, BarCanvasWidth - trackX - trackWidth - 6, height + 2);
        g.DrawString(text, font, textBrush, textRect);
    }

    private static Icon RenderPills(TrayBarData data)
    {
        using var bitmap = new Bitmap(PillCanvasWidth, CanvasHeight);
        using var g = Graphics.FromImage(bitmap);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        using var font = new Font("Segoe UI", 8f, FontStyle.Bold);
        using var textBrush = new SolidBrush(Color.White);

        DrawPill(g, y: 2, height: 13, colour: Parse(data.DownloadColour), text: $"↓ {data.DownloadLabel}", font: font, brush: textBrush);
        DrawPill(g, y: 17, height: 13, colour: Parse(data.UploadColour), text: $"↑ {data.UploadLabel}", font: font, brush: textBrush);
        return Icon.FromHandle(bitmap.GetHicon());
    }

    private static void DrawPill(Graphics g, int y, int height, Color colour, string text, Font font, Brush brush)
    {
        using var fill = new SolidBrush(colour);
        var rect = new Rectangle(1, y, PillCanvasWidth - 2, height);
        using var path = RoundedPath(rect, 6);
        g.FillPath(fill, path);
        g.DrawString(text, font, brush, new RectangleF(6, y - 1, PillCanvasWidth - 12, height + 2));
    }

    private static GraphicsPath RoundedPath(Rectangle rect, int radius)
    {
        var path = new GraphicsPath();
        var d = radius * 2;
        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    private static Color Parse(string hex)
    {
        try { return ColorTranslator.FromHtml(hex); }
        catch { return Color.Gray; }
    }

    /// <summary>Width of the taskbar notify area in px, or -1 if undetectable
    /// (caller then defaults to bars). Uses the real TrayNotifyWnd rect.</summary>
    private static int DetectNotifyAreaWidthPx()
    {
        try
        {
            var tray = FindWindow("Shell_TrayWnd", null);
            if (tray == IntPtr.Zero) return -1;
            var notify = FindWindowEx(tray, IntPtr.Zero, "TrayNotifyWnd", null);
            if (notify == IntPtr.Zero) return -1;
            return GetWindowRect(notify, out var rect) ? rect.Right - rect.Left : -1;
        }
        catch { return -1; }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")]
    private static extern IntPtr FindWindow(string? lpClassName, string? lpWindowName);

    [DllImport("user32.dll")]
    private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr childAfter, string? lpClassName, string? lpWindowName);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out Rect rect);
}
