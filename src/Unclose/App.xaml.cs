using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;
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
    private bool _paused, _shuttingDown, _reopening;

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
        Skin.ReadTextScale();
        Skin.Use(Themes.Find(_settings.Theme));
        SystemEvents.UserPreferenceChanged += OnWindowsLooksDifferent;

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

        _restorer = new Restorer(beforeKeys: () => Dispatcher.Invoke(() => _hotkey?.LeaveToFront()), ignore: _watcher.Ignore);
        _tray = new TrayIcon(_messages, () => new TrayState(_settings.Shortcut, _paused, _list.Items.Count > 0, LastTogether.Count),
            new TrayActions(ReopenLast, () => _ = ReopenTogether(LastTogether), ShowList, TogglePause, ShowSettings, ShowWatchWindow, Forget, Shutdown));

        _hotkey = new HotkeyService(_messages);
        _hotkey.Pressed += () => { if (_listWindow != null) _listWindow.SelectNext(); else ReopenLast(); };
        _hotkey.LongPressed += ShowList;
        _hotkey.Taken += () => Say(new CardMessage(CardKind.Note, $"Another app is using {_settings.Shortcut}", "Pick a different shortcut", Link: "Open settings", OnLink: ShowSettings));
        _hotkey.Set(_settings.Shortcut, _settings.OwnShortcut);

        if (e.Args.Contains("--watch")) ShowWatchWindow();
        if (e.Args.Contains("--settings")) ShowSettings();
        if (!_settings.Welcomed) ShowWelcome(cameBack: false);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        SystemEvents.UserPreferenceChanged -= OnWindowsLooksDifferent;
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

    /// <summary>A contrast theme was turned on or off, or replaced by another one.</summary>
    private void OnWindowsLooksDifferent(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category is UserPreferenceCategory.Accessibility or UserPreferenceCategory.Color or UserPreferenceCategory.General or UserPreferenceCategory.VisualStyle)
            Dispatcher.BeginInvoke(() => { if (Skin.HighContrast || !ReferenceEquals(Skin.Current, Skin.Chosen)) Skin.Refresh(); });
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

    private IReadOnlyList<ClosedItem> LastTogether => _list.Items.Count == 0 ? [] : ClosedList.Together(_list.Items, _list.Items[0]);

    private void Forget()
    {
        _list.Clear();
        _notes.Clear();
        DeleteList();
        Say(new CardMessage(CardKind.Note, "Everything is forgotten"));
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
        else Say(new CardMessage(CardKind.Note, "Nothing to reopen yet"));
    }

    private async Task Reopen(ClosedItem item)
    {
        var icon = Icons.For(item);
        var (name, drawer) = (ItemText.Name(item), ItemText.Drawer(item));
        var work = _restorer!.Restore(item);
        // Big programs take a while. Say that the press was heard.
        if (await Task.WhenAny(work, Task.Delay(700)) != work) Say(new CardMessage(CardKind.Working, "Reopening " + name, Name: name, Drawer: drawer, Icon: icon));

        var result = await work;
        switch (result.Outcome)
        {
            case RestoreOutcome.Done:
                Say(new CardMessage(CardKind.Done, ItemText.Reopened(item), ItemText.ReopenedDetail(item), name, drawer, icon));
                CameBack(item, result);
                break;
            case RestoreOutcome.FileGone:
                string? folder = item.Document is { } d ? Path.GetDirectoryName(d) : null;
                bool canOpen = folder != null && Directory.Exists(folder);
                Say(new CardMessage(CardKind.Problem, $"{result.Missing} is no longer there", null, name, drawer, icon, canOpen ? "Open its folder" : null,
                    canOpen ? () => _ = _restorer.Restore(new ClosedItem { Kind = ClosedKind.FolderWindow, Folders = [folder!] }) : null));
                break;
            case RestoreOutcome.ProgramGone:
                Say(new CardMessage(CardKind.Problem, $"{result.Missing} is no longer installed there", null, name, drawer));
                break;
            default:
                _list.Add(item); // nothing came back, so it is not lost either
                Say(new CardMessage(CardKind.Problem, "Couldn't reopen " + name, "It is still on the list", name, drawer, icon));
                break;
        }
    }

    /// <summary>Everything that was closed together. The one closed first comes back last and so ends up in front, like it was.</summary>
    private async Task ReopenTogether(IReadOnlyList<ClosedItem> items)
    {
        if (_reopening) return;
        _reopening = true;
        try
        {
            int back = 0;
            for (int i = 0; i < items.Count; i++)
            {
                if (_list.Take(items[i].Id) is not { } item) continue;
                string name = ItemText.Name(item);
                Say(new CardMessage(CardKind.Working, $"Reopening {i + 1} of {items.Count}", name, $"{i + 1} of {items.Count}: {name}", ItemText.Drawer(item), Icons.For(item)));
                var result = await _restorer!.Restore(item);
                if (result.Outcome == RestoreOutcome.Done) { back++; CameBack(item, result); }
                else if (result.Outcome == RestoreOutcome.Failed) _list.Add(item);
            }
            var (heading, detail) = ItemText.ReopenedTogether(back, items.Count);
            Say(new CardMessage(back > 0 ? CardKind.Done : CardKind.Problem, heading, detail, $"{back} {(back == 1 ? "window" : "windows")}"));
        }
        finally { _reopening = false; }
    }

    private void CameBack(ClosedItem item, RestoreResult result)
    {
        _hotkey?.Keep(TimeSpan.FromSeconds(4), result.Window);
        if (item.Document != null) _watcher?.Remember(result.Window, item.Document);
    }

    // ---- Windows ----

    private void Say(CardMessage message)
    {
        if (!_settings.ShowCard) return;
        Skin.ReadTextScale();
        (_card ??= new CardWindow()).Display(message);
    }

    private async void ShowList()
    {
        if (_listWindow != null) { _listWindow.Dismiss(); return; }
        await _watcher!.Flush();
        if (_listWindow != null) return;
        Skin.ReadTextScale();
        _listWindow = new ListWindow(_list.Items, Pick, item => _list.Take(item.Id));
        _listWindow.Closed += (_, _) => _listWindow = null;
        _listWindow.Show();
    }

    private void Pick(IReadOnlyList<ClosedItem> items)
    {
        if (items.Count > 1) _ = ReopenTogether(items);
        else if (_list.Take(items[0].Id) is { } taken) _ = Reopen(taken);
    }

    private void ShowWelcome(bool cameBack, Point at = default)
    {
        Skin.ReadTextScale();
        var w = new WelcomeWindow(_settings.Shortcut, cameBack, AutoStart.SetAsync);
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
            Skin.ReadTextScale();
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
            Skin.ReadTextScale();
            _settingsWindow = new SettingsWindow(_settings, Change,
                tryShortcut: text => { bool ok = _hotkey!.Set(text, _settings.OwnShortcut); if (ok) Change(s => s.Shortcut = text); return ok; },
                typingShortcut: on => _hotkey!.Suspended = on,
                autoStart: on => on == null ? AutoStart.IsOnAsync() : AutoStart.SetAsync(on.Value));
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
        var (shortcutBefore, ownBefore) = (_settings.Shortcut, _settings.OwnShortcut);
        change(_settings);
        JsonFile.Write(AppFolder.Settings, _settings);

        _list.Capacity = _settings.Remember;
        _list.RemoveAll(i => ProgramRules.Matches(_settings.Excluded, i.ExePath) || ProgramRules.Matches(_settings.Excluded, i.AppName));
        SaveList();
        TellWatcher();
        if (shortcutBefore == _settings.Shortcut && !ownBefore.SequenceEqual(_settings.OwnShortcut)) _hotkey?.Set(_settings.Shortcut, _settings.OwnShortcut);
        if (Skin.Chosen.Name != _settings.Theme) Skin.Use(Themes.Find(_settings.Theme));
        _tray?.Refresh();
    }
}
