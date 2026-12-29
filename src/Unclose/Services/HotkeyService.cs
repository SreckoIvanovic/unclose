using System.Text;
using System.Windows.Interop;
using System.Windows.Threading;
using Unclose.Core;
using Unclose.Native;

namespace Unclose.Services;

/// <summary>
/// Which window is in front, after it changed. For a moment, and on a busy computer for longer, Windows still names the window
/// from before, or none at all. One question would sometimes get the wrong answer for good, so it is asked for three seconds.
/// </summary>
internal sealed class FrontWatch(Func<IntPtr> ask, Action<IntPtr> tell)
{
    internal const int Times = 20;
    private int _asked;

    public void Changed(IntPtr window)
    {
        _asked = 0;
        if (window != IntPtr.Zero) tell(window);
    }

    /// <returns>Whether to ask again.</returns>
    public bool Ask()
    {
        bool again = ++_asked < Times;
        var window = ask();
        if (window != IntPtr.Zero || !again) tell(window); // nobody in front says nothing, unless it stays so
        return again;
    }
}

/// <summary>
/// The global shortcut. Windows gives such a shortcut to one program and takes it from all others, so it is held only while
/// the program in front has no Ctrl+Shift+T of its own. Use it from the UI thread.
/// </summary>
public sealed class HotkeyService : IDisposable
{
    private const int Id = 1;
    private static readonly TimeSpan HoldTime = TimeSpan.FromMilliseconds(350);

    private readonly HwndSource _window;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly DispatcherTimer _release, _grace, _settled;
    private readonly Win32.WinEventProc _foregroundChanged;
    private readonly IntPtr _hook;
    private readonly FrontWatch _front;
    private Shortcut? _shortcut;
    private IReadOnlyList<string> _ownShortcut = [];
    private DateTime _pressedAt, _keepUntil;
    private IntPtr _keepOver;
    private bool _held, _toldTaken, _suspended;

    public event Action? Pressed;
    public event Action? LongPressed;
    /// <summary>Another program holds the shortcut.</summary>
    public event Action? Taken;

