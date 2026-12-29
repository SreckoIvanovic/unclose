using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Unclose.Core;
using Unclose.Native;
using Unclose.Services;

namespace Unclose.UI;

/// <summary>The last ten closed things, for picking one, or everything that was closed together with it.</summary>
public partial class ListWindow : Window
{
    private const int RowsToShow = 10;
    private const double Piece = 136; // of the tape

    public sealed class Row(ClosedItem item, DateTime now, int at, Theme theme) : INotifyPropertyChanged
    {
        public ClosedItem Item { get; } = item;
        public string Name { get; } = ItemText.Name(item);
        public string Detail { get; } = ItemText.Detail(item);
        public string Ago { get; } = ItemText.Ago(now - item.ClosedAt);
        public string Counter { get; } = ItemText.Counter(now - item.ClosedAt);
        public string Spoken => $"{Name}, {Detail}, {Ago}";

        // Where the tab of its card is, and what color the card has
        public double TabLeft { get; } = at % 3 * 78;
        public Thickness TabInside => new(TabLeft + 14, 7, 0, 0);
        public Brush? Paper { get; } = theme.Look == Look.Drawer ? Skin.Brush(theme.Cards[ItemText.Drawer(item)]) : null;

        public ImageSource? Icon { get; private set; }
        public event PropertyChangedEventHandler? PropertyChanged;

        public async void LoadIcon() => SetIcon(await Icons.For(Item));

