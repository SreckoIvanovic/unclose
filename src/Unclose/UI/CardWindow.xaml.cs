using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Unclose.Core;
using Unclose.Native;

namespace Unclose.UI;

/// <summary>The small card that says what came back. It never takes the focus: people go on typing where they were.</summary>
public partial class CardWindow : Window
{
    private readonly DispatcherTimer _hide = new();
    private CardFace? _face;
    private Theme? _theme;
    private double _scale;
    private TimeSpan _lastFrame;
    private bool _animating, _leaving;
    private int _shown;

    public CardWindow()
    {
        InitializeComponent();
        _hide.Tick += (_, _) => { if (!IsMouseOver) Leave(); };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        SetStyle(Win32.WS_EX_NOACTIVATE | Win32.WS_EX_TOOLWINDOW, true);
    }

    public async void Display(CardMessage message)
    {
        int turn = ++_shown;
        UseFace();
        _face!.Say(message);
        _face.SetIcon(null);

        if (!IsVisible) Show();
        // Clicks go to the program behind it, except when there is something to click on
        SetStyle(Win32.WS_EX_TRANSPARENT, message.Link == null);
        UpdateLayout();
        Place();
        _hide.Stop();
        _hide.Interval = TimeSpan.FromSeconds(message.Link != null ? 7 : message.Kind is CardKind.Problem || message.Detail?.Length > 20 ? 4 : _theme!.Look == Look.Simple ? 2 : 2.8);
        if (message.Kind != CardKind.Working) _hide.Start(); // that one stays until there is a result
        _leaving = false;
        _face.Enter();
        Animate();
        UIElementAutomationPeer.CreatePeerForElement(this)?.RaiseNotificationEvent(AutomationNotificationKind.ActionCompleted,
            AutomationNotificationProcessing.MostRecent, message.Spoken, "Unclose");

        if (message.Icon == null) return;
        var icon = await message.Icon;
        if (turn == _shown && icon != null) _face.SetIcon(icon);
    }

    private void UseFace()
    {
        if (_face != null && ReferenceEquals(_theme, Skin.Current) && _scale == Skin.TextScale) return;
        (_theme, _scale) = (Skin.Current, Skin.TextScale);
        _face = CardFace.For(_theme);
        _face.LinkUsed += Leave;
        Skin.Scale(_face);
        Content = _face;
    }

    private void Leave()
    {
        _hide.Stop();
        _leaving = true;
        _face?.Leave();
        Animate();
    }

    private void SetStyle(long style, bool on)
    {
        var h = new WindowInteropHelper(this).Handle;
        long now = Win32.GetWindowLongPtr(h, Win32.GWL_EXSTYLE);
        Win32.SetWindowLongPtr(h, Win32.GWL_EXSTYLE, (IntPtr)(on ? now | style : now & ~style));
    }

    /// <summary>
    /// On the screen where the mouse is, in that screen's own pixels. In the corner, or hanging from the top edge:
    /// there between the middle and the buttons of a maximized window, so that it covers neither.
    /// </summary>
    private void Place()
    {
        Win32.GetCursorPos(out var mouse);
        var mi = new Win32.MONITORINFO { cbSize = Marshal.SizeOf<Win32.MONITORINFO>() };
        var h = new WindowInteropHelper(this).Handle;
        if (!Win32.GetMonitorInfo(Win32.MonitorFromPoint(mouse, 2), ref mi)) return;
        var a = mi.rcWork;
        for (int i = 0; i < 2; i++) // the size changes when the window lands on a screen with another scale
        {
            Win32.GetWindowRect(h, out var r);
            int width = r.Right - r.Left, height = r.Bottom - r.Top;
            var (x, y) = _face!.Hangs
                ? (Math.Min(a.Left + (a.Right - a.Left) * 3 / 4 - width / 2, a.Right - width), a.Top)
                : (a.Right - width, a.Bottom - height);
            Win32.SetWindowPos(h, IntPtr.Zero, x, y, 0, 0, Win32.SWP_NOSIZE | Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE);
        }
    }

    private void Animate()
    {
        if (!SystemParameters.ClientAreaAnimation) { _face!.Step(double.PositiveInfinity); HideIfGone(); return; }
        if (_animating) return;
        _animating = true;
        _lastFrame = TimeSpan.Zero;
        CompositionTarget.Rendering += OnFrame;
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        if (now == _lastFrame) return;
        double seconds = _lastFrame == TimeSpan.Zero ? 1.0 / 60 : Math.Clamp((now - _lastFrame).TotalSeconds, 0, 1.0 / 30);
        _lastFrame = now;
        _face!.Step(seconds);
        if (_face.Moving) return;
        CompositionTarget.Rendering -= OnFrame;
        _animating = false;
        HideIfGone();
    }

    private void HideIfGone() { if (_leaving) Hide(); }
}