    public HotkeyService(HwndSource window)
    {
        _window = window;
        _window.AddHook(OnMessage);
        _release = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(15) };
        _release.Tick += (_, _) => WatchKey();
        _grace = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        _grace.Tick += (_, _) => { if (DateTime.UtcNow > _keepUntil || MovedOn()) EndGrace(); };
        // The event comes before GetForegroundWindow agrees with it, so the event's own window is used, and after that Windows is asked as well.
        _front = new FrontWatch(Win32.GetForegroundWindow, Update);
        _settled = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
        _settled.Tick += (_, _) => { if (!_front.Ask()) _settled.Stop(); };
        _foregroundChanged = (_, _, window, _, _, _, _) => _dispatcher.BeginInvoke(() => { _front.Changed(window); _settled.Stop(); _settled.Start(); });
        _hook = Win32.SetWinEventHook(Win32.EVENT_SYSTEM_FOREGROUND, Win32.EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, _foregroundChanged, 0, 0, Win32.WINEVENT_OUTOFCONTEXT);
    }

    /// <summary>False when the text is not a shortcut or another program has it.</summary>
    public bool Set(string shortcut, IReadOnlyList<string> ownShortcut)
    {
        Release();
        _shortcut = Shortcut.Parse(shortcut);
        _ownShortcut = ownShortcut;
        _toldTaken = false;
        if (_shortcut == null) return false;
        bool free = Hold();
        Update();
        return free;
    }

    /// <summary>
    /// Keeps the shortcut for a few seconds although the program in front has its own. Two cases need it: the window that was just
    /// closed made room for a browser, or a program with its own shortcut was just brought back and the next press should bring back
    /// the next thing. It ends as soon as the person does something in the program in front.
    /// </summary>
    /// <param name="window">Only over this window, or zero for whichever is in front.</param>
    public void Keep(TimeSpan time, IntPtr window = default)
    {
        _keepOver = window;
        _keepUntil = DateTime.UtcNow + time;
        MovedOn(); // forget the click that closed the window
        _grace.Start();
        Update();
    }

    // A click, or the W and F4 of closing something there: from now on the shortcut means that program again
    private static bool MovedOn()
    {
        bool any = false;
        foreach (int key in (int[])[1, 2, 4, 'W', 0x73]) any |= Win32.GetAsyncKeyState(key) != 0;
        return any;
    }

    private void EndGrace()
    {
        _grace.Stop();
        _keepUntil = default;
        Update();
    }

    /// <summary>While a new shortcut is being typed in the settings, the old one must not react.</summary>
    public bool Suspended
    {
        get => _suspended;
        set { _suspended = value; if (value) Release(); else Update(); }
    }

    /// <summary>Leaves the shortcut to the browser in front, which is about to be sent the same keys.</summary>
    public void LeaveToFront()
    {
        _grace.Stop();
        _settled.Stop();
        _keepUntil = default;
        Release();
    }

    private void Release()
    {
        if (!_held) return;
        Win32.UnregisterHotKey(_window.Handle, Id);
        _held = false;
    }

    private bool Hold()
    {
        if (_held) return true;
        if (_shortcut is not { } s) return false;
        uint mods = (s.Ctrl ? Win32.MOD_CONTROL : 0) | (s.Alt ? Win32.MOD_ALT : 0) | (s.Shift ? Win32.MOD_SHIFT : 0) | (s.Win ? Win32.MOD_WIN : 0);
        return _held = Win32.RegisterHotKey(_window.Handle, Id, mods | Win32.MOD_NOREPEAT, (uint)s.Key);
    }

    private void Update() => Update(Win32.GetForegroundWindow());

    private void Update(IntPtr front)
    {
        if (_shortcut == null || _suspended) return;
        if (BelongsTo(front)) { Release(); return; }
        if (Hold()) { _toldTaken = false; return; }
        if (_toldTaken) return;
        _toldTaken = true;
        Log.Write("The shortcut is taken");
        Taken?.Invoke();
    }

    private bool BelongsTo(IntPtr front)
    {
        // Only Ctrl+Shift+T means "reopen" elsewhere. A shortcut people chose themselves always works.
        if (_shortcut?.ToString() != Shortcut.Default) return false;
        if (front == IntPtr.Zero || (DateTime.UtcNow <= _keepUntil && (_keepOver == IntPtr.Zero || _keepOver == front))) return false;
        return ProgramRules.Matches(_ownShortcut, ExeOf(front));
    }

    private static string? ExeOf(IntPtr window)
    {
        var process = Win32.OpenProcess(Win32.PROCESS_QUERY_LIMITED_INFORMATION, false, Win32.ProcessOf(window));
        if (process == IntPtr.Zero) return null;
        var sb = new StringBuilder(2048);
        int n = sb.Capacity;
        bool ok = Win32.QueryFullProcessImageName(process, 0, sb, ref n);
        Win32.CloseHandle(process);
        return ok ? sb.ToString() : null;
    }

    private IntPtr OnMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != Win32.WM_HOTKEY || wParam != Id) return IntPtr.Zero;
        handled = true;
        _pressedAt = DateTime.UtcNow;
        _release.Start();
        return IntPtr.Zero;
    }

    // Short or long is known only once the key is let go or has been down long enough
    private void WatchKey()
    {
        bool down = _shortcut != null && Win32.IsKeyDown(_shortcut.Key);
        if (down && DateTime.UtcNow - _pressedAt < HoldTime) return;
        _release.Stop();
        (down ? LongPressed : Pressed)?.Invoke();
    }

    public void Dispose()
    {
        Release();
        Win32.UnhookWinEvent(_hook);
        _release.Stop();
        _grace.Stop();
        _settled.Stop();
    }
}
