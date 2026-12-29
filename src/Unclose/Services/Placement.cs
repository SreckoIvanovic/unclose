using System.Runtime.InteropServices;
using Unclose.Core;
using Unclose.Native;

namespace Unclose.Services;

/// <summary>Reads where a window is and puts another one in the same spot. Everything is in physical pixels.</summary>
public static class Placement
{
    public static WindowPlace? Read(IntPtr h)
    {
        var p = new Win32.WINDOWPLACEMENT { length = Marshal.SizeOf<Win32.WINDOWPLACEMENT>() };
        if (!Win32.GetWindowPlacement(h, ref p)) return null;

        bool minimized = p.showCmd == Win32.SW_SHOWMINIMIZED;
        bool maximized = p.showCmd == Win32.SW_SHOWMAXIMIZED || (minimized && (p.flags & Win32.WPF_RESTORETOMAXIMIZED) != 0);
        // The normal rectangle ignores snapping to a side of the screen, so a visible window is measured directly.
        if (!minimized && !maximized && Win32.GetWindowRect(h, out var r)) return new WindowPlace(ToPixels(r), false);

        var (dx, dy) = WorkspaceOffset(p.normal);
        var n = p.normal;
        return new WindowPlace(new PixelRect(n.Left + dx, n.Top + dy, n.Right + dx, n.Bottom + dy), maximized);
    }

    public static void Apply(IntPtr h, WindowPlace place)
    {
        var b = ScreenFit.Fit(place.Bounds, WorkAreas());
        if (b.IsEmpty) return;

        var p = new Win32.WINDOWPLACEMENT { length = Marshal.SizeOf<Win32.WINDOWPLACEMENT>() };
        Win32.GetWindowPlacement(h, ref p);
        var rect = new Win32.RECT { Left = b.Left, Top = b.Top, Right = b.Right, Bottom = b.Bottom };
        var (dx, dy) = WorkspaceOffset(rect);
        p.flags = 0;
        p.showCmd = place.Maximized ? Win32.SW_SHOWMAXIMIZED : Win32.SW_SHOWNORMAL;
        p.normal = new Win32.RECT { Left = b.Left - dx, Top = b.Top - dy, Right = b.Right - dx, Bottom = b.Bottom - dy };
        Win32.SetWindowPlacement(h, ref p);
        if (place.Maximized) return;

        // Moving to a screen with another scale makes the window resize itself, so the size is set once more.
        for (int i = 0; i < 2 && Win32.GetWindowRect(h, out var now) && ToPixels(now) != b; i++)
            Win32.SetWindowPos(h, IntPtr.Zero, b.Left, b.Top, b.Width, b.Height, Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE);
    }

    /// <summary>For a maximized window this includes the size it has when it is restored.</summary>
    public static bool IsAt(IntPtr h, WindowPlace place) =>
        Read(h) is { } now && now.Maximized == place.Maximized && now.Bounds == ScreenFit.Fit(place.Bounds, WorkAreas());

    public static List<PixelRect> WorkAreas()
    {
        var list = new List<PixelRect>();
        Win32.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (m, _, _, _) =>
        {
            var mi = new Win32.MONITORINFO { cbSize = Marshal.SizeOf<Win32.MONITORINFO>() };
            if (Win32.GetMonitorInfo(m, ref mi)) list.Add(ToPixels(mi.rcWork));
            return true;
        }, IntPtr.Zero);
        return list;
    }

    private static PixelRect ToPixels(Win32.RECT r) => new(r.Left, r.Top, r.Right, r.Bottom);

    /// <summary>Window placements are measured from the work area, so a taskbar on the left or on top shifts them.</summary>
    private static (int X, int Y) WorkspaceOffset(Win32.RECT r)
    {
        var mi = new Win32.MONITORINFO { cbSize = Marshal.SizeOf<Win32.MONITORINFO>() };
        return Win32.GetMonitorInfo(Win32.MonitorFromRect(ref r, 2), ref mi)
            ? (mi.rcWork.Left - mi.rcMonitor.Left, mi.rcWork.Top - mi.rcMonitor.Top) : (0, 0);
    }
}
