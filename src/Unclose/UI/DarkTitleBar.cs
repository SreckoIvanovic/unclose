using System.Windows;
using System.Windows.Interop;
using Unclose.Native;

namespace Unclose.UI;

internal static class DarkTitleBar
{
    public static void Apply(Window window)
    {
        int on = 1;
        _ = Win32.DwmSetWindowAttribute(new WindowInteropHelper(window).Handle, Win32.DWMWA_USE_IMMERSIVE_DARK_MODE, ref on, sizeof(int));
    }
}
