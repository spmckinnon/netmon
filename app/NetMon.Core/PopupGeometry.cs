namespace NetMon.Core;

/// <summary>Saved tray-popup placement (WPF DIP coordinates). Persisted in
/// settings.json so drag-to-move / corner-resize survive a restart.</summary>
public sealed record PopupBounds(double Left, double Top, double Width, double Height);

/// <summary>Pure geometry for the tray popup: corner-resize math and
/// restore validation. No WPF/Win32 here, so both are unit-tested.</summary>
public static class PopupGeometry
{
    public const double MinWidth = 280;
    public const double MinHeight = 200;
    public const double MaxWidth = 1600;
    public const double MaxHeight = 1200;

    public static double ClampWidth(double width) => Math.Clamp(width, MinWidth, MaxWidth);
    public static double ClampHeight(double height) => Math.Clamp(height, MinHeight, MaxHeight);

    /// <summary>Resize from one corner or edge by (dx, dy) DIP. The opposite
    /// corner/edge stays fixed; the dragged corner/edge moves, clamped to
    /// min/max size. Edge grips move only their own axis.</summary>
    public static PopupBounds ResizeCorner(PopupBounds start, string corner, double dx, double dy)
    {
        var right = start.Left + start.Width;
        var bottom = start.Top + start.Height;
        return corner switch
        {
            "N" => new PopupBounds(
                Left: start.Left,
                Top: bottom - ClampHeight(bottom - (start.Top + dy)),
                Width: start.Width,
                Height: ClampHeight(bottom - (start.Top + dy))),
            "S" => new PopupBounds(
                Left: start.Left,
                Top: start.Top,
                Width: start.Width,
                Height: ClampHeight((start.Top + start.Height + dy) - start.Top)),
            "W" => new PopupBounds(
                Left: right - ClampWidth(right - (start.Left + dx)),
                Top: start.Top,
                Width: ClampWidth(right - (start.Left + dx)),
                Height: start.Height),
            "E" => new PopupBounds(
                Left: start.Left,
                Top: start.Top,
                Width: ClampWidth((start.Left + start.Width + dx) - start.Left),
                Height: start.Height),
            "NW" => new PopupBounds(
                Left: right - ClampWidth(right - (start.Left + dx)),
                Top: bottom - ClampHeight(bottom - (start.Top + dy)),
                Width: ClampWidth(right - (start.Left + dx)),
                Height: ClampHeight(bottom - (start.Top + dy))),
            "NE" => new PopupBounds(
                Left: start.Left,
                Top: bottom - ClampHeight(bottom - (start.Top + dy)),
                Width: ClampWidth((start.Left + start.Width + dx) - start.Left),
                Height: ClampHeight(bottom - (start.Top + dy))),
            "SW" => new PopupBounds(
                Left: right - ClampWidth(right - (start.Left + dx)),
                Top: start.Top,
                Width: ClampWidth(right - (start.Left + dx)),
                Height: ClampHeight((start.Top + start.Height + dy) - start.Top)),
            "SE" => new PopupBounds(
                Left: start.Left,
                Top: start.Top,
                Width: ClampWidth((start.Left + start.Width + dx) - start.Left),
                Height: ClampHeight((start.Top + start.Height + dy) - start.Top)),
            _ => start,
        };
    }

    /// <summary>True when at least 60px of the width and 24px of the height
    /// fall inside some screen — a saved spot on a since-unplugged monitor
    /// falls back to the default placement instead of vanishing.</summary>
    public static bool IsVisibleOnAnyScreen(PopupBounds bounds,
        IReadOnlyList<(double Left, double Top, double Right, double Bottom)> screens)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0) return false;
        var right = bounds.Left + bounds.Width;
        var bottom = bounds.Top + bounds.Height;
        foreach (var (l, t, r, b) in screens)
        {
            if (Math.Min(right, r) - Math.Max(bounds.Left, l) >= 60
                && Math.Min(bottom, b) - Math.Max(bounds.Top, t) >= 24)
                return true;
        }
        return false;
    }
}
