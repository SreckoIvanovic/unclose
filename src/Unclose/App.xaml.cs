using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Unclose.Core;
using Unclose.Native;
using Unclose.Services;
using Unclose.UI;

namespace Unclose;

/// <summary>Holds the parts together. Everything here runs on the UI thread.</summary>
public partial class App : Application
{
    private const int NotesToKeep = 200;
    private const int WM_QUERYENDSESSION = 0x0011, WM_ENDSESSION = 0x0016, WM_SHOW_SETTINGS = 0x8001;
    private const string MessagesTitle = "Unclose messages";

    private readonly ObservableCollection<WatchNote> _notes = [];
    private readonly ClosedList _list = new();
    private Mutex? _single;
    private Settings _settings = new();
    private HwndSource? _messages;
    private WindowWatcher? _watcher;
    private Restorer? _restorer;
    private HotkeyService? _hotkey;
    private TrayIcon? _tray;
    private CardWindow? _card;
    private ListWindow? _listWindow;
    private WatchWindow? _watchWindow;
    private SettingsWindow? _settingsWindow;
    private Point? _welcomeWasAt;
    private bool _paused, _shuttingDown;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        int dir = Array.IndexOf(e.Args, "--data-dir");
        if (dir >= 0 && dir + 1 < e.Args.Length) AppFolder.Dir = Path.GetFullPath(e.Args[dir + 1]);

        _single = new Mutex(true, "Unclose.SingleInstance", out bool first);
        if (!first)
        {
            // Started again: people expect to see something, so the one that is running shows its settings
            var running = Win32.FindWindowEx(IntPtr.Zero, IntPtr.Zero, null, MessagesTitle);
            Win32.AllowSetForegroundWindow(Win32.ProcessOf(running));
            Win32.PostMessage(running, WM_SHOW_SETTINGS, IntPtr.Zero, IntPtr.Zero);
            Shutdown();
            return;
        }

        DispatcherUnhandledException += (_, x) => { Log.Error("Window", x.Exception); x.Handled = true; };
        AppDomain.CurrentDomain.UnhandledException += (_, x) => { if (x.ExceptionObject is Exception ex) Log.Error("Fatal", ex); };
        TaskScheduler.UnobservedTaskException += (_, x) => { Log.Error("Task", x.Exception); x.SetObserved(); };
        Log.Write("Started");

        _settings = Settings.Load(AppFolder.Settings);
        _list.Capacity = _settings.Remember;
        if (_settings.KeepAfterRestart && JsonFile.Read<List<ClosedItem>>(AppFolder.ClosedList) is { } saved) _list.Load(saved);
        if (!_settings.KeepAfterRestart) DeleteList();
        _list.Changed += SaveList;

        // Hidden, but a real top-level window: only those are told that Windows is shutting down
        _messages = new HwndSource(new HwndSourceParameters(MessagesTitle) { WindowStyle = 0, ExtendedWindowStyle = (int)Win32.WS_EX_TOOLWINDOW });
        _messages.AddHook(OnMessage);
        Win32.SetProcessShutdownParameters(0x3FF, 0); // asked first, before the windows of other programs start to disappear

        _watcher = new WindowWatcher();
        _watcher.Closed += item => Dispatcher.BeginInvoke(() => OnClosed(item));
        _watcher.Closing += () => Dispatcher.BeginInvoke(() => _hotkey?.Keep(TimeSpan.FromSeconds(1.5)));
        _watcher.Noted += note => Dispatcher.BeginInvoke(() =>
        {
            _notes.Insert(0, note);
            if (_notes.Count > NotesToKeep) _notes.RemoveAt(NotesToKeep);
        });
        TellWatcher();
        _watcher.Start();

