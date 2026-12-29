using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Unclose.Core;
using Unclose.UI;

namespace Unclose.Pictures;

/// <summary>Something drawn once, that can be moved, scaled and faded.</summary>
internal sealed class Prop : FrameworkElement
{
    private readonly Drawing _drawing;
    private readonly ScaleTransform _scale = new(1, 1);

    public Prop(Drawing drawing, double x, double y, double width = 0, double height = 0)
    {
        (_drawing, Width, Height) = (drawing, width, height);
        RenderTransform = _scale;
        RenderTransformOrigin = new Point(0.5, 0.5);
        MoveTo(x, y);
    }

    public Point At => new(Canvas.GetLeft(this), Canvas.GetTop(this));
    public void MoveTo(double x, double y) { Canvas.SetLeft(this, x); Canvas.SetTop(this, y); }

    /// <summary>0 is gone, 1 is there, and in between it is a little smaller and lighter, like windows are.</summary>
    public double Shown { set { Opacity = value; _scale.ScaleX = _scale.ScaleY = 0.94 + 0.06 * value; } }

    protected override void OnRender(DrawingContext dc) => dc.DrawDrawing(_drawing);
}

/// <summary>Something that is drawn anew whenever it changes.</summary>
internal sealed class Live(Action<DrawingContext> draw) : FrameworkElement
{
    protected override void OnRender(DrawingContext dc) => draw(dc);
}

/// <summary>A made-up desktop of 1280 x 720 with the real card and the real list of the app on it.</summary>
internal sealed class Stage : Canvas
{
    private readonly List<(double At, Action Do)> _script = [];
    private readonly List<(double At, double Takes, Action<double> Set)> _tweens = [];
    private readonly Prop _mouse;
    private readonly Live _words;
    private readonly Canvas _windows = new(), _above = new();
    private readonly Prop _night = new(Props.Night, 0, 0, 1280, 720) { Opacity = 0 };
    private string _faceTheme = "";
    private CardFace? _face;
    private string _title = "", _under = "";
    private double _keys, _keysShown, _wordsShown;
    private int _next;
    private IReadOnlyList<(ClosedItem Item, Drawing Icon)> _items = [];

    /// <summary>Where the middle of the words is.</summary>
    public double WordsAt { get; set; } = 640;

    /// <summary>For the neon sign.</summary>
    public bool Dark { set => _night.Opacity = value ? 1 : 0; }

    public double Time { get; private set; }
    public double Length { get; set; }
    public ListWindow? List { get; private set; }
    private FrameworkElement? _listHost;

    public Stage()
    {
        (Width, Height, ClipToBounds) = (1280, 720, true);
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
        _mouse = new Prop(Props.Mouse, 900, 600) { Opacity = 0 };
        _words = new Live(Words);
        foreach (var part in new FrameworkElement[] { new Prop(Props.Desktop, 0, 0), _night, _words, _windows, _above, _mouse }) Children.Add(part);
    }

    // ---- The script ----

    public void At(double time, Action action) => _script.Add((time, action));
    public void Tween(double at, double takes, Action<double> set) => _tweens.Add((at, takes, set));
    private static double Ease(double p) => p * p * (3 - 2 * p);

    public void Begin() => _script.Sort((a, b) => a.At.CompareTo(b.At));

    public void Step(double seconds)
    {
        double before = Time;
        Time += seconds;
        while (_next < _script.Count && _script[_next].At <= Time) _script[_next++].Do();
        foreach (var (at, takes, set) in _tweens)
            if (Time >= at && before < at + takes) set(Ease(Math.Clamp((Time - at) / takes, 0, 1)));
        if (_face is { Moving: true }) _face.Step(seconds);
        _words.InvalidateVisual();
    }

    // ---- What can be on it ----

    public Prop Window(Drawing drawing, double x, double y, double width, double height, bool open = true)
    {
        var window = new Prop(drawing, x, y, width, height) { Shown = open ? 1 : 0 };
        _windows.Children.Add(window);
        return window;
    }

    public void Open(double at, Prop window) { At(at, () => { _windows.Children.Remove(window); _windows.Children.Add(window); }); Tween(at, 0.2, p => window.Shown = p); }
    public void Close(double at, Prop window) => Tween(at, 0.14, p => window.Shown = 1 - p);

    public void MouseTo(double at, double takes, double x, double y)
    {
        Point? start = null;
        Tween(at, takes, p =>
        {
            var from = start ??= _mouse.At;
            _mouse.MoveTo(from.X + (x - from.X) * p, from.Y + (y - from.Y) * p - Math.Sin(p * Math.PI) * 14);
        });
    }
    public void MouseShown(double at, bool shown) => Tween(at, 0.25, p => _mouse.Opacity = shown ? p : 1 - p);

    /// <summary>Goes to the X of a window and closes it. The click is at the end.</summary>
    public void MouseCloses(double at, double takes, Prop window)
    {
        MouseTo(at, takes, window.At.X + window.Width - 22, window.At.Y + 16);
        Close(at + takes + 0.12, window);
        Sound(at + takes + 0.12, "click");
    }

