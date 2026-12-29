using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Unclose.Core;

namespace Unclose.UI;

/// <summary>One look of the card: how it is drawn, and how it comes and goes. The window around it does everything else.</summary>
internal abstract class CardFace : Grid
{
    public static CardFace For(Theme theme) => theme.Look switch
    {
        Look.Sign => new SignFace(theme),
        Look.Drawer => new DrawerFace(theme),
        Look.Tape => new TapeFace(theme),
        _ => new SimpleFace(theme),
    };

    protected readonly Theme Theme;
    protected readonly TextBlock Heading, Detail, Link;
    private Action? _onLink;

    public event Action? LinkUsed;

    protected CardFace(Theme theme)
    {
        Theme = theme;
        Heading = Words(14, theme.Ink);
        Detail = Words(12, theme.InkQuiet);
        Link = Words(12, theme.Accent);
        Link.TextDecorations = TextDecorations.Underline;
        Link.Cursor = Cursors.Hand;
        Link.Margin = new Thickness(0, 4, 0, 0);
        Link.MouseLeftButtonUp += (_, _) => { _onLink?.Invoke(); LinkUsed?.Invoke(); };
    }

    /// <summary>Whether it hangs from the top of the screen. All others are in the corner at the bottom right.</summary>
    public virtual bool Hangs => false;

    /// <summary>False once nothing moves any more.</summary>
    public abstract bool Moving { get; }

    /// <summary>Shows a message. Called again while the card is visible when there is something newer to say.</summary>
    public virtual void Say(CardMessage message)
    {
        Set(Heading, message.Heading);
        Set(Detail, message.Detail);
        Set(Link, message.Link);
        _onLink = message.OnLink;
    }

    public virtual void SetIcon(ImageSource? icon) { }

    public abstract void Enter();
    public abstract void Leave();

    /// <summary>Moves on by this many seconds. Infinity means to the end at once, for people who have turned animations off.</summary>
    public abstract void Step(double seconds);

    protected static void Move(Spring spring, double seconds) { if (double.IsInfinity(seconds)) spring.Snap(); else spring.Step(seconds); }

    protected static void Set(TextBlock block, string? text)
    {
        block.Text = text ?? "";
        block.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
    }

    protected static TextBlock Words(double size, Rgb color, bool title = false)
    {
        var block = new TextBlock { FontSize = size, Foreground = Skin.Brush(color), TextWrapping = TextWrapping.Wrap };
        if (title) { block.SetResourceReference(TextBlock.FontFamilyProperty, "TitleFont"); block.SetResourceReference(TextBlock.FontWeightProperty, "TitleWeight"); }
        return block;
    }

    protected static StackPanel Stack(params UIElement[] parts)
    {
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        foreach (var part in parts) stack.Children.Add(part);
        return stack;
    }

    /// <summary>A plate with a shadow of its own. The shadow is not on the text, or that would get blurred.</summary>
    protected static Border Shadow(double radius, Rgb color, double opacity = 0.45) => new()
    {
        CornerRadius = new CornerRadius(radius), Background = Skin.Brush(color),
        Effect = new DropShadowEffect { BlurRadius = 24, ShadowDepth = 4, Direction = 270, Opacity = opacity },
    };

    /// <summary>Makes something shine like a neon tube.</summary>
    protected static T Glowing<T>(T part, Rgb color, double size = 16) where T : UIElement
    {
        part.Effect = new DropShadowEffect { BlurRadius = size, ShadowDepth = 0, Color = Color.FromRgb(color.R, color.G, color.B), Opacity = 0.9 };
        return part;
    }
}

/// <summary>A plain card that slides into the corner.</summary>
internal sealed class SimpleFace : CardFace
{
    private readonly Spring _y = new(26), _opacity = new(0) { Stiffness = 220, Damping = 30 };
    private readonly TranslateTransform _offset = new();
    private readonly Image _picture = new() { Width = 32, Height = 32 };
    private readonly TextBlock _glyph;

