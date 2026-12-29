using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Unclose.Core;
using Unclose.UI;

namespace Unclose.Pictures;

/// <summary>The stand-ins: a desktop, windows, a mouse and keys that belong to nobody.</summary>
internal static class Props
{
    public static readonly FontFamily Signs = new("Franklin Gothic Medium"), Plain = new("Segoe UI Variable Text, Segoe UI");

    public static SolidColorBrush B(string color, byte alpha = 255) => Skin.Brush(Rgb.Parse(color), alpha);
    public static Pen P(string color, double width) => new(B(color), width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };

    public static FormattedText Text(string text, double size, Brush brush, FontFamily? font = null, bool bold = false) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(font ?? Plain, FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal), size, brush, 1.5);

    public static readonly Drawing Folder = Draw(dc =>
    {
        dc.DrawGeometry(B("#DDA02B"), null, Geometry.Parse("M 2,7 Q 2,5 4,5 L 12,5 L 15,8 L 28,8 Q 30,8 30,10 L 30,25 L 2,25 Z"));
        dc.DrawRoundedRectangle(B("#F7CB57"), null, new Rect(2, 10, 28, 17), 2, 2);
    });
    public static readonly Drawing Document = Draw(dc => Page(dc, "#2F6FC4")), Sheet = Draw(dc => Page(dc, "#23805A"));
    public static readonly Drawing Player = Draw(dc =>
    {
        dc.DrawRoundedRectangle(B("#8A3F8F"), null, new Rect(2, 2, 28, 28), 7, 7);
        dc.DrawGeometry(Brushes.White, null, Geometry.Parse("M 12,9 L 24,16 L 12,23 Z"));
    });
    public static readonly Drawing Globe = Draw(dc =>
    {
        dc.DrawEllipse(B("#2C8C99"), null, new Point(16, 16), 14, 14);
        var line = new Pen(Brushes.White, 1.6);
        dc.DrawEllipse(null, line, new Point(16, 16), 6, 14);
        dc.DrawLine(line, new Point(2, 16), new Point(30, 16));
    });

    private static void Page(DrawingContext dc, string color)
    {
        dc.DrawGeometry(B(color), null, Geometry.Parse("M 5,4 Q 5,2 7,2 L 20,2 L 27,9 L 27,28 Q 27,30 25,30 L 7,30 Q 5,30 5,28 Z"));
        dc.DrawGeometry(B("#FFFFFF", 110), null, Geometry.Parse("M 20,2 L 27,9 L 20,9 Z"));
        for (int i = 0; i < 4; i++) dc.DrawRoundedRectangle(B("#FFFFFF", 220), null, new Rect(9, 13 + i * 4, i == 3 ? 8 : 14, 1.8), 1, 1);
    }

    public static Drawing Draw(Action<DrawingContext> draw)
    {
        var group = new DrawingGroup();
        using (var dc = group.Open()) draw(dc);
        group.Freeze();
        return group;
    }

    public static ImageSource Image(Drawing drawing)
    {
        // With its full square, so that all of them end up equally large
        var image = new DrawingImage(Draw(dc => { dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, 32, 32)); dc.DrawDrawing(drawing); }));
        image.Freeze();
        return image;
    }

    /// <summary>Hills on a clear day, 1280 x 720.</summary>
    public static readonly Drawing Desktop = Draw(dc =>
    {
        dc.DrawRectangle(new LinearGradientBrush(Rgb2("#BCD8DC"), Rgb2("#F3E7CF"), 90), null, new Rect(0, 0, 1280, 720));
        dc.DrawEllipse(B("#FFF6DD"), null, new Point(1010, 250), 62, 62);
        dc.DrawGeometry(B("#A9C6BC"), null, Geometry.Parse("M 0,430 C 180,330 330,350 520,420 C 720,490 900,330 1280,410 L 1280,720 L 0,720 Z"));
        dc.DrawGeometry(B("#8DB3A4"), null, Geometry.Parse("M 0,520 C 260,440 470,540 700,510 C 930,480 1080,430 1280,500 L 1280,720 L 0,720 Z"));
        dc.DrawGeometry(B("#EFE9DA"), null, Geometry.Parse("M 0,610 C 300,560 520,600 760,590 C 980,580 1130,560 1280,585 L 1280,720 L 0,720 Z"));
    });
    /// <summary>What covers it when the sun is down.</summary>
    public static readonly Drawing Night = Draw(dc =>
    {
        dc.DrawRectangle(B("#101A38", 214), null, new Rect(0, 0, 1280, 720));
        dc.DrawEllipse(B("#F4EFD8"), null, new Point(1010, 250), 44, 44);
        for (int i = 0; i < 46; i++) dc.DrawEllipse(B("#F4F6FF", (byte)(90 + i * 53 % 150)), null, new Point(i * 397 % 1280, i * 211 % 330 + 10), 1 + i % 3 * 0.4, 1 + i % 3 * 0.4);
    });
    private static Color Rgb2(string color) => B(color).Color;

    public static readonly Drawing Mouse = Draw(dc =>
        dc.DrawGeometry(Brushes.White, P("#1B1E22", 1.6), Geometry.Parse("M 0,0 L 0,21 L 5.2,16.4 L 8.8,24.6 L 12.4,23 L 8.9,15 L 15.6,15 Z")));

    // ---- Windows ----

    public static void Frame(DrawingContext dc, double w, double h, string back, string edge)
    {
        for (int i = 9; i > 0; i--) dc.DrawRoundedRectangle(B("#0E1A1C", 9), null, new Rect(-i * 2, -i * 2 + 7, w + i * 4, h + i * 4), 8 + i * 2, 8 + i * 2);
        dc.DrawRoundedRectangle(B(back), P(edge, 1), new Rect(0, 0, w, h), 8, 8);
    }

    public static void Buttons(DrawingContext dc, double w, string color)
    {
        var pen = P(color, 1.3);
        double y = 17;
        dc.DrawLine(pen, new Point(w - 26, y - 5), new Point(w - 16, y + 5));
        dc.DrawLine(pen, new Point(w - 26, y + 5), new Point(w - 16, y - 5));
        dc.DrawRectangle(null, pen, new Rect(w - 70, y - 4.5, 9, 9));
        dc.DrawLine(pen, new Point(w - 116, y), new Point(w - 106, y));
    }

    public static Drawing FolderWindow(double w, double h, params string[] tabs) => Draw(dc =>
    {
        Frame(dc, w, h, "#FBFBFC", "#B4BDC0");
        dc.DrawGeometry(B("#E3E9EA"), null, Geometry.Parse(FormattableString.Invariant($"M 0,34 L 0,8 Q 0,0 8,0 L {w - 8},0 Q {w},0 {w},8 L {w},34 Z")));
        for (int i = 0; i < tabs.Length; i++)
        {
            double x = 8 + i * 138;
            if (i == 0) dc.DrawRoundedRectangle(B("#FBFBFC"), null, new Rect(x, 6, 134, 34), 7, 7);
            Icon(dc, Folder, x + 10, 12, 15);
            dc.DrawText(Text(tabs[i], 12, B("#22292B")), new Point(x + 32, 11));
            if (i > 0) dc.DrawLine(P("#BCC6C8", 1), new Point(x, 12), new Point(x, 26));
        }
        Buttons(dc, w, "#3A4447");
        dc.DrawRoundedRectangle(B("#FFFFFF"), P("#D7DDDF", 1), new Rect(96, 42, w - 250, 26), 5, 5);
        dc.DrawRoundedRectangle(B("#FFFFFF"), P("#D7DDDF", 1), new Rect(w - 142, 42, 128, 26), 5, 5);
        dc.DrawText(Text(tabs[0], 12, B("#3A4447")), new Point(108, 47));
        foreach (int i in new[] { 0, 1, 2 }) dc.DrawGeometry(null, P(i == 1 ? "#B8C1C3" : "#3A4447", 1.4), Geometry.Parse(FormattableString.Invariant(i == 0 ? $"M 26,50 L 21,55 L 26,60" : i == 1 ? $"M 46,50 L 51,55 L 46,60" : (FormattableString)$"M 71,59 L 71,51 M 67,55 L 71,51 L 75,55")));
        dc.DrawLine(P("#E1E6E7", 1), new Point(0, 76), new Point(w, 76));
        for (int i = 0; i < 6; i++)
        {
            if (i == 1) dc.DrawRoundedRectangle(B("#E3E9EA"), null, new Rect(8, 88 + i * 30, 124, 26), 5, 5);
            Icon(dc, Folder, 16, 93 + i * 30, 15);
            dc.DrawRoundedRectangle(B("#8B979A"), null, new Rect(40, 98 + i * 30, new[] { 34, 66, 52, 60, 44, 58 }[i], 5), 2, 2);
        }
        dc.DrawLine(P("#E1E6E7", 1), new Point(140, 76), new Point(140, h - 1));
        int columns = (int)((w - 160) / 100);
        for (int i = 0; i < columns * (int)((h - 90) / 100); i++)
        {
            double x = 156 + i % columns * 100, y = 92 + i / columns * 100;
            Icon(dc, i < 3 ? Folder : i % 3 == 0 ? Sheet : Document, x + 24, y, 48);
            double name = new[] { 54, 40, 62, 48, 58 }[i % 5];
            dc.DrawRoundedRectangle(B("#69767A"), null, new Rect(x + 48 - name / 2, y + 60, name, 5), 2, 2);
        }
    });

    public static Drawing DocumentWindow(double w, double h, string name) => Draw(dc =>
    {
        Frame(dc, w, h, "#E9EDF1", "#B4BDC0");
        dc.DrawGeometry(B("#2F5FA3"), null, Geometry.Parse(FormattableString.Invariant($"M 0,34 L 0,8 Q 0,0 8,0 L {w - 8},0 Q {w},0 {w},8 L {w},34 Z")));
        Icon(dc, Document, 10, 9, 16);
        dc.DrawText(Text(name, 12, Brushes.White), new Point(34, 9));
        Buttons(dc, w, "#FFFFFF");
        dc.DrawRectangle(B("#F8FAFB"), null, new Rect(0.5, 34, w - 1, 40));
        for (int i = 0; i < 9; i++) dc.DrawRoundedRectangle(B(i % 4 == 0 ? "#2F5FA3" : "#C3CCD3"), null, new Rect(16 + i * 30, 46, 18, 16), 3, 3);
        double x = w * 0.14, wide = w * 0.72;
        dc.PushClip(new RectangleGeometry(new Rect(1, 74, w - 2, h - 82)));
        dc.DrawRectangle(Brushes.White, P("#D3DADF", 1), new Rect(x, 92, wide, h));
        dc.DrawText(Text("Report", 24, B("#22303F"), Signs), new Point(x + 34, 116));
        for (int i = 0; i < 14; i++) dc.DrawRoundedRectangle(B("#C4CBD0"), null, new Rect(x + 34, 160 + i * 17 + i / 4 * 12, (wide - 68) * (i % 4 == 3 ? 0.55 : 1 - i % 3 * 0.05), 6), 2, 2);
        dc.Pop();
    });

    public static Drawing PlayerWindow(double w, double h) => Draw(dc =>
    {
        Frame(dc, w, h, "#2B2130", "#4A3C50");
        Icon(dc, Player, 10, 9, 16);
        dc.DrawText(Text("Player", 12, B("#EDE4F0")), new Point(34, 9));
        Buttons(dc, w, "#EDE4F0");
        for (int i = 0; i < 34; i++)
        {
            double tall = (0.25 + 0.75 * Math.Abs(Math.Sin(i * 0.9) * Math.Cos(i * 0.37))) * (h - 140);
            dc.DrawRoundedRectangle(B(i < 14 ? "#D98BDF" : "#64516B"), null, new Rect(24 + i * (w - 48) / 34, 50 + (h - 140 - tall) / 2, (w - 48) / 34 - 4, tall), 2, 2);
        }
        dc.DrawEllipse(B("#D98BDF"), null, new Point(w / 2, h - 42), 20, 20);
        dc.DrawGeometry(B("#2B2130"), null, Geometry.Parse(FormattableString.Invariant($"M {w / 2 - 5},{h - 51} L {w / 2 + 10},{h - 42} L {w / 2 - 5},{h - 33} Z")));
    });

    private static void Icon(DrawingContext dc, Drawing icon, double x, double y, double size)
    {
        dc.PushTransform(new MatrixTransform(size / 32, 0, 0, size / 32, x, y));
        dc.DrawDrawing(icon);
        dc.Pop();
    }

    /// <summary>Ctrl, Shift and T around the middle of a line.</summary>
    public static void Keys(DrawingContext dc, double x, double y, double down)
    {
        var keys = new[] { ("Ctrl", 74.0), ("Shift", 84.0), ("T", 54.0) };
        x -= (keys.Sum(k => k.Item2) + 20) / 2;
        foreach (var (name, wide) in keys)
        {
            dc.DrawRoundedRectangle(B("#8C9A98"), null, new Rect(x, y + 5, wide, 48), 8, 8);
            dc.DrawRoundedRectangle(B(down > 0.5 ? "#17684A" : "#FFFFFF"), P(down > 0.5 ? "#0F4732" : "#8C9A98", 1), new Rect(x, y + down * 4, wide, 48), 8, 8);
            var text = Text(name, 19, down > 0.5 ? Brushes.White : B("#22302D"), Signs);
            dc.DrawText(text, new Point(x + (wide - text.Width) / 2, y + down * 4 + (48 - text.Height) / 2));
            x += wide + 10;
        }
    }
}
