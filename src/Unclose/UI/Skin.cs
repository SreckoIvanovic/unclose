using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Unclose.Core;
using Unclose.Native;

namespace Unclose.UI;

/// <summary>Puts the colors of the chosen theme where the windows look for them, so that everything changes at once.</summary>
internal static class Skin
{
    /// <summary>The theme from the settings.</summary>
    public static Theme Chosen { get; private set; } = Themes.Enamel;

    /// <summary>The chosen theme, or the colors of Windows while a contrast theme is on.</summary>
    public static Theme Current { get; private set; } = Themes.Enamel;

    /// <summary>How much larger people want their text (Settings, Accessibility, Text size).</summary>
    public static double TextScale { get; internal set; } = 1;

    /// <summary>Whether a contrast theme of Windows is on. Those colors come before ours.</summary>
    public static bool HighContrast => PretendContrast ?? SystemParameters.HighContrast;
    internal static bool? PretendContrast { get; set; } // for tests

    /// <summary>The screen without the taskbar.</summary>
    public static Size Room => PretendRoom ?? SystemParameters.WorkArea.Size;
    internal static Size? PretendRoom { get; set; } // for tests

    public static event Action? Changed;

    public static void Use(Theme theme)
    {
        Chosen = theme;
        Refresh();
    }

    /// <summary>Again, because Windows itself may look different now.</summary>
    public static void Refresh()
    {
        Current = HighContrast ? OfWindows() : Chosen;
        var r = Application.Current.Resources;
        foreach (var (name, color) in Colors(Current)) r[name] = Brush(color);
        r["Hover"] = Brush(Current.Raised);
        r["TitleFont"] = TitleFont(Current.Look);
        r["TitleWeight"] = Current.Look is Look.Simple or Look.Drawer ? FontWeights.SemiBold : FontWeights.Normal;
        Changed?.Invoke();
    }

    /// <summary>Asks Windows how large text should be.</summary>
    public static void ReadTextScale()
    {
        try { TextScale = Math.Clamp(new Windows.UI.ViewManagement.UISettings().TextScaleFactor, 1, 2.25); }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or TypeLoadException) { TextScale = 1; }
    }

    public static (string, Rgb)[] Colors(Theme t) =>
    [
        ("Back", t.Back), ("Panel", t.Panel), ("Raised", t.Raised), ("Edge", t.Edge), ("Text", t.Text), ("Quiet", t.Quiet),
        ("Fill", t.Fill), ("OnFill", t.OnFill), ("Accent", t.Accent),
        ("Board", t.Board), ("Rim", t.Rim), ("Ink", t.Ink), ("InkQuiet", t.InkQuiet), ("Pick", t.Pick), ("OnPick", t.OnPick), ("OnPickQuiet", t.OnPickQuiet),
        ("Shut", t.Shut), ("OnShut", t.OnShut), ("OnCard", t.OnCard), ("Material", t.Material),
    ];

    public static FontFamily TitleFont(Look look) => new(look switch
    {
        Look.Sign => "Franklin Gothic Medium, Segoe UI Semibold",
        Look.Drawer => "Sitka Text, Georgia",
        Look.Tape => "Bahnschrift SemiCondensed, Bahnschrift, Segoe UI",
        _ => "Segoe UI Variable Display, Segoe UI",
    });

    public static SolidColorBrush Brush(Rgb c, byte alpha = 255)
    {
        var b = new SolidColorBrush(Color.FromArgb(alpha, c.R, c.G, c.B));
        b.Freeze();
        return b;
    }

    /// <summary>Makes the content of a window as large as Windows says text should be.</summary>
    /// <param name="width">What the content needs at least, so that it never gets larger than the screen.</param>
    /// <param name="height">The same, when it can't scroll.</param>
    /// <returns>How much larger it is now.</returns>
    public static double Scale(FrameworkElement content, double width = 0, double height = 0)
    {
        double scale = Math.Max(1, Math.Min(TextScale, Math.Min(width > 0 ? Room.Width / width : TextScale, height > 0 ? Room.Height / height : TextScale)));
        content.LayoutTransform = scale == 1 ? Transform.Identity : new ScaleTransform(scale, scale);
        return scale;
    }

    /// <summary>Whether something this wide is still on the screen when it gets as large as text should be.</summary>
    public static bool Fits(double width) => width * TextScale <= Room.Width;

    /// <summary>A title bar that goes with the theme, now and after another one is chosen.</summary>
    public static void TitleBar(Window window)
    {
        void Apply()
        {
            int dark = Current.IsDark ? 1 : 0, color = Current.Back.R | Current.Back.G << 8 | Current.Back.B << 16;
            var h = new WindowInteropHelper(window).Handle;
            _ = Win32.DwmSetWindowAttribute(h, Win32.DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
            if (!HighContrast) _ = Win32.DwmSetWindowAttribute(h, Win32.DWMWA_CAPTION_COLOR, ref color, sizeof(int)); // Windows 11 only
        }
        window.SourceInitialized += (_, _) => Apply();
        Changed += Apply;
        window.Closed += (_, _) => Changed -= Apply;
    }

    private static Theme OfWindows()
    {
        static Rgb C(Color c) => new(c.R, c.G, c.B);
        Rgb back = C(SystemColors.WindowColor), text = C(SystemColors.WindowTextColor), pick = C(SystemColors.HighlightColor), onPick = C(SystemColors.HighlightTextColor);
        return new Theme("Windows", Look.Simple, "The contrast theme of Windows.")
        {
            Back = back, Panel = back, Raised = back, Edge = text, Text = text, Quiet = text, Fill = pick, OnFill = onPick, Accent = C(SystemColors.HotTrackColor),
            Board = back, Rim = text, Ink = text, InkQuiet = text, Pick = pick, OnPick = onPick, OnPickQuiet = onPick,
        };
    }
}