    public void Keys(double at, double until)
    {
        Tween(at, 0.07, p => _keys = p);
        Tween(until, 0.12, p => _keys = 1 - p);
        Sound(at, "keys");
    }
    public void KeysShown(double at, bool shown) => Tween(at, 0.3, p => _keysShown = shown ? p : 1 - p);

    public void Say(double at, string title, string under = "")
    {
        Tween(at - 0.2, 0.18, p => _wordsShown = Math.Min(_wordsShown, 1 - p));
        At(at, () => (_title, _under) = (title, under));
        if (title != "") Tween(at, 0.3, p => _wordsShown = p);
    }

    private void Words(DrawingContext dc)
    {
        if (_wordsShown > 0)
        {
            dc.PushOpacity(_wordsShown);
            var title = Props.Text(_title, 36, Props.B(_night.Opacity > 0 ? "#EAF6F0" : "#17352B"), Props.Signs);
            double y = _keysShown > 0 || _under != "" ? 588 : 612;
            dc.DrawText(title, new Point(WordsAt - title.Width / 2, y));
            var under = Props.Text(_under, 18, Props.B(_night.Opacity > 0 ? "#B9CCD6" : "#38524A"));
            dc.DrawText(under, new Point(WordsAt - under.Width / 2, y + 48));
            dc.Pop();
        }
        if (_keysShown <= 0) return;
        dc.PushOpacity(_keysShown);
        Props.Keys(dc, 640, 646, _keys);
        dc.Pop();
    }

    /// <summary>The card of a theme, where it is on a real screen.</summary>
    public void Card(double at, string theme, CardMessage message, Drawing? icon = null) => At(at, () => ShowCard(theme, message, icon));

    public void ShowCard(string theme, CardMessage message, Drawing? icon = null, double scale = 1.25)
    {
        if (_face == null || _faceTheme != theme || !_above.Children.Contains(_face))
        {
            if (_face != null) _above.Children.Remove(_face);
            Skin.Use(Themes.Find(theme));
            _faceTheme = theme;
            _face = CardFace.For(Skin.Current);
            _face.LayoutTransform = new ScaleTransform(scale, scale);
            _above.Children.Add(_face);
        }
        _face.Say(message);
        _face.SetIcon(icon == null ? null : Props.Image(icon));
        _face.Enter();
        _face.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var size = _face.DesiredSize;
        SetLeft(_face, _face.Hangs ? 960 - size.Width / 2 : 1280 - size.Width);
        SetTop(_face, _face.Hangs ? 0 : 720 - size.Height);
    }
    public void CardLeaves(double at) => At(at, () => _face?.Leave());

    /// <summary>The list of a theme in the middle of the desktop.</summary>
    public FrameworkElement ShowList(string theme, IReadOnlyList<(ClosedItem Item, Drawing Icon)> items, int selected = 0, double scale = 1, double x = 640, double y = 290)
    {
        HideList();
        Skin.Use(Themes.Find(theme));
        _items = items;
        List = new ListWindow([.. items.Select(i => i.Item)], _ => { }, _ => { });
        List.Select(selected);
        var host = Detach(List, scale);
        SetIcons();
        host.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        host.Arrange(new Rect(host.DesiredSize));
        host.UpdateLayout();
        List.ShowTape();
        SetLeft(host, x - host.DesiredSize.Width / 2);
        SetTop(host, Math.Max(0, y - host.DesiredSize.Height / 2));
        _above.Children.Add(host);
        return _listHost = host;
    }

    // The list looks for real icons by itself, a moment later, and doesn't find any
    private void SetIcons() { foreach (ListWindow.Row row in List!.Rows.ItemsSource) row.SetIcon(Props.Image(_items.First(i => ReferenceEquals(i.Item, row.Item)).Icon)); }

    public void HideList() { if (_listHost != null) _above.Children.Remove(_listHost); _listHost = null; }

    /// <summary>What is in a window, without the window.</summary>
    public static FrameworkElement Detach(Window window, double scale = 1)
    {
        var content = (FrameworkElement)window.Content;
        window.Content = null;
        var host = new Border { Child = content, Resources = window.Resources, Background = window.Background, UseLayoutRounding = true, LayoutTransform = new ScaleTransform(scale, scale) };
        foreach (var p in new[] { Control.FontFamilyProperty, Control.FontSizeProperty, Control.ForegroundProperty }) host.SetValue(p, window.GetValue(p));
        return host;
    }

    public void Put(FrameworkElement part, double x, double y) { SetLeft(part, x); SetTop(part, y); _above.Children.Add(part); }

    // ---- Out ----

    public List<(double At, string Name)> Sounds { get; } = [];
    public void Sound(double at, string name) => Sounds.Add((at, name));

    public BitmapSource Picture(double scale)
    {
        Measure(new Size(1280, 720));
        Arrange(new Rect(0, 0, 1280, 720));
        UpdateLayout();
        Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        if (_listHost != null) { SetIcons(); UpdateLayout(); Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle); }
        var picture = new RenderTargetBitmap((int)(1280 * scale), (int)(720 * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        picture.Render(this);
        return new FormatConvertedBitmap(picture, PixelFormats.Bgr24, null, 0);
    }

    public static void Save(BitmapSource picture, string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(picture) } };
        using var file = File.Create(path);
        png.Save(file);
    }
}
