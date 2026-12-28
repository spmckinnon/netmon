namespace NetMon.Core;

/// <summary>Rectangle in screen coordinates (pixels/DIPs as supplied by the caller).</summary>
public readonly record struct HoverCardRect(double Left, double Top, double Right, double Bottom)
{
    public double Width => Right - Left;
    public double Height => Bottom - Top;
}

/// <summary>Live rates shown on the tray hover card: Internet only, stage-1 scope.</summary>
public sealed record HoverCardData(double DownloadBytesPerSecond, double UploadBytesPerSecond);

/// <summary>
/// Pure hover-card logic: clamp rates and place the card beside the tray.
/// No WPF / WinForms here so both are unit-testable; the App window renders
/// <see cref="HoverCardData"/> with <c>RateFormatter</c>.
/// </summary>
public static class HoverCardModel
{
    /// <summary>Gap between the card and the tray anchor, in px.</summary>
    public const double GapPx = 8;

    public static HoverCardData Build(double downloadBytesPerSecond, double uploadBytesPerSecond) =>
        new(Math.Max(0, downloadBytesPerSecond), Math.Max(0, uploadBytesPerSecond));

    /// <summary>
    /// Place a <paramref name="cardWidth"/> x <paramref name="cardHeight"/> card
    /// right-aligned against the tray <paramref name="anchor"/>, above it for a
    /// bottom taskbar and below it for a top taskbar (anchor in the upper half
    /// of <paramref name="bounds"/>), clamped inside <paramref name="bounds"/>.
    /// </summary>
    public static (double X, double Y) Place(double cardWidth, double cardHeight,
        HoverCardRect anchor, HoverCardRect bounds)
    {
        if (cardWidth <= 0 || cardHeight <= 0) return (bounds.Left, bounds.Top);
        var above = anchor.Top >= bounds.Top + (bounds.Height / 2);
        var x = anchor.Right - cardWidth;
        var y = above ? anchor.Top - cardHeight - GapPx : anchor.Bottom + GapPx;
        x = Math.Clamp(x, bounds.Left, Math.Max(bounds.Left, bounds.Right - cardWidth));
        y = Math.Clamp(y, bounds.Top, Math.Max(bounds.Top, bounds.Bottom - cardHeight));
        return (x, y);
    }
}
