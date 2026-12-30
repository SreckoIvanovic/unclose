using System.IO;
using System.Windows.Threading;
using Unclose.Core;
using Unclose.Native;

namespace Unclose.Services;

/// <summary>One decision of the watcher, for the "What Unclose sees" window. Kept in memory only.</summary>
public sealed record WatchNote(DateTime At, string What, bool Kept, string Reason);

/// <summary>What the watcher should leave alone. Replaced as a whole, so any thread can read it.</summary>
public sealed record WatchOptions(IReadOnlyList<string> Excluded, bool Paused, bool ShuttingDown);

/// <summary>
/// Follows every real window while it is alive and, when one goes away, decides whether it was closed.
/// Runs on its own thread; <see cref="Closed"/> and <see cref="Noted"/> are raised there.
/// </summary>
public sealed class WindowWatcher : IDisposable
{
    private static readonly TimeSpan SettleTime = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan JustUsedTime = TimeSpan.FromSeconds(1.5);

    private const int OfficeTriesAtMost = 15;

    private sealed class Tracked
    {
        public required IntPtr Window { get; init; }
        public required uint Process { get; init; }
        public required string Class { get; init; }
        public required DateTime Since { get; init; }
        public bool NoCloseButton { get; init; }
        public required ProgramInfo Program { get; set; }
        public string Title = "";
        public string? Document;
        public List<ExplorerTab> Tabs = [];
        public int ActiveTab;
        public WindowPlace? Place;
        public DateTime LastUsed;
        public bool Leaving, Ignored;
        public int OfficeTries;
        public bool IsExplorer => Class == ExplorerSource.WindowClass;
        public bool IsOffice => OfficeSource.IsOffice(Class);
    }

    private enum Part { Window, Tab, Document }
    private sealed record Leaving(Tracked Window, ClosedItem? Item, string? Problem, Part Part, bool JustUsed, DateTime At);

    private readonly StaThread _thread = new("Window watcher"), _office = new("Office reader");
    private readonly Dictionary<IntPtr, Tracked> _windows = [];
    private readonly Dictionary<IntPtr, IntPtr> _tabOwner = [];
    private readonly PendingCloses<Leaving> _pending = new();
    private readonly Queue<(uint Event, IntPtr Window)> _queue = new();
    private readonly HashSet<IntPtr> _changed = [];
    private readonly List<IntPtr> _hooks = [];
    private readonly string _temp = Path.GetFullPath(Path.GetTempPath()); // the full form, without a "~1"
    private readonly uint _ownProcess = (uint)Environment.ProcessId;

    private Win32.WinEventProc? _callback; // kept here so the garbage collector leaves it alone
    private DispatcherTimer _tick = null!, _settle = null!, _refresh = null!;
    private ExplorerSource? _explorer;
    private IVirtualDesktopManager? _desktops;
    private IntPtr _foreground;
    private bool _queued, _busy, _explorerChanged;
    private int _emptyExplorerReads;

    public event Action<ClosedItem>? Closed;
    /// <summary>A window or tab in use is going away; half a second later it is known whether it was closed.</summary>
    public event Action? Closing;
    public event Action<WatchNote>? Noted;

    public WatchOptions Options { get; set; } = new([], false, false);

    public void Start() => _thread.Post(() =>
    {
        _explorer = new ExplorerSource();
        try { _desktops = (IVirtualDesktopManager)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("AA509086-5CA9-4C25-8F95-589D3C07B48A"))!)!; }
        catch (Exception ex) { Log.Error("Virtual desktops", ex); }

        _callback = OnEvent;
        foreach (var (first, last) in new[]
        {
            (Win32.EVENT_SYSTEM_FOREGROUND, Win32.EVENT_SYSTEM_FOREGROUND), (Win32.EVENT_SYSTEM_MOVESIZEEND, Win32.EVENT_SYSTEM_MOVESIZEEND),
            (Win32.EVENT_OBJECT_DESTROY, Win32.EVENT_OBJECT_HIDE), (Win32.EVENT_OBJECT_NAMECHANGE, Win32.EVENT_OBJECT_NAMECHANGE),
            (Win32.EVENT_OBJECT_CLOAKED, Win32.EVENT_OBJECT_UNCLOAKED),
        })
            _hooks.Add(Win32.SetWinEventHook(first, last, IntPtr.Zero, _callback, 0, 0, Win32.WINEVENT_OUTOFCONTEXT | Win32.WINEVENT_SKIPOWNPROCESS));

