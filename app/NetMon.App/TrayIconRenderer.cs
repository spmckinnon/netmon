using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using NetMon.Core;

namespace NetMon.App;

/// <summary>
/// Draws the tray icon dynamically (download over upload, arrow + number beside
/// each bar) against the fixed 1 Gbps scale in <see cref="TrayIconModel"/>.
/// Below ~110px of notify area it draws stacked colour pills instead.
///
/// Icons are built as multi-size (16/32/48) ICOs: a single 160px-wide canvas
/// got downscaled by Windows to 16–32px, which made the text unreadable. At
/// each real size the bars span the full width and the label is drawn on the
/// bar itself, in bold white.
/// </summary>
public static class TrayIconRenderer
{
    public static Icon Render(double downloadBytesPerSecond, double uploadBytesPerSecond, GraphColours colours)
    {
        var width = DetectNotifyAreaWidthPx();
        var data = TrayIconModel.Build(downloadBytesPerSecond, uploadBytesPerSecond,
            width < 0 ? int.MaxValue : width, colours); // undetectable: assume full-size bars
        return BuildMultiSizeIcon(size => data.Mode == TrayMode.Pills
            ? RenderPills(size, data)
            : RenderBars(size, data));
    }

    private static Bitmap RenderBars(int size, TrayBarData data)
    {
        var bitmap = new Bitmap(size, size);
        using var g = Graphics.FromImage(bitmap);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        var barHeight = Math.Max(4, size / 3);
        var gap = Math.Max(1, size / 16);
        var top = 1;
        DrawBar(g, size, y: top, height: barHeight, fill: data.DownloadFill,
            colour: Parse(data.DownloadColour), arrow: "↓", label: data.DownloadLabel, size);
        DrawBar(g, size, y: top + barHeight + gap, height: barHeight, fill: data.UploadFill,
            colour: Parse(data.UploadColour), arrow: "↑", label: data.UploadLabel, size);
        return bitmap;
    }

    private static void DrawBar(Graphics g, int size, int y, int height, double fill, Color colour,
        string arrow, string label, int canvasSize)
    {
        using var trackBrush = new SolidBrush(Color.FromArgb(60, 60, 60));
        using var fillBrush = new SolidBrush(colour);
        g.FillRectangle(trackBrush, new Rectangle(1, y, size - 2, height));
        if (fill > 0)
            g.FillRectangle(fillBrush, new Rectangle(1, y, Math.Max(1, (int)((size - 2) * fill)), height));

        if (canvasSize < 24) return; // 16px: bars alone carry the signal
        // Arrow at 48px only — at 32px it crowds the label out. Rate label in
        // white bold on top of the bar/track so it stays readable.
        using var textBrush = new SolidBrush(Color.White);
        using var shadowBrush = new SolidBrush(Color.FromArgb(140, 0, 0, 0));
        using var font = new Font("Segoe UI", canvasSize >= 48 ? 10f : 8.5f, FontStyle.Bold);
        var text = canvasSize >= 48 ? $"{arrow} {label}" : label;
        var textSize = g.MeasureString(text, font);
        var x = size - 2 - textSize.Width;
        var textRect = new RectangleF(x, y + (height - textSize.Height) / 2, textSize.Width, textSize.Height);
        g.DrawString(text, font, shadowBrush, new RectangleF(x + 1, textRect.Y + 1, textSize.Width, textSize.Height));
        g.DrawString(text, font, textBrush, textRect);
    }

    private static Bitmap RenderPills(int size, TrayBarData data)
    {
        var bitmap = new Bitmap(size, size);
        using var g = Graphics.FromImage(bitmap);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        var barHeight = Math.Max(4, size / 3);
        var gap = Math.Max(1, size / 16);
        DrawPill(g, size, y: 1, height: barHeight, colour: Parse(data.DownloadColour),
            text: $"↓ {data.DownloadLabel}", size);
        DrawPill(g, size, y: 1 + barHeight + gap, height: barHeight, colour: Parse(data.UploadColour),
            text: $"↑ {data.UploadLabel}", size);
        return bitmap;
    }

    private static void DrawPill(Graphics g, int size, int y, int height, Color colour, string text, int canvasSize)
    {
        using var fill = new SolidBrush(colour);
        var rect = new Rectangle(1, y, size - 2, height);
        using var path = RoundedPath(rect, Math.Min(6, height / 2));
        g.FillPath(fill, path);
        if (canvasSize < 24) return;
        using var textBrush = new SolidBrush(Color.White);
        using var font = new Font("Segoe UI", canvasSize >= 48 ? 10f : 8.5f, FontStyle.Bold);
        var pillText = canvasSize >= 48 ? text : text[2..]; // drop the arrow at 32px, like bars
        var textSize = g.MeasureString(pillText, font);
        g.DrawString(pillText, font, textBrush,
            new RectangleF((size - textSize.Width) / 2, y + (height - textSize.Height) / 2, textSize.Width, textSize.Height));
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

    /// <summary>Assemble 16/32/48 PNG entries into one ICO stream.</summary>
    private static Icon BuildMultiSizeIcon(Func<int, Bitmap> render)
    {
        var sizes = new[] { 16, 32, 48 };
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, System.Text.Encoding.Latin1, true))
        {
            writer.Write((short)0); // reserved
            writer.Write((short)1); // type: icon
            writer.Write((short)sizes.Length);
            var payloads = new List<byte[]>();
            foreach (var size in sizes)
            {
                using var bitmap = render(size);
                using var imageStream = new MemoryStream();
                bitmap.Save(imageStream, ImageFormat.Png);
                payloads.Add(imageStream.ToArray());
            }
            var offset = 6 + 16 * sizes.Length;
            for (var i = 0; i < sizes.Length; i++)
            {
                writer.Write((byte)(sizes[i] % 256)); // 256 would be 0; we never use it
                writer.Write((byte)(sizes[i] % 256));
                writer.Write((byte)0); // palette colours
                writer.Write((byte)0); // reserved
                writer.Write((short)1); // planes
                writer.Write((short)32); // bit count
                writer.Write(payloads[i].Length);
                writer.Write(offset);
                offset += payloads[i].Length;
            }
            foreach (var payload in payloads) writer.Write(payload);
            writer.Flush();
        }
        stream.Position = 0;
        return new Icon(stream);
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