    public SimpleFace(Theme theme) : base(theme)
    {
        Margin = new Thickness(24);
        RenderTransform = _offset;
        Heading.FontWeight = FontWeights.SemiBold;
        Detail.Margin = new Thickness(0, 2, 0, 0);
        _glyph = Words(20, theme.Accent);
        _glyph.Text = "\uE7A7";
        _glyph.FontFamily = (FontFamily)Application.Current.Resources["IconFont"];
        _glyph.HorizontalAlignment = HorizontalAlignment.Center;
        RenderOptions.SetBitmapScalingMode(_picture, BitmapScalingMode.HighQuality);

        var icon = new Grid { Width = 32, Height = 32, Margin = new Thickness(0, 0, 12, 0), Children = { _glyph, _picture }, VerticalAlignment = VerticalAlignment.Center };
        Children.Add(Shadow(16, theme.Board));
        Children.Add(new Border
        {
            BorderBrush = Skin.Brush(theme.Rim), BorderThickness = new Thickness(SystemParameters.HighContrast ? 2 : 1), CornerRadius = new CornerRadius(16),
            Padding = new Thickness(14, 12, 18, 12), MinWidth = 220, MaxWidth = 380,
            Child = new DockPanel { Children = { icon, Stack(Heading, Detail, Link) } },
        });
        Apply();
    }

    public override bool Moving => !_y.Settled || !_opacity.Settled;
    public override void SetIcon(ImageSource? icon) { _picture.Source = icon; _glyph.Visibility = icon == null ? Visibility.Visible : Visibility.Hidden; }
    public override void Enter() => (_y.Target, _opacity.Target) = (0, 100);
    public override void Leave() => (_y.Target, _opacity.Target) = (26, 0);
    public override void Step(double seconds) { Move(_y, seconds); Move(_opacity, seconds); Apply(); }
    private void Apply() { _offset.Y = _y.Value; Opacity = Math.Clamp(_opacity.Value / 100, 0, 1); }
}

/// <summary>The sign on the door of a shop. It drops down saying Closed, turns around to Open, and swings a little.</summary>
internal sealed class SignFace : CardFace
{
    private const double Cord = 46, Room = 40;

    private readonly Spring _drop = new(-1) { Stiffness = 170, Damping = 19 }; // -1: above the screen, 0: hanging
    private readonly Spring _turn = new(0) { Stiffness = 110, Damping = 17 };  // 0: closed, 100: open
    private readonly Spring _swing = new(0) { Stiffness = 60, Damping = 3.4 }; // degrees
    private readonly RotateTransform _rotate = new();
    private readonly TranslateTransform _offset = new();
    private readonly ScaleTransform _flip = new();
    private readonly Grid _plate = new() { MinWidth = 224, MaxWidth = 380, RenderTransformOrigin = new Point(0.5, 0.5) };
    private readonly Border _closed, _open;
    private readonly Grid _note = new();
    private readonly StackPanel _words;
    private readonly TextBlock _closedName, _openName;
    private readonly bool _neon;
    private bool _isNote;

