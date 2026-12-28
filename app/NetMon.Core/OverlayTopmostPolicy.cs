namespace NetMon.Core;

/// <summary>Pure decisions for the floating overlay's topmost reasserts.
///
/// The overlay polls the foreground window cheaply (one GetForegroundWindow +
/// GetWindowRect) and reasserts HWND_TOPMOST when:
///  - it has never reasserted, or the minimum interval has elapsed, or
///  - the foreground window changed, or fullscreen state flipped
///    (full-screen game/video starting or exiting, NVIDIA-style overlays).
/// No WPF/Win32 here, so the interval and fullscreen rules are unit-tested.
/// </summary>
public static class OverlayTopmostPolicy
{
    /// <summary>Minimum time between unconditional reasserts. Polling is
    /// faster than this, so a fullscreen transition reasserts promptly
    /// without SetWindowPos being spammed every poll.</summary>
    public static readonly TimeSpan DefaultReassertInterval = TimeSpan.FromSeconds(1);

    public static bool ShouldReassert(DateTimeOffset now, DateTimeOffset? lastReassert,
        bool foregroundChanged, bool fullscreenStateChanged,
        TimeSpan? interval = null)
    {
        if (lastReassert is null) return true;
        if (foregroundChanged || fullscreenStateChanged) return true;
        return now - lastReassert.Value >= (interval ?? DefaultReassertInterval);
    }

    /// <summary>True when a window rect covers (within a small tolerance for
    /// borders/DPI) the whole screen rect. Coordinates are raw device px,
    /// so negative multi-monitor origins are handled by comparing extents.</summary>
    public static bool IsFullscreenWindow(
        int windowLeft, int windowTop, int windowRight, int windowBottom,
        int screenLeft, int screenTop, int screenRight, int screenBottom,
        int tolerancePx = 2)
    {
        return windowLeft <= screenLeft + tolerancePx
            && windowTop <= screenTop + tolerancePx
            && windowRight >= screenRight - tolerancePx
            && windowBottom >= screenBottom - tolerancePx;
    }
}
