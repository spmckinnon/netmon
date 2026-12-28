using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Text;

namespace NetMon.App;

/// <summary>
/// Renders the tray icon on demand (same arrows/background as the static
/// Assets/NetMon.ico). The highlighted arrow (rate at/above the threshold for
/// over 2s) gets a brighter gradient, a glow fringe and a thicker white
/// outline; the other arrow stays in its normal colours. Regenerated only
/// when the highlight state changes, so the poll loop does no icon work.
/// </summary>
public static class TrayIconFactory
{
    private const int Size = 256;

    // Arrow outlines in 256-space (see Assets/NetMon.ico): up = green, down = blue.
    private static readonly Point[] UpArrow =
    {
        new(49, 232), new(49, 88), new(20, 88), new(64, 24),
        new(108, 88), new(79, 88), new(79, 232),
    };
    private static readonly Point[] DownArrow =
    {
        new(177, 24), new(177, 168), new(148, 168), new(192, 232),
        new(236, 168), new(207, 168), new(207, 24),
    };

    /// <summary>Highlight state per arrow: off, warm (pulse trough) or hot
    /// (pulse peak). Pass <paramref name="pulseOn"/> false to render the
    /// warm trough for highlighted arrows.</summary>
    public enum ArrowState { Off, Warm, Hot }

    public static Icon Create(bool highlightDownload, bool highlightUpload, bool pulseOn = true)
    {
        using var bmp = Render(highlightDownload, highlightUpload, pulseOn);
        using var ms = new MemoryStream();
        WriteIco(ms, bmp, new[] { 48, 32, 16 });
        ms.Position = 0;
        return new Icon(ms);
    }

    private static Bitmap Render(bool highlightDownload, bool highlightUpload, bool pulseOn)
    {
        var bmp = new Bitmap(Size, Size, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;

        // Rounded-square background, diagonal gradient (same as the static icon).
        using (var bgPath = RoundedRectPath(new Rectangle(0, 0, Size, Size), 56))
        using (var bg = new LinearGradientBrush(new Rectangle(0, 0, Size, Size),
                   Color.FromArgb(0x1B, 0x3A, 0x5C), Color.FromArgb(0x12, 0x3B, 0x2C), -45f))
            g.FillPath(bg, bgPath);

        DrawArrow(g, DownArrow, highlightDownload ? (pulseOn ? ArrowState.Hot : ArrowState.Warm) : ArrowState.Off,
            Color.FromArgb(0x40, 0xC4, 0xFF), Color.FromArgb(0x15, 0x65, 0xFF),
            Color.FromArgb(0x40, 0xC4, 0xFF), Color.FromArgb(0x29, 0xB6, 0xF6),
            Color.FromArgb(0xB3, 0xE5, 0xFF), Color.FromArgb(0x40, 0xC4, 0xFF));
        DrawArrow(g, UpArrow, highlightUpload ? (pulseOn ? ArrowState.Hot : ArrowState.Warm) : ArrowState.Off,
            Color.FromArgb(0x69, 0xF0, 0xAE), Color.FromArgb(0x00, 0xC8, 0x53),
            Color.FromArgb(0x69, 0xF0, 0xAE), Color.FromArgb(0x00, 0xE6, 0x76),
            Color.FromArgb(0xA7, 0xFF, 0xEB), Color.FromArgb(0x69, 0xF0, 0xAE));
        return bmp;
    }

    private static void DrawArrow(Graphics g, Point[] points, ArrowState state,
        Color normalTop, Color normalBottom, Color warmTop, Color warmBottom,
        Color hotTop, Color hotBottom)
    {
        using var path = new GraphicsPath();
        path.AddPolygon(points);
        var bounds = path.GetBounds();
        var (top, bottom) = state switch
        {
            ArrowState.Hot => (hotTop, hotBottom),
            ArrowState.Warm => (warmTop, warmBottom),
            _ => (normalTop, normalBottom),
        };
        using (var fill = new LinearGradientBrush(bounds, top, bottom, 270f))
            g.FillPath(fill, path);
        if (state == ArrowState.Hot)
        {
            // Glow fringe behind the fill, then a bold white outline.
            using var glow = new Pen(Color.FromArgb(110, normalTop), 14) { LineJoin = LineJoin.Round };
            using var glow2 = new Pen(Color.FromArgb(170, normalTop), 6) { LineJoin = LineJoin.Round };
            g.DrawPath(glow, path);
            g.DrawPath(glow2, path);
            using var outline = new Pen(Color.FromArgb(255, 255, 255, 255), 4) { LineJoin = LineJoin.Round };
            g.DrawPath(outline, path);
        }
        else if (state == ArrowState.Warm)
        {
            using var outline = new Pen(Color.FromArgb(200, 255, 255, 255), 3) { LineJoin = LineJoin.Round };
            g.DrawPath(outline, path);
        }
        else
        {
            using var outline = new Pen(Color.FromArgb(128, 255, 255, 255), 2) { LineJoin = LineJoin.Round };
            g.DrawPath(outline, path);
        }
    }

    private static GraphicsPath RoundedRectPath(Rectangle rect, int radius)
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

    /// <summary>Writes an ICO (PNG-compressed frames) with one frame per size.</summary>
    private static void WriteIco(Stream stream, Bitmap source, int[] sizes)
    {
        var frames = new List<byte[]>();
        foreach (var size in sizes)
        {
            using var frame = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using var g = Graphics.FromImage(frame);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.DrawImage(source, new Rectangle(0, 0, size, size));
            using var ms = new MemoryStream();
            frame.Save(ms, ImageFormat.Png);
            frames.Add(ms.ToArray());
        }

        using var bw = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        bw.Write((short)0); bw.Write((short)1); bw.Write((short)frames.Count);
        var offset = 6 + 16 * frames.Count;
        for (var i = 0; i < sizes.Length; i++)
        {
            bw.Write((byte)(sizes[i] % 256)); // 0 would mean 256; we never use it
            bw.Write((byte)(sizes[i] % 256));
            bw.Write((byte)0); bw.Write((byte)0); // palette colours, reserved
            bw.Write((short)1); bw.Write((short)32);
            bw.Write(frames[i].Length); bw.Write(offset);
            offset += frames[i].Length;
        }
        foreach (var frame in frames) bw.Write(frame);
    }
}