        _restorer = new Restorer(beforeKeys: () => Dispatcher.Invoke(() => _hotkey?.LeaveToFront()));
        _tray = new TrayIcon(_messages, () => new TrayState(_settings.Shortcut, _paused, _list.Items.Count > 0),
            new TrayActions(ReopenLast, ShowList, TogglePause, ShowSettings, ShowWatchWindow, Forget, Shutdown));

        _hotkey = new HotkeyService(_messages);
        _hotkey.Pressed += () => { if (_listWindow != null) _listWindow.SelectNext(); else ReopenLast(); };
        _hotkey.LongPressed += ShowList;
        _hotkey.Taken += () => Say(new CardMessage($"Another app is using {_settings.Shortcut}", "Pick a different shortcut", Link: "Open settings", OnLink: ShowSettings));
        _hotkey.Set(_settings.Shortcut, _settings.OwnShortcut);

        if (e.Args.Contains("--watch")) ShowWatchWindow();
        if (e.Args.Contains("--settings")) ShowSettings();
        if (!_settings.Welcomed) ShowWelcome(cameBack: false);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _hotkey?.Dispose();
        _tray?.Dispose();
        _watcher?.Dispose();
        _restorer?.Dispose();
        if (_messages != null) Log.Write("Quit");
        base.OnExit(e);
    }

    private IntPtr OnMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_SHOW_SETTINGS) { handled = true; ShowSettings(); return IntPtr.Zero; }
        if (msg == WM_QUERYENDSESSION) _shuttingDown = true;
        else if (msg == WM_ENDSESSION) _shuttingDown = wParam != IntPtr.Zero; // zero: someone stopped the shutdown
        else return IntPtr.Zero;
        TellWatcher();
        handled = true;
        return msg == WM_QUERYENDSESSION ? 1 : 0; // 1: go ahead
    }

    private void TellWatcher() => _watcher!.Options = new WatchOptions([.. _settings.Excluded], _paused, _shuttingDown);

    // ---- The list ----

    private void OnClosed(ClosedItem item)
    {
        _list.Add(item);
        // Something else is in front now, perhaps a browser. A press in the next seconds still means what was just closed.
        _hotkey?.Keep(TimeSpan.FromSeconds(8));
    }

    private void SaveList()
    {
        if (_settings.KeepAfterRestart && _list.Items.Count > 0) JsonFile.Write(AppFolder.ClosedList, _list.Items);
        else DeleteList();
    }

    private static void DeleteList()
    {
        try { File.Delete(AppFolder.ClosedList); File.Delete(AppFolder.ClosedList + ".tmp"); File.Delete(JsonFile.InvalidCopyPath(AppFolder.ClosedList)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Error("Deleting the list", ex); }
    }

    private void Forget()
    {
        _list.Clear();
        _notes.Clear();
        DeleteList();
        Say(new CardMessage("Everything is forgotten"));
    }

    // ---- Reopening ----

    private async void ReopenLast()
    {
        if (_welcomeWasAt is { } at)
        {
            _welcomeWasAt = null;
            ShowWelcome(cameBack: true, at);
            return;
        }
        await _watcher!.Flush();
        if (_list.TakeLast() is { } item) await Reopen(item);
        else Say(new CardMessage("Nothing to reopen yet"));
    }

    private async Task Reopen(ClosedItem item)
    {
        var icon = Icons.For(item);
        var work = _restorer!.Restore(item);
        // Big programs take a while. Say that the press was heard.
        if (await Task.WhenAny(work, Task.Delay(700)) != work) Say(new CardMessage("Reopening " + ItemText.Name(item), Icon: icon));

        var result = await work;
        switch (result.Outcome)
        {
            case RestoreOutcome.Done:
                Say(new CardMessage(ItemText.Reopened(item), ItemText.ReopenedDetail(item), icon));
                _hotkey?.Keep(TimeSpan.FromSeconds(4), result.Window);
                if (item.Document != null) _watcher?.Remember(result.Window, item.Document);
                break;
            case RestoreOutcome.FileGone:
                string? folder = item.Document is { } d ? Path.GetDirectoryName(d) : null;
                bool canOpen = folder != null && Directory.Exists(folder);
                Say(new CardMessage($"{result.Missing} is no longer there", Icon: icon, Link: canOpen ? "Open its folder" : null,
                    OnLink: canOpen ? () => _ = _restorer.Restore(new ClosedItem { Kind = ClosedKind.FolderWindow, Folders = [folder!] }) : null));
                break;
            case RestoreOutcome.ProgramGone:
                Say(new CardMessage($"{result.Missing} is no longer installed there"));
                break;
            default:
                _list.Add(item); // nothing came back, so it is not lost either
                Say(new CardMessage("Couldn't reopen " + ItemText.Name(item), "It is still on the list", icon));
                break;
        }
    }

    // ---- Windows ----

    private void Say(CardMessage message)
    {
        if (!_settings.ShowCard) return;
        (_card ??= new CardWindow()).Display(message);
    }

    private async void ShowList()
    {
        if (_listWindow != null) { _listWindow.Dismiss(); return; }
        await _watcher!.Flush();
        if (_listWindow != null) return;
        _listWindow = new ListWindow(_list.Items, item => { if (_list.Take(item.Id) is { } taken) _ = Reopen(taken); }, item => _list.Take(item.Id));
        _listWindow.Closed += (_, _) => _listWindow = null;
        _listWindow.Show();
    }

    private void ShowWelcome(bool cameBack, Point at = default)
    {
        var w = new WelcomeWindow(_settings.Shortcut, cameBack, on => Change(s => s.StartWithWindows = on));
        if (cameBack)
        {
            w.WindowStartupLocation = WindowStartupLocation.Manual;
            (w.Left, w.Top) = (at.X, at.Y);
            Change(s => s.Welcomed = true);
        }
        else w.Closing += (_, _) =>
        {
            _welcomeWasAt = new Point(w.Left, w.Top);
            _hotkey?.Keep(TimeSpan.FromSeconds(30));
        };
        w.Show();
        w.Activate();
    }

    private void ShowWatchWindow()
    {
        if (_watchWindow == null)
        {
            _watchWindow = new WatchWindow(_notes);
            _watchWindow.Closed += (_, _) => _watchWindow = null;
            _watchWindow.Show();
        }
        _watchWindow.Activate();
    }

    private void ShowSettings()
    {
        if (_settingsWindow == null)
        {
            _settingsWindow = new SettingsWindow(_settings, Change,
                tryShortcut: text => { bool ok = _hotkey!.Set(text, _settings.OwnShortcut); if (ok) Change(s => s.Shortcut = text); return ok; },
                typingShortcut: on => _hotkey!.Suspended = on);
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
            _settingsWindow.Show();
        }
        _settingsWindow.Activate();
    }

    private void TogglePause()
    {
        _paused = !_paused;
        TellWatcher();
        _tray!.Refresh();
    }

    /// <summary>Makes one change, saves it and puts it to work.</summary>
    private void Change(Action<Settings> change)
    {
        bool startedBefore = _settings.StartWithWindows;
        var (shortcutBefore, ownBefore) = (_settings.Shortcut, _settings.OwnShortcut);
        change(_settings);
        JsonFile.Write(AppFolder.Settings, _settings);

        _list.Capacity = _settings.Remember;
        _list.RemoveAll(i => ProgramRules.Matches(_settings.Excluded, i.ExePath) || ProgramRules.Matches(_settings.Excluded, i.AppName));
        SaveList();
        TellWatcher();
        if (shortcutBefore == _settings.Shortcut && !ownBefore.SequenceEqual(_settings.OwnShortcut)) _hotkey?.Set(_settings.Shortcut, _settings.OwnShortcut);
        if (startedBefore != _settings.StartWithWindows) AutoStart.Apply(_settings.StartWithWindows);
        _tray?.Refresh();
    }
}