        _tick = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => Guarded(Tick), _thread.Dispatcher);
        _settle = new DispatcherTimer(TimeSpan.FromMilliseconds(100), DispatcherPriority.Normal, (_, _) => Guarded(() => Settle(SettleTime)), _thread.Dispatcher) { IsEnabled = false };
        _refresh = new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Background, (_, _) => Guarded(Refresh), _thread.Dispatcher) { IsEnabled = false };

        Guarded(() =>
        {
            Win32.EnumWindows((h, _) => { Follow(h, DateTime.UtcNow, "already open"); return true; }, IntPtr.Zero);
            _foreground = Win32.GetForegroundWindow();
            RefreshExplorer();
        });
        Log.Write($"Watching, {_windows.Count} windows open");
    });

    /// <summary>Decides now about windows that closed a moment ago, so that a quick Ctrl+Shift+T finds them.</summary>
    public Task Flush() => _thread.Run(() => { Guarded(ProcessQueue); Guarded(() => Settle(TimeSpan.Zero)); return true; });

    /// <summary>
    /// Says which document was just reopened in a window. Programs started this way do not always have it on their command line,
    /// and closing the same document a second time should bring it back again.
    /// </summary>
    public void Remember(IntPtr window, string document) => _thread.Post(() => Guarded(() =>
    {
        if (_windows.TryGetValue(window, out var w) && !w.IsOffice) w.Document = document;
    }));

    /// <summary>A window that Unclose opened for its own use. Nobody wants that one back.</summary>
    public void Ignore(IntPtr window, bool ignored) => _thread.Post(() => Guarded(() =>
    {
        if ((_windows.TryGetValue(window, out var known) ? known : Follow(window, DateTime.UtcNow, "opened")) is { } w) w.Ignored = ignored;
    }));

    public void Dispose()
    {
        _thread.Post(() => _hooks.ForEach(h => Win32.UnhookWinEvent(h)));
        _thread.Dispose();
        _office.Dispose();
    }

    // ---- Events ----

    // Windows calls this for every change on the screen. It only sorts out what matters and queues it.
    private void OnEvent(IntPtr hook, uint evt, IntPtr h, int idObject, int idChild, uint thread, uint time)
    {
        if (idObject != 0 || idChild != 0 || h == IntPtr.Zero) return;
        bool known = _windows.ContainsKey(h);
        switch (evt)
        {
            case Win32.EVENT_OBJECT_DESTROY:
                if (!known && !_tabOwner.ContainsKey(h)) return;
                break;
            case Win32.EVENT_OBJECT_HIDE or Win32.EVENT_OBJECT_CLOAKED or Win32.EVENT_SYSTEM_MOVESIZEEND:
                if (!known) return;
                break;
            case Win32.EVENT_OBJECT_SHOW or Win32.EVENT_OBJECT_NAMECHANGE or Win32.EVENT_OBJECT_UNCLOAKED:
                if (!known && ((long)Win32.GetWindowLongPtr(h, Win32.GWL_STYLE) & Win32.WS_CHILD) != 0)
                {
                    // Inside a window: only a new or renamed tab of File Explorer is interesting
                    if (evt == Win32.EVENT_OBJECT_UNCLOAKED || !_windows.TryGetValue(Win32.GetAncestor(h, Win32.GA_ROOT), out var root) || !root.IsExplorer) return;
                    _explorerChanged = true;
                    _refresh.Start();
                    return;
                }
                if (known && evt == Win32.EVENT_OBJECT_NAMECHANGE)
                {
                    // Some titles change many times a second, so they are read once in a while
                    _changed.Add(h);
                    _refresh.Start();
                    return;
                }
                break;
        }
        _queue.Enqueue((evt, h));
        if (_queued) return;
        _queued = true;
        _thread.Post(() => { _queued = false; Guarded(ProcessQueue); });
    }

    /// <summary>
    /// Calls into other programs let queued work run in the middle of the current work. This keeps the parts apart:
    /// what comes too early is done right after.
    /// </summary>
    private void Guarded(Action action)
    {
        if (_busy) { _thread.Dispatcher.BeginInvoke(DispatcherPriority.Background, () => Guarded(action)); return; }
        _busy = true;
        try { action(); }
        catch (Exception ex) { Log.Error("Watcher", ex); }
        finally { _busy = false; }
    }

    private void ProcessQueue()
    {
        while (_queue.TryDequeue(out var e))
        {
            var now = DateTime.UtcNow;
            _windows.TryGetValue(e.Window, out var w);
            switch (e.Event)
            {
                case Win32.EVENT_SYSTEM_FOREGROUND:
                    if (_windows.TryGetValue(_foreground, out var before)) { before.LastUsed = now; if (!before.Leaving) Measure(before); }
                    _foreground = e.Window;
                    if (w == null) w = Follow(e.Window, now, "opened");
                    if (w != null) { w.LastUsed = now; Update(w); }
                    break;
                case Win32.EVENT_OBJECT_SHOW or Win32.EVENT_OBJECT_UNCLOAKED or Win32.EVENT_OBJECT_NAMECHANGE:
                    if (w == null) Follow(e.Window, now, "opened");
                    break;
                case Win32.EVENT_SYSTEM_MOVESIZEEND:
                    if (w is { Leaving: false }) Measure(w);
                    break;
                case Win32.EVENT_OBJECT_DESTROY or Win32.EVENT_OBJECT_HIDE or Win32.EVENT_OBJECT_CLOAKED:
                    if (w != null) Leave(w, now);
                    else if (e.Event == Win32.EVENT_OBJECT_DESTROY && _tabOwner.Remove(e.Window, out var owner) && _windows.TryGetValue(owner, out var host)) LeaveTab(host, e.Window, now);
                    break;
            }
        }
    }

    private void Tick()
    {
        // All of them, not only the one in front: other programs, such as FancyZones, also move windows that are behind
        foreach (var known in _windows.Values)
            if (!known.Leaving) Measure(known);
        if (!_windows.TryGetValue(_foreground, out var w) || w.Leaving) return;
        w.LastUsed = DateTime.UtcNow;
        if (w.IsExplorer) RefreshExplorer();
    }

    private void Refresh()
    {
        _refresh.Stop();
        var changed = _changed.ToList();
        _changed.Clear();
        foreach (var h in changed)
            if (_windows.TryGetValue(h, out var w) && !w.Leaving) Update(w);
        if (_explorerChanged) RefreshExplorer();
    }

    // ---- While a window is alive ----

    private Tracked? Follow(IntPtr h, DateTime now, string why)
    {
        if (h == IntPtr.Zero || !Win32.IsWindow(h) || Win32.ProcessOf(h) == _ownProcess) return null;
        var facts = WindowReader.Facts(h);
        if (WindowFilter.WhyNot(facts) != null) return null;

        var w = new Tracked
        {
            Window = h, Process = Win32.ProcessOf(h), Class = facts.ClassName, Since = now, LastUsed = now,
            Program = WindowReader.Program(h, facts.ClassName),
            NoCloseButton = ((long)Win32.GetWindowLongPtr(h, Win32.GWL_STYLE) & Win32.WS_SYSMENU) == 0,
        };
        _windows[h] = w;
        Measure(w);
        Update(w);
        return w;
    }

    private static void Measure(Tracked w)
    {
        if (Win32.IsWindowVisible(w.Window) && Placement.Read(w.Window) is { } place) w.Place = place;
    }

    private void Update(Tracked w)
    {
        string title = Win32.Title(w.Window);
        if (title.Length > 0) w.Title = title;
        // The frame of a classic Store app learns whose it is only after it is shown
        if (w.Class == WindowReader.FrameClass && w.Program.AppId == null) w.Program = WindowReader.Program(w.Window, w.Class);
        if (w.IsExplorer) { _explorerChanged = true; _refresh.Start(); }
        if (w.IsOffice) { w.OfficeTries = 0; AskOffice(w); }
    }

    private void AskOffice(Tracked w) => _office.Post(() =>
    {
        var (answer, path) = OfficeSource.Read(w.Window);
        _thread.Post(() => Guarded(() => OfficeAnswered(w, answer, path)));
    });

    private void OfficeAnswered(Tracked w, OfficeSource.Answer answer, string? path)
    {
        if (answer == OfficeSource.Answer.Unknown)
        {
            // PowerPoint answers only some five seconds after its window appears
            if (w.Leaving || ++w.OfficeTries > OfficeTriesAtMost) return;
            var again = new DispatcherTimer(DispatcherPriority.Background, _thread.Dispatcher) { Interval = TimeSpan.FromSeconds(1) };
            again.Tick += (_, _) => { again.Stop(); if (_windows.ContainsValue(w) && !w.Leaving) AskOffice(w); };
            again.Start();
            return;
        }
        if (w.Leaving || w.Document == path) return;
        if (path != null) w.Document = path;
        else
        {
            // The document was closed, but its window stayed open and empty. If the window goes too, it is one item.
            _pending.AddTab(w.Window, new Leaving(w, ItemOf(w, DateTime.UtcNow, out var problem), problem, Part.Document, true, DateTime.UtcNow), DateTime.UtcNow);
            _settle.Start();
        }
    }

    private void RefreshExplorer()
    {
        _explorerChanged = false;
        if (_explorer == null || !_windows.Values.Any(w => w.IsExplorer)) return;
        var tabs = _explorer.Tabs().ToLookup(t => t.Window);
        bool empty = false;
        foreach (var w in _windows.Values.Where(w => w is { IsExplorer: true, Leaving: false }).ToList())
        {
            // While a tab is closing it is not clear yet whether the whole window follows
            if (w.Tabs.Any(t => !Win32.IsWindow(t.Handle))) continue;
            var now = tabs[w.Window].ToList();
            if (now.Count == 0) { empty = true; continue; }

            // Known tabs keep their order, new ones go to the end
            w.Tabs = [.. w.Tabs.Select(old => now.Find(t => t.Handle == old.Handle)).OfType<ExplorerTab>(), .. now.Where(t => w.Tabs.All(old => old.Handle != t.Handle))];
            foreach (var t in w.Tabs) _tabOwner[t.Handle] = w.Window;
            var active = Win32.FindWindowEx(w.Window, IntPtr.Zero, ExplorerSource.TabClass, null);
            w.ActiveTab = Math.Max(0, w.Tabs.FindIndex(t => t.Handle == active));
        }
        // A new window is on the screen a little before the shell knows its folder
        _emptyExplorerReads = empty ? _emptyExplorerReads + 1 : 0;
        if (empty && _emptyExplorerReads < 20) { _explorerChanged = true; _refresh.Start(); }
    }

    // ---- When it goes away ----

    private void Leave(Tracked w, DateTime now)
    {
        if (w.Leaving) return;
        w.Leaving = true;
        var item = ItemOf(w, now, out var problem);
        bool used = w.Window == _foreground || now - w.LastUsed < JustUsedTime;
        _pending.AddWindow(w.Window, new Leaving(w, item, problem, Part.Window, used, now), now);
        _settle.Start();
        if (used && item != null) Closing?.Invoke();
    }

    private void LeaveTab(Tracked host, IntPtr tab, DateTime now)
    {
        if (host.Leaving || host.Tabs.Find(t => t.Handle == tab) is not { } closed) return;
        var item = CanReopen(closed.Folder)
            ? new ClosedItem
            {
                Kind = ClosedKind.FolderTab, AppName = host.Program.Name, ExePath = host.Program.ExePath, Folders = [closed.Folder],
                Place = host.Place, OpenedAt = host.Since, ClosedAt = now, HostWindow = host.Window,
            }
            : null;
        _pending.AddTab(host.Window, new Leaving(host, item, item == null ? "a place without a folder" : null, Part.Tab, true, now), now);
        _settle.Start();
        if (item != null) Closing?.Invoke();
    }

    private void Settle(TimeSpan wait)
    {
        foreach (var x in _pending.TakeDue(DateTime.UtcNow, wait)) Decide(x);
        if (_pending.Count == 0) _settle.Stop();
    }

    private void Decide(Leaving x)
    {
        var w = x.Window;
        bool exists = Win32.IsWindow(w.Window) && Win32.ProcessOf(w.Window) == w.Process;

        if (x.Part == Part.Tab)
        {
            w.Tabs.RemoveAll(t => !Win32.IsWindow(t.Handle));
            _explorerChanged = true;
            _refresh.Start();
            if (!exists) return; // the window went as well and has its own entry
        }
        else if (x.Part == Part.Document)
        {
            if (!exists || w.Leaving) return;
            w.Document = null;
        }
        else
        {
            bool shown = exists && Win32.IsWindowVisible(w.Window) && (!Win32.IsCloaked(w.Window) || Win32.IsIconic(w.Window));
            if (shown) { w.Leaving = false; Update(w); return; } // it only blinked
        }

        bool otherDesktop = exists && x.Part == Part.Window && Win32.IsWindowVisible(w.Window)
            && _desktops?.IsWindowOnCurrentVirtualDesktop(w.Window, out bool here) == 0 && !here;
        var options = Options;
        string? reason = x.Problem ?? CloseRules.WhyNot(new CloseFacts
        {
            Lifetime = x.At - w.Since,
            OnlyHidden = exists && x.Part == Part.Window,
            JustUsed = x.JustUsed,
            MovedToOtherDesktop = otherDesktop,
            GaveWayToAnother = x.Part == Part.Window && !w.IsExplorer && _windows.Values.Any(o => o != w && !o.Leaving && SameProgram(o, w)
                && o.Since >= x.At.AddSeconds(-2) && Win32.IsWindow(o.Window)),
            NoCloseButton = w.NoCloseButton,
            WindowsIsShuttingDown = options.ShuttingDown || Win32.GetSystemMetrics(Win32.SM_SHUTTINGDOWN) != 0,
            Paused = options.Paused,
            Excluded = ProgramRules.Matches(options.Excluded, w.Program.ExePath) || ProgramRules.Matches(options.Excluded, w.Program.Name),
        });

        if (x.Part == Part.Window)
        {
            if (otherDesktop) w.Leaving = false;
            else Forget(w);
        }

        Noted?.Invoke(new WatchNote(x.At.ToLocalTime(), Describe(w, x), reason == null, reason ?? (exists && x.Part == Part.Window ? "hidden right after use" : "closed")));
        Log.Write($"{x.Part} of {ProgramRules.NameOf(w.Program.ExePath)} went away: {reason ?? "kept"}");
        if (reason == null && x.Item != null) Closed?.Invoke(x.Item);
    }

    private void Forget(Tracked w)
    {
        _windows.Remove(w.Window);
        foreach (var t in w.Tabs) _tabOwner.Remove(t.Handle);
    }

    // Store apps share one process for their frames, so there the app's own identity decides
    private static bool SameProgram(Tracked a, Tracked b) => a.Program.AppId != null || b.Program.AppId != null ? a.Program.AppId == b.Program.AppId :
        a.Process == b.Process || (a.Program.ExePath != null && string.Equals(a.Program.ExePath, b.Program.ExePath, StringComparison.OrdinalIgnoreCase));

    private static string Describe(Tracked w, Leaving x)
    {
        string? detail = x.Item switch
        {
            { Document: { } d } => Path.GetFileName(d),
            { Folders.Count: > 0 } i => string.Join(", ", i.Folders.Select(FolderNames.Short)),
            _ => null,
        };
        return detail == null ? w.Program.Name : $"{w.Program.Name}: {detail}";
    }

    // ---- What to remember ----

    private static bool CanReopen(string folder) => folder.StartsWith("::{", StringComparison.Ordinal) || Path.IsPathFullyQualified(folder);

    private ClosedItem? ItemOf(Tracked w, DateTime now, out string? problem)
    {
        problem = null;
        var p = w.Program;
        var item = new ClosedItem { AppName = p.Name, ExePath = p.ExePath, AppId = p.AppId, Place = w.Place, OpenedAt = w.Since, ClosedAt = now, AsAdministrator = p.AsAdministrator };

        if (w.Ignored) { problem = "opened by Unclose for a moment"; return null; }
        if (w.IsExplorer)
        {
            var folders = w.Tabs.Where(t => CanReopen(t.Folder)).ToList();
            if (folders.Count == 0) { problem = "a place without a folder"; return null; }
            int active = w.ActiveTab < w.Tabs.Count ? folders.IndexOf(w.Tabs[w.ActiveTab]) : 0;
            return item with { Kind = ClosedKind.FolderWindow, Folders = folders.Select(t => t.Folder).ToList(), ActiveFolder = Math.Max(0, active) };
        }

        if (ProgramRules.NameOf(p.ExePath).Equals("explorer", StringComparison.OrdinalIgnoreCase)) { problem = "part of Windows"; return null; }
        if (p.ExePath != null || p.AppId == null) problem = ProgramRules.WhyNotReopen(p.ExePath, _temp);
        if (problem != null) return null;

        if (ProgramRules.IsBrowser(p.ExePath))
        {
            string? profile = ProgramRules.ProfileArguments(p.Relaunch, p.CommandLine);
            // A web app installed from the browser is a program of its own
            bool webApp = profile?.Contains("--app-id=", StringComparison.OrdinalIgnoreCase) == true;
            return item with { Kind = webApp ? ClosedKind.Program : ClosedKind.Browser, AppName = (webApp ? p.RelaunchName : null) ?? p.Name, Arguments = profile };
        }

        string? document = w.IsOffice ? w.Document : CommandLine.FindDocument(p.CommandLine, w.Title)
            ?? (w.Document != null && CommandLine.TitleNames(w.Title, w.Document) ? w.Document : null);
        bool unknown = document == null && !w.IsOffice && CommandLine.StartedWithFile(p.CommandLine);
        var kind = document != null ? ClosedKind.Document : p.AppId != null ? ClosedKind.StoreApp : ClosedKind.Program;
        return item with { Kind = kind, Document = document, DocumentUnknown = unknown };
    }
}