    public SignFace(Theme theme) : base(theme)
    {
        Margin = new Thickness(Room, 0, Room, Room);
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(Cord) });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        bool neon = _neon = theme.Shut == theme.Board;

        _closedName = Words(14, neon ? theme.Ink : theme.OnShut);
        _openName = Words(14, theme.Ink);
        _closed = Side(theme.Shut, theme.OnShut, "Closed", _closedName, neon);
        _open = Side(theme.Board, neon ? theme.Rim : theme.Ink, "Open", _openName, neon);
        (Heading.FontSize, Heading.TextAlignment, Detail.TextAlignment, Link.TextAlignment) = (16, TextAlignment.Center, TextAlignment.Center, TextAlignment.Center);
        _words = Stack(Heading, Detail, Link);
        _words.Margin = new Thickness(24, 16, 24, 17);
        Heading.SetResourceReference(TextBlock.FontFamilyProperty, "TitleFont");
        Detail.FontSize = 13;
        Detail.Margin = new Thickness(0, 3, 0, 0);

        _plate.RenderTransform = _flip;
        foreach (var part in new UIElement[] { Shadow(10, theme.Board), _closed, _open, _note, _words }) _plate.Children.Add(part);
        SetRow(_plate, 1);
        var cords = new Cords(neon ? theme.Raised : new Rgb(0x2A, 0x2E, 0x2F));
        SetRowSpan(cords, 2);
        Children.Add(cords);
        Children.Add(_plate);
        RenderTransformOrigin = new Point(0.5, 0);
        RenderTransform = new TransformGroup { Children = { _rotate, _offset } };
        Apply();
    }

    public override bool Hangs => true;
    public override bool Moving => !_drop.Settled || !_turn.Settled || Math.Abs(_swing.Velocity) > 0.4 || Math.Abs(_swing.Value) > 0.1;

    public override void Say(CardMessage message)
    {
        base.Say(message);
        _isNote = message.Kind is CardKind.Note or CardKind.Problem;
        if (_isNote)
        {
            // What didn't come back is still closed
            bool shut = message.Kind == CardKind.Problem;
            var ink = shut && !_neon ? Theme.OnShut : Theme.Ink;
            foreach (var t in new[] { Heading, Detail }) t.Foreground = Skin.Brush(ink);
            Link.Foreground = Skin.Brush(_neon ? Theme.Accent : ink);
            _note.Children.Clear();
            _note.Children.Add(Plate(shut ? Theme.Shut : Theme.Board, shut ? Theme.OnShut : Theme.Rim, null, _neon));
        }
        string name = message.Name ?? message.Heading;
        _closedName.Text = name;
        _openName.Text = message.Detail == null ? name : $"{name}\n{message.Detail}";
        if (!_isNote) _turn.Target = message.Kind == CardKind.Done ? 100 : 0;
        Apply();
    }

    public override void Enter()
    {
        if (_drop.Target != 0) { _turn.Value = _turn.Velocity = 0; _swing.Velocity = 26; }
        _drop.Target = 0;
    }

    public override void Leave() => _drop.Target = -1;

    public override void Step(double seconds)
    {
        Move(_drop, seconds);
        // It turns once it hangs, so that people see that it was closed
        if (_drop.Value > -0.12 || double.IsInfinity(seconds))
        {
            double before = _turn.Value;
            Move(_turn, seconds);
            if (before < 50 && _turn.Value >= 50) _swing.Velocity -= 34;
        }
        Move(_swing, seconds);
        Apply();
    }

    private void Apply()
    {
        bool closed = _turn.Value < 50;
        _closed.Visibility = _isNote ? Visibility.Collapsed : closed ? Visibility.Visible : Visibility.Hidden;
        _open.Visibility = _isNote ? Visibility.Collapsed : closed ? Visibility.Hidden : Visibility.Visible;
        _note.Visibility = _words.Visibility = _isNote ? Visibility.Visible : Visibility.Collapsed;
        _flip.ScaleX = _isNote ? 1 : Math.Max(0.02, Math.Abs(Math.Cos(Math.Clamp(_turn.Value, 0, 104) / 100 * Math.PI)));
        _rotate.Angle = _swing.Value;
        _offset.Y = _drop.Value * 200;
        Opacity = _drop.Value < -0.98 ? 0 : 1;
    }

    private static Border Side(Rgb plate, Rgb ink, string word, TextBlock name, bool neon)
    {
        var big = Words(32, ink, title: true);
        big.Text = word;
        big.TextAlignment = name.TextAlignment = TextAlignment.Center;
        big.LineHeight = 34;
        big.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        name.TextWrapping = TextWrapping.NoWrap;
        name.Margin = new Thickness(0, 2, 0, 0);
        return Plate(plate, ink, Stack(neon ? Glowing(big, ink) : big, name), neon);
    }

    private static Border Plate(Rgb plate, Rgb rim, UIElement? content, bool neon)
    {
        var line = new Border { BorderBrush = Skin.Brush(rim), BorderThickness = new Thickness(neon ? 2 : 3), CornerRadius = new CornerRadius(7) };
        return new Border
        {
            Background = Skin.Brush(plate), CornerRadius = new CornerRadius(10), Padding = new Thickness(4),
            Child = new Grid { Children = { neon ? Glowing(line, rim, 12) : line, new Border { Padding = new Thickness(20, 9, 20, 11), Child = content } } },
        };
    }

    /// <summary>Two cords from a nail above the edge of the screen.</summary>
    private sealed class Cords(Rgb color) : FrameworkElement
    {
        protected override void OnRender(DrawingContext dc)
        {
            var pen = new Pen(Skin.Brush(color), 2.5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            double w = ActualWidth;
            foreach (double x in new[] { w * 0.16, w * 0.84 })
            {
                dc.DrawLine(pen, new Point(w / 2, -8), new Point(x, Cord + 4));
            }
        }
    }
}