        internal void SetIcon(ImageSource? icon)
        {
            Icon = icon;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Icon)));
        }
    }

    private readonly ObservableCollection<Row> _rows = [];
    private readonly IReadOnlyList<ClosedItem> _items;
    private readonly Action<IReadOnlyList<ClosedItem>> _reopen;
    private readonly Action<ClosedItem> _forget;
    private readonly Theme _theme = Skin.Current;
    private readonly Spring _tape = new(0) { Stiffness = 160, Damping = 22 };
    private Reels? _reels;
    private ScrollViewer? _scroller;
    private TimeSpan _lastFrame;
    private bool _closing, _winding;

    /// <param name="items">Everything on the list. Keeps being the list, so what is forgotten here is gone from it.</param>
    /// <param name="reopen">One thing, or several that were closed together.</param>
    public ListWindow(IReadOnlyList<ClosedItem> items, Action<IReadOnlyList<ClosedItem>> reopen, Action<ClosedItem> forget)
    {
        InitializeComponent();
        (_items, _reopen, _forget) = (items, reopen, forget);
        Dress();
        foreach (var item in items.Take(RowsToShow)) _rows.Add(new Row(item, DateTime.UtcNow, _rows.Count, _theme));
        Rows.ItemsSource = _rows;
        ShowState();
        foreach (var row in _rows) row.LoadIcon();

        PreviewKeyDown += OnKey;
        Rows.SelectionChanged += (_, _) => ShowSelected();
        // On the tape the pieces move below the mouse, so there only a click counts
        if (_theme.Look != Look.Tape) Rows.PreviewMouseMove += (_, e) => { if (_mouse.Moved() && RowUnder(e) is { } row) Rows.SelectedItem = row; };
        PreviewMouseWheel += OnWheel;
        Rows.PreviewMouseLeftButtonUp += (_, e) => { if (RowUnder(e) is { } row) Pick([row.Item]); };
        TogetherButton.Click += (_, _) => PickTogether();
        Deactivated += (_, _) => Dismiss();
        Loaded += (_, _) => { Select(0); Win32.SetForegroundWindow(new WindowInteropHelper(this).Handle); Activate(); };
        SourceInitialized += (_, _) => Center();
        SizeChanged += (_, _) => Center();
        Closing += (_, _) => _closing = true;
        Closed += (_, _) => StopWinding();
    }

    /// <summary>Puts on the look of the theme.</summary>
    private void Dress()
    {
        string look = _theme.Look.ToString();
        Board.Template = (ControlTemplate)FindResource(look + "Board");
        Rows.ItemContainerStyle = (Style)FindResource(look + "Row");

        // Larger text must not push the end of the list off the screen
        double scale = _theme.Look switch { Look.Tape => Skin.Scale(Board, 612, 410), Look.Drawer => Skin.Scale(Board, 550, 380), _ => Skin.Scale(Board, 500, 380) };
        Rows.MaxHeight = Math.Max(120, Skin.Room.Height / scale - 200);

        if (_theme.Look == Look.Drawer)
        {
            Inside.Width = 440;
            Rows.Padding = new Thickness(0, 6, 0, 0); // the first card comes up too
            Foot.Margin = new Thickness(-18, 0, -18, 0);
            Foot.SetResourceReference(BackgroundProperty, "Material");
            Foot.Height = 48;
            Panel.SetZIndex(Foot, 1);
            Hint.Margin = new Thickness(18, 0, 0, 0);
            TogetherButton.Margin = new Thickness(0, 0, 18, 0);
            Hint.SetResourceReference(TextBlock.ForegroundProperty, "Ink");
        }
        if (_theme.Look == Look.Tape)
        {
            Inside.Width = 560;
            Heading.HorizontalAlignment = HorizontalAlignment.Center;
            ReelsPlace.Content = _reels = new Reels(_theme) { Width = 250, Height = 104 };
            ReelsPlace.HorizontalAlignment = HorizontalAlignment.Center;
            Foot.Margin = new Thickness(18, 14, 18, 0);
            var panel = new FrameworkElementFactory(typeof(StackPanel));
            panel.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
            panel.SetValue(MarginProperty, new Thickness((Inside.Width - Piece) / 2, 0, (Inside.Width - Piece) / 2, 0)); // so that the ends reach the middle
            Rows.ItemsPanel = new ItemsPanelTemplate(panel);
            ScrollViewer.SetHorizontalScrollBarVisibility(Rows, ScrollBarVisibility.Hidden);
            ScrollViewer.SetVerticalScrollBarVisibility(Rows, ScrollBarVisibility.Disabled);
            Rows.RequestBringIntoView += (_, e) => e.Handled = true; // the tape moves by itself
        }
    }

    /// <summary>The shortcut pressed again while the list is open: one further down.</summary>
    public void SelectNext() => Select(_rows.Count == 0 ? -1 : (Rows.SelectedIndex + 1) % _rows.Count);

    public void Dismiss() { if (!_closing) Close(); }

    private Row? Selected => Rows.SelectedItem as Row;

    private IReadOnlyList<ClosedItem> Together => Selected is { } row ? ClosedList.Together(_items, row.Item) : [];

    internal void Select(int index)
    {
        if (index < 0 || index >= _rows.Count) { Focus(); return; }
        Rows.SelectedIndex = index;
        Rows.UpdateLayout();
        (Rows.ItemContainerGenerator.ContainerFromIndex(index) as ListBoxItem)?.Focus();
    }

    private void ShowState()
    {
        bool any = _rows.Count > 0, tape = any && _theme.Look == Look.Tape;
        Empty.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
        Rows.Visibility = Foot.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
        ReelsPlace.Visibility = Head.Visibility = Now.Visibility = tape ? Visibility.Visible : Visibility.Collapsed;
        ShowSelected();
    }

    private void ShowSelected()
    {
        int together = Together.Count;
        TogetherButton.Visibility = together > 1 ? Visibility.Visible : Visibility.Hidden;
        TogetherButton.Content = $"Reopen these {together}";
        TogetherButton.ToolTip = "Everything that was closed within the same minute (Shift+Enter)";
        System.Windows.Automation.AutomationProperties.SetName(TogetherButton, $"Reopen all {together} that were closed within the same minute");
        if (_theme.Look != Look.Tape || Selected is not { } row) return;
        NowName.Text = row.Name;
        NowDetail.Text = $"{row.Detail}, {row.Ago}";
        Wind();
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        bool onButton = TogetherButton.IsKeyboardFocused;
        switch (e.Key)
        {
            case Key.Escape: Dismiss(); break;
            case Key.Enter when Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) || onButton: PickTogether(); break;
            case Key.Enter when Selected is { } row: Pick([row.Item]); break;
            case Key.Delete when Selected is { } row && !onButton:
                int at = Rows.SelectedIndex;
                _rows.Remove(row);
                _forget(row.Item);
                ShowState();
                Select(Math.Min(at, _rows.Count - 1));
                break;
            case Key.Down or Key.Right when !onButton: Select(Math.Min(Rows.SelectedIndex + 1, _rows.Count - 1)); break;
            case Key.Up or Key.Left when !onButton: Select(Math.Max(Rows.SelectedIndex - 1, 0)); break;
            default: return;
        }
        e.Handled = true;
    }

    private void OnWheel(object sender, MouseWheelEventArgs e)
    {
        if (_rows.Count > 0) Select(Math.Clamp(Rows.SelectedIndex - Math.Sign(e.Delta), 0, _rows.Count - 1));
        e.Handled = true;
    }

    private void Pick(IReadOnlyList<ClosedItem> items)
    {
        Dismiss();
        _reopen(items);
    }

    private void PickTogether() { if (Together is { Count: > 0 } all) Pick(all); }

    private readonly RestingMouse _mouse = new();

    /// <summary>
    /// The list opens in the middle of the screen, where the mouse often is. WPF reports a move whenever something new is below it, and
    /// that must not take the selection away from the arrow keys.
    /// </summary>
    internal sealed class RestingMouse
    {
        private Win32.POINT _at = Now();
        private static Win32.POINT Now() { Win32.GetCursorPos(out var p); return p; }

        public bool Moved() => Moved(Now());
        internal bool Moved(Win32.POINT now)
        {
            if (now.X == _at.X && now.Y == _at.Y) return false;
            _at = now;
            return true;
        }
    }

    private static Row? RowUnder(MouseEventArgs e) => (e.OriginalSource as FrameworkElement)?.DataContext as Row;

    // ---- The tape ----

    private void Wind()
    {
        _tape.Target = Rows.SelectedIndex * Piece;
        _reels!.Wound = 1 - (_rows.Count < 2 ? 0.5 : 0.15 + 0.7 * Rows.SelectedIndex / (_rows.Count - 1));
        if (!SystemParameters.ClientAreaAnimation || !IsVisible) { _tape.Snap(); ShowTape(); return; }
        if (_winding) return;
        _winding = true;
        _lastFrame = TimeSpan.Zero;
        CompositionTarget.Rendering += OnFrame;
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        if (now == _lastFrame) return;
        _tape.Step(_lastFrame == TimeSpan.Zero ? 1.0 / 60 : Math.Clamp((now - _lastFrame).TotalSeconds, 0, 1.0 / 30));
        _lastFrame = now;
        if (_tape.Settled) { _tape.Snap(); StopWinding(); }
        ShowTape();
    }

    private void StopWinding()
    {
        if (_winding) CompositionTarget.Rendering -= OnFrame;
        _winding = false;
    }

    /// <summary>Moves the tape so that what is selected is below the mark.</summary>
    internal void ShowTape()
    {
        if (_reels == null) return;
        _scroller ??= Rows.Template.FindName("Scroller", Rows) as ScrollViewer;
        _scroller?.ScrollToHorizontalOffset(_tape.Value);
        _reels.Angle = -_tape.Value * 1.6;
    }

    private void Center()
    {
        var h = new WindowInteropHelper(this).Handle;
        Win32.GetCursorPos(out var mouse);
        var mi = new Win32.MONITORINFO { cbSize = Marshal.SizeOf<Win32.MONITORINFO>() };
        if (h == IntPtr.Zero || !Win32.GetMonitorInfo(Win32.MonitorFromPoint(mouse, 2), ref mi) || !Win32.GetWindowRect(h, out var r)) return;
        var a = mi.rcWork;
        Win32.SetWindowPos(h, IntPtr.Zero, a.Left + (a.Right - a.Left - (r.Right - r.Left)) / 2, a.Top + (a.Bottom - a.Top - (r.Bottom - r.Top)) / 3, 0, 0,
            Win32.SWP_NOSIZE | Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE);
    }
}
