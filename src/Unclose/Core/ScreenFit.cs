namespace Unclose.Core;

public static class ScreenFit
{
    /// <summary>
    /// Keeps a window reachable. If the screen it was on is gone, it moves to the nearest one; a window that is
    /// still partly on a screen stays exactly where it was, even when it hangs over the edge.
    /// </summary>
    public static PixelRect Fit(PixelRect window, IReadOnlyList<PixelRect> screens)
    {
        if (screens.Count == 0 || window.IsEmpty) return window;

        // Enough of the title bar to grab with the mouse
        var grip = new PixelRect(window.Left, window.Top, window.Right, window.Top + Math.Min(30, window.Height));
        if (screens.Any(s => VisibleWidth(grip, s) >= Math.Min(100, window.Width) && window.Top >= s.Top - 20)) return window;

        var screen = screens.OrderByDescending(s => s.OverlapWith(window)).ThenBy(s => Distance(s, window)).First();
        int w = Math.Min(window.Width, screen.Width), h = Math.Min(window.Height, screen.Height);
        int x = Math.Clamp(window.Left, screen.Left, screen.Right - w), y = Math.Clamp(window.Top, screen.Top, screen.Bottom - h);
        return new PixelRect(x, y, x + w, y + h);
    }

    private static int VisibleWidth(PixelRect grip, PixelRect screen) =>
        Math.Min(grip.Bottom, screen.Bottom) - Math.Max(grip.Top, screen.Top) >= Math.Min(10, grip.Height)
            ? Math.Min(grip.Right, screen.Right) - Math.Max(grip.Left, screen.Left) : 0;

    private static long Distance(PixelRect s, PixelRect w)
    {
        long dx = Math.Max(0, Math.Max(s.Left - w.Right, w.Left - s.Right)), dy = Math.Max(0, Math.Max(s.Top - w.Bottom, w.Top - s.Bottom));
        return dx * dx + dy * dy;
    }
}