/// <summary>A drawer with index cards. The one that was closed comes up.</summary>
internal sealed class DrawerFace : CardFace
{
    private const double Front = 46, Height0 = 168, Wide = 316;

    private readonly Spring _drawer = new(100) { Stiffness = 230, Damping = 27 }; // 0: in place, 100: below the screen
    private readonly Spring _card = new(0) { Stiffness = 190, Damping = 18 };     // 0: down in the drawer, 100: up
    private readonly TranslateTransform _drawerOffset = new(), _cardOffset = new();
    private readonly IndexCard _paper;
    private readonly TextBlock _tab;

    public DrawerFace(Theme theme) : base(theme)
    {
        (Width, Height, ClipToBounds, RenderTransform) = (Wide + 32, Height0, true, _drawerOffset);
        _tab = Words(13, theme.OnCard, title: true);
        (_tab.TextWrapping, _tab.TextTrimming, _tab.MaxWidth) = (TextWrapping.NoWrap, TextTrimming.CharacterEllipsis, 190);
        (_tab.Margin, _tab.HorizontalAlignment) = (new Thickness(14, 7, 0, 0), HorizontalAlignment.Left);
        foreach (var t in new[] { Heading, Detail, Link }) t.Foreground = Skin.Brush(theme.OnCard);
        Heading.FontSize = 15;
        Detail.Margin = new Thickness(0, 2, 0, 0);
        var words = Stack(Heading, Detail, Link);
        (words.VerticalAlignment, words.Margin) = (VerticalAlignment.Top, new Thickness(14, 40, 14, 0));

        _paper = new IndexCard { Tab = 214, Height = 150, Width = Wide - 24, VerticalAlignment = VerticalAlignment.Top, RenderTransform = _cardOffset };
        _paper.Children.Add(_tab);
        _paper.Children.Add(words);

        var label = Words(12, theme.OnPick, title: true);
        label.Text = "Unclose";
        var front = new Border
        {
            Height = Front, Width = Wide, VerticalAlignment = VerticalAlignment.Bottom, Background = Skin.Brush(theme.Material),
            BorderBrush = Skin.Brush(theme.Rim), BorderThickness = new Thickness(0, 3, 0, 0), CornerRadius = new CornerRadius(4, 4, 0, 0),
            Child = new Border
            {
                Background = Skin.Brush(theme.Pick), BorderBrush = Skin.Brush(theme.Rim), BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(3),
                Padding = new Thickness(14, 2, 14, 3), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Child = label,
            },
        };
        var shade = Shadow(4, theme.Material, 0.5);
        (shade.Height, shade.Width, shade.VerticalAlignment) = (Front, Wide, VerticalAlignment.Bottom);
        Children.Add(_paper);
        Children.Add(shade);
        Children.Add(front);
        Apply();
    }

    public override bool Moving => !_drawer.Settled || !_card.Settled;

    public override void Say(CardMessage message)
    {
        base.Say(message);
        bool about = message is { Name: not null, Kind: not CardKind.Problem };
        Set(_tab, message.Name ?? "Unclose");
        if (about) Set(Heading, message.Kind == CardKind.Done ? "Reopened" : null); // while it is working, only the tab looks out
        _paper.Fill = Skin.Brush(message.Name == null ? Theme.Pick : Theme.Cards[Math.Clamp(message.Drawer, 0, Theme.Cards.Count - 1)]);
        _card.Target = message.Kind == CardKind.Working ? 45 : 100;
    }

