using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Unclose.Core;

namespace Unclose.UI;

/// <summary>A small drawing of a theme, for choosing one in the settings.</summary>
internal sealed class ThemeSample(Theme theme) : FrameworkElement
{
    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h), 7, 7));
        Rgb wall = theme.Look == Look.Sign ? theme.Shut == theme.Board ? theme.Panel : new Rgb(0xC9, 0xD3, 0xD3) : theme.Back;
        dc.DrawRectangle(Skin.Brush(wall), null, new Rect(0, 0, w, h));
        switch (theme.Look)
        {
            case Look.Sign: Sign(dc, w, h); break;
            case Look.Drawer: Drawer(dc, w, h); break;
            case Look.Tape: Tape(dc, w, h); break;
            default: Card(dc, w, h); break;
        }
        dc.Pop();
    }

    private void Sign(DrawingContext dc, double w, double h)
    {
        bool neon = theme.Shut == theme.Board;
        var cord = new Pen(Skin.Brush(neon ? theme.Raised : new Rgb(0x2A, 0x2E, 0x2F)), 1.5);
        dc.DrawLine(cord, new Point(w / 2, -6), new Point(w * 0.27, h * 0.34));
        dc.DrawLine(cord, new Point(w / 2, -6), new Point(w * 0.73, h * 0.34));
        var plate = new Rect(w * 0.18, h * 0.32, w * 0.64, h * 0.5);
        dc.DrawRoundedRectangle(Skin.Brush(theme.Board), null, plate, 5, 5);
        if (neon) dc.DrawRoundedRectangle(null, new Pen(Skin.Brush(theme.Rim, 70), 5), Rect.Inflate(plate, -4, -4), 3, 3);
        dc.DrawRoundedRectangle(null, new Pen(Skin.Brush(theme.Rim), 1.6), Rect.Inflate(plate, -4, -4), 3, 3);
        var word = new FormattedText("Open", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(Skin.TitleFont(Look.Sign), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
            h * 0.27, Skin.Brush(theme.Rim), VisualTreeHelper.GetDpi(this).PixelsPerDip);
        dc.DrawText(word, new Point((w - word.Width) / 2, plate.Top + (plate.Height - word.Height) / 2));
    }

    private void Drawer(DrawingContext dc, double w, double h)
    {
        var edge = new Pen(new SolidColorBrush(Color.FromArgb(70, 0, 0, 0)), 0.8);
        for (int i = 3; i >= 0; i--)
        {
            double top = h * (0.44 - i * 0.12), left = w * (0.12 + i % 3 * 0.17);
            var brush = Skin.Brush(theme.Cards[i]);
            dc.DrawRoundedRectangle(brush, edge, new Rect(left, top, w * 0.36, 14), 3, 3);
            dc.DrawRoundedRectangle(brush, edge, new Rect(w * 0.1, top + 8, w * 0.8, h), 3, 3);
        }
        dc.DrawRectangle(Skin.Brush(theme.Material), new Pen(Skin.Brush(theme.Rim), 1.5), new Rect(w * 0.05, h * 0.7, w * 0.9, h));
        dc.DrawRoundedRectangle(Skin.Brush(theme.Pick), new Pen(Skin.Brush(theme.Rim), 1), new Rect(w * 0.36, h * 0.78, w * 0.28, h * 0.12), 1.5, 1.5);
    }

    private void Tape(DrawingContext dc, double w, double h)
    {
        dc.DrawRoundedRectangle(Skin.Brush(theme.Board), new Pen(Skin.Brush(theme.Rim), 1.2), new Rect(w * 0.1, h * 0.13, w * 0.8, h * 0.74), 4, 4);
        double y = h * 0.44, r = h * 0.2;
        dc.DrawLine(new Pen(Skin.Brush(theme.Material), 2), new Point(w * 0.3, h * 0.72), new Point(w * 0.7, h * 0.72));
        foreach (var (x, pack) in new[] { (w * 0.32, 0.85), (w * 0.68, 0.6) })
        {
            dc.DrawEllipse(null, new Pen(Skin.Brush(theme.InkQuiet), 1), new Point(x, y), r, r);
            dc.DrawEllipse(Skin.Brush(theme.Material), null, new Point(x, y), r * pack, r * pack);
            dc.DrawEllipse(Skin.Brush(theme.Ink), null, new Point(x, y), r * 0.34, r * 0.34);
        }
        dc.DrawRectangle(Skin.Brush(theme.Fill), null, new Rect(w * 0.44, h * 0.66, w * 0.12, h * 0.12));
    }

    private void Card(DrawingContext dc, double w, double h)
    {
        dc.DrawRectangle(Skin.Brush(theme.Raised), null, new Rect(0, 0, w, h));
        dc.DrawRoundedRectangle(Skin.Brush(theme.Board), new Pen(Skin.Brush(theme.Rim), 1), new Rect(w * 0.14, h * 0.3, w * 0.72, h * 0.42), 7, 7);
        dc.DrawRoundedRectangle(Skin.Brush(theme.Accent), null, new Rect(w * 0.21, h * 0.41, h * 0.2, h * 0.2), 3, 3);
        dc.DrawRoundedRectangle(Skin.Brush(theme.Ink), null, new Rect(w * 0.42, h * 0.42, w * 0.36, 4), 2, 2);
        dc.DrawRoundedRectangle(Skin.Brush(theme.InkQuiet), null, new Rect(w * 0.42, h * 0.54, w * 0.24, 3), 1.5, 1.5);
    }
}
