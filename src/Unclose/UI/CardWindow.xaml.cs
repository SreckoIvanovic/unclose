using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Unclose.Native;

namespace Unclose.UI;

/// <summary>What the small card says.</summary>
/// <param name="Link">Text of an optional action under the message.</param>
public sealed record CardMessage(string Heading, string? Detail = null, Task<ImageSource?>? Icon = null, string? Link = null, Action? OnLink = null);

/// <summary>The small card in the corner. It never takes the focus: people go on typing where they were.</summary>
public partial class CardWindow : Window
{
    private readonly Spring _y = new(0), _opacity = new(0) { Stiffness = 220, Damping = 30 };
    private readonly DispatcherTimer _hide = new();
    private TimeSpan _lastFrame;
    private bool _animating;
    private Action? _onLink;
    private int _shown;

    public CardWindow()
    {
        InitializeComponent();
        Slide.Opacity = 0;
        _hide.Tick += (_, _) => { if (!IsMouseOver) Leave(); };
        Link.MouseLeftButtonUp += (_, _) => { _onLink?.Invoke(); Leave(); };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var h = new WindowInteropHelper(this).Handle;
        long style = Win32.GetWindowLongPtr(h, Win32.GWL_EXSTYLE);
        Win32.SetWindowLongPtr(h, Win32.GWL_EXSTYLE, (IntPtr)(style | Win32.WS_EX_NOACTIVATE | Win32.WS_EX_TOOLWINDOW));
    }

    public async void Display(CardMessage message)
    {
        int turn = ++_shown;
        Heading.Text = message.Heading;
        Detail.Text = message.Detail ?? "";
        Detail.Visibility = message.Detail == null ? Visibility.Collapsed : Visibility.Visible;
        Link.Text = message.Link ?? "";
        Link.Visibility = message.Link == null ? Visibility.Collapsed : Visibility.Visible;
        _onLink = message.OnLink;
        Picture.Source = null;
        Glyph.Visibility = Visibility.Visible;

        bool wasHidden = !IsVisible;
        if (wasHidden) Show();
        UpdateLayout();
        Place();
        _hide.Stop();
        _hide.Interval = TimeSpan.FromSeconds(message.Link != null ? 6 : message.Detail?.Length > 20 ? 3.5 : 2);
        _hide.Start();
        if (wasHidden) { _y.Value = 26; _y.Velocity = 0; }
        MoveTo(0, 100);
        UIElementAutomationPeer.CreatePeerForElement(this)?.RaiseNotificationEvent(AutomationNotificationKind.ActionCompleted,
            AutomationNotificationProcessing.MostRecent, message.Detail == null ? message.Heading : $"{message.Heading}. {message.Detail}", "Unclose");

        if (message.Icon == null) return;
        var icon = await message.Icon;
        if (turn != _shown || icon == null) return;
        Picture.Source = icon;
        Glyph.Visibility = Visibility.Collapsed;
    }

    private void Leave()
    {
        _hide.Stop();
        MoveTo(26, 0);
    }

    /// <summary>Bottom right on the screen where the mouse is, in that screen's own pixels.</summary>
    private void Place()
    {
        Win32.GetCursorPos(out var mouse);
        var mi = new Win32.MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<Win32.MONITORINFO>() };
        var h = new WindowInteropHelper(this).Handle;
        if (!Win32.GetMonitorInfo(Win32.MonitorFromPoint(mouse, 2), ref mi)) return;
        for (int i = 0; i < 2; i++) // the size changes when the window lands on a screen with another scale
        {
            Win32.GetWindowRect(h, out var r);
            Win32.SetWindowPos(h, IntPtr.Zero, mi.rcWork.Right - (r.Right - r.Left), mi.rcWork.Bottom - (r.Bottom - r.Top), 0, 0,
                Win32.SWP_NOSIZE | Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE);
        }
    }

    private void MoveTo(double y, double opacity)
    {
        _y.Target = y;
        _opacity.Target = opacity;
        if (!SystemParameters.ClientAreaAnimation) { _y.Snap(); _opacity.Snap(); Apply(); return; }
        if (_animating) return;
        _animating = true;
        _lastFrame = TimeSpan.Zero;
        CompositionTarget.Rendering += OnFrame;
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        if (now == _lastFrame) return;
        double dt = _lastFrame == TimeSpan.Zero ? 1.0 / 60 : Math.Clamp((now - _lastFrame).TotalSeconds, 0, 1.0 / 30);
        _lastFrame = now;
        _y.Step(dt);
        _opacity.Step(dt);
        if (_y.Settled && _opacity.Settled)
        {
            _y.Snap();
            _opacity.Snap();
            CompositionTarget.Rendering -= OnFrame;
            _animating = false;
        }
        Apply();
    }

    private void Apply()
    {
        Offset.Y = _y.Value;
        Slide.Opacity = Math.Clamp(_opacity.Value / 100, 0, 1);
        if (!_animating && _opacity.Target == 0) Hide();
    }
}