    public override void Enter()
    {
        if (_drawer.Target != 0) _card.Value = _card.Velocity = 0;
        _drawer.Target = 0;
    }

    public override void Leave() => (_drawer.Target, _card.Target) = (100, 0);

    public override void Step(double seconds)
    {
        Move(_drawer, seconds);
        if (_drawer.Value < 40 || _drawer.Target > 0 || double.IsInfinity(seconds)) Move(_card, seconds);
        Apply();
    }

    private void Apply()
    {
        _drawerOffset.Y = _drawer.Value / 100 * Height0;
        _cardOffset.Y = 14 + (100 - _card.Value) / 100 * 112;
    }
}

/// <summary>A sheet with a tab at its top edge, like in a card index.</summary>
internal sealed class IndexCard : Grid
{
    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(nameof(Fill), typeof(Brush), typeof(IndexCard),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty TabProperty = DependencyProperty.Register(nameof(Tab), typeof(double), typeof(IndexCard),
        new FrameworkPropertyMetadata(180.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty TabLeftProperty = DependencyProperty.Register(nameof(TabLeft), typeof(double), typeof(IndexCard),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public Brush? Fill { get => (Brush?)GetValue(FillProperty); set => SetValue(FillProperty, value); }
    public double Tab { get => (double)GetValue(TabProperty); set => SetValue(TabProperty, value); }
    public double TabLeft { get => (double)GetValue(TabLeftProperty); set => SetValue(TabLeftProperty, value); }

    /// <summary>How much of the sheet the tab stands out.</summary>
    public const double TabHeight = 30;

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight, l = Math.Min(TabLeft, Math.Max(0, w - Tab)), r = Math.Min(l + Tab, w);
        if (w < 20 || h < TabHeight) return;
        var shape = new StreamGeometry();
        using (var g = shape.Open())
        {
            const double c = 6;
            g.BeginFigure(new Point(l, c), true, true);
            g.ArcTo(new Point(l + c, 0), new Size(c, c), 0, false, SweepDirection.Clockwise, true, true);
            g.LineTo(new Point(r - c - 8, 0), true, true);
            g.BezierTo(new Point(r - 4, 0), new Point(r - 6, TabHeight), new Point(Math.Min(r + 6, w), TabHeight), true, true);
            g.LineTo(new Point(w - c, TabHeight), true, true);
            g.ArcTo(new Point(w, TabHeight + c), new Size(c, c), 0, false, SweepDirection.Clockwise, true, true);
            g.LineTo(new Point(w, h), true, true);
            g.LineTo(new Point(0, h), true, true);
            g.LineTo(new Point(0, l > 0 ? TabHeight + c : c), true, true);
            if (l > 0)
            {
                g.ArcTo(new Point(c, TabHeight), new Size(c, c), 0, false, SweepDirection.Clockwise, true, true);
                g.LineTo(new Point(l - 6 < c ? c : l - 6, TabHeight), true, true);
                g.BezierTo(new Point(l + 2, TabHeight), new Point(l, TabHeight - 8), new Point(l, c), true, true);
            }
        }
        shape.Freeze();
        dc.DrawGeometry(Fill, new Pen(new SolidColorBrush(Color.FromArgb(70, 0, 0, 0)), 1), shape);
    }
}

/// <summary>Two reels that run backwards until they have reached what was closed.</summary>
internal sealed class TapeFace : CardFace
{
    private readonly Spring _y = new(26), _opacity = new(0) { Stiffness = 220, Damping = 30 };
    private readonly Spring _speed = new(0) { Stiffness = 14, Damping = 7.5 }; // degrees per second, backwards
    private readonly TranslateTransform _offset = new();
    private readonly Reels _reels;

    public TapeFace(Theme theme) : base(theme)
    {
        Margin = new Thickness(24);
        RenderTransform = _offset;
        Heading.SetResourceReference(TextBlock.FontFamilyProperty, "TitleFont");
        Heading.FontSize = 17;
        Detail.Margin = new Thickness(0, 2, 0, 0);
        _reels = new Reels(theme) { Width = 124, Height = 56, Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center };
        Children.Add(Shadow(8, theme.Board));
        Children.Add(new Border
        {
            BorderBrush = Skin.Brush(theme.Rim), BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(8),
            Padding = new Thickness(14, 12, 18, 12), MinWidth = 260, MaxWidth = 420,
            Child = new DockPanel { Children = { _reels, Stack(Heading, Detail, Link) } },
        });
        Apply();
    }

    public override bool Moving => !_y.Settled || !_opacity.Settled || Math.Abs(_speed.Value) > 4 || _speed.Target != 0;

    public override void Say(CardMessage message)
    {
        base.Say(message);
        if (message.Kind == CardKind.Done) (_speed.Value, _speed.Target) = (Math.Max(_speed.Value, 760), 0);
        else if (message.Kind == CardKind.Working) (_speed.Value, _speed.Target) = (760, 760);
        else _speed.Target = 0;
    }

    public override void Enter() => (_y.Target, _opacity.Target) = (0, 100);
    public override void Leave() => (_y.Target, _opacity.Target, _speed.Target) = (26, 0, 0);

    public override void Step(double seconds)
    {
        Move(_y, seconds); Move(_opacity, seconds); Move(_speed, seconds);
        if (double.IsInfinity(seconds)) _speed.Value = _speed.Target = 0;
        else _reels.Angle -= _speed.Value * seconds;
        Apply();
    }

    private void Apply() { _offset.Y = _y.Value; Opacity = Math.Clamp(_opacity.Value / 100, 0, 1); }
}

/// <summary>Two reels and the ribbon between them.</summary>
internal sealed class Reels(Theme theme) : FrameworkElement
{
    public static readonly DependencyProperty AngleProperty = DependencyProperty.Register(nameof(Angle), typeof(double), typeof(Reels),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty WoundProperty = DependencyProperty.Register(nameof(Wound), typeof(double), typeof(Reels),
        new FrameworkPropertyMetadata(0.4, FrameworkPropertyMetadataOptions.AffectsRender));

    public double Angle { get => (double)GetValue(AngleProperty); set => SetValue(AngleProperty, value); }

    /// <summary>How much of the ribbon is on the right reel, 0 to 1.</summary>
    public double Wound { get => (double)GetValue(WoundProperty); set => SetValue(WoundProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight, r = Math.Min(w / 2 - 3, h / 2) - 1, y = r + 1;
        Brush ribbon = Skin.Brush(theme.Material), hub = Skin.Brush(theme.Ink), hole = Skin.Brush(theme.Board);
        Point left = new(r + 1, y), right = new(w - r - 1, y);
        var line = new Pen(ribbon, 2.5);
        dc.DrawLine(line, new Point(left.X, h - 1.5), new Point(right.X, h - 1.5));
        foreach (var (at, part) in new[] { (left, 1 - Wound), (right, Wound) })
        {
            dc.DrawEllipse(null, new Pen(Skin.Brush(theme.InkQuiet), 1.5), at, r, r);
            double pack = r * Math.Sqrt(0.16 + 0.62 * Math.Clamp(part, 0, 1));
            dc.DrawEllipse(ribbon, null, at, pack, pack);
            dc.DrawEllipse(hub, null, at, r * 0.34, r * 0.34);
            dc.PushTransform(new RotateTransform(Angle, at.X, at.Y));
            for (int i = 0; i < 3; i++)
            {
                double a = i * 2 * Math.PI / 3;
                dc.DrawEllipse(hole, null, new Point(at.X + Math.Cos(a) * r * 0.2, at.Y + Math.Sin(a) * r * 0.2), r * 0.075, r * 0.075);
            }
            // A mark on the pack, or nobody would see it turn
            dc.DrawLine(new Pen(Skin.Brush(theme.Fill), 2), new Point(at.X, at.Y - r * 0.38), new Point(at.X, at.Y - pack + 1));
            dc.Pop();
        }
    }
}
