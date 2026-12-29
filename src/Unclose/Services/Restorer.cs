using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Unclose.Core;
using Unclose.Native;

namespace Unclose.Services;

public enum RestoreOutcome { Done, FileGone, ProgramGone, Failed }

/// <param name="Window">The window that came back, or zero when it never showed up.</param>
/// <param name="Missing">What could not be found any more.</param>
public sealed record RestoreResult(RestoreOutcome Outcome, IntPtr Window = default, string? Missing = null);

/// <summary>Opens closed things again and puts them where they were. Works on its own thread.</summary>
/// <param name="beforeKeys">Called before Ctrl+Shift+T is sent to a browser, so that our own shortcut does not catch it.</param>
/// <param name="ignore">Called with a window that is only opened for a moment and should not be remembered, and with false if it stays after all.</param>
public sealed class Restorer(Action beforeKeys, Action<IntPtr, bool> ignore) : IDisposable
{
    private readonly StaThread _thread = new("Restorer");
    // Things of the same program come back one after another, so that each finds its own window
    private readonly Dictionary<string, SemaphoreSlim> _turns = new(StringComparer.OrdinalIgnoreCase);
    private ExplorerSource? _explorer;
    private ExplorerSource Explorer => _explorer ??= new ExplorerSource();

    public void Dispose() => _thread.Dispose();

    public Task<RestoreResult> Restore(ClosedItem item) => _thread.Run(async () =>
    {
        string program = item.AppId ?? item.ExePath ?? "";
        if (!_turns.TryGetValue(program, out var turn)) _turns[program] = turn = new SemaphoreSlim(1);
        await turn.WaitAsync();
        var time = Stopwatch.StartNew();
        try
        {
            var result = item.Kind switch
            {
                ClosedKind.FolderTab => await RestoreTab(item),
                ClosedKind.FolderWindow => await RestoreFolders(item),
                ClosedKind.Browser => await RestoreBrowser(item),
                _ => await RestoreProgram(item),
            };
            Log.Write($"Reopened {item.Kind}: {result.Outcome}, window {(result.Window != IntPtr.Zero ? "found" : "not seen")}, {time.ElapsedMilliseconds} ms");
            return result;
        }
        catch (Exception ex)
        {
            Log.Error("Reopening " + item.Kind, ex);
            return new RestoreResult(RestoreOutcome.Failed);
        }
        finally { turn.Release(); }
    });

    // ---- Folders ----

    private static bool Exists(string folder) => folder.StartsWith("::{", StringComparison.Ordinal) || Directory.Exists(folder) || File.Exists(folder);
    private static bool SameFolder(string a, string b) => string.Equals(a.TrimEnd('\\'), b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

    private async Task<RestoreResult> RestoreTab(ClosedItem item)
    {
        string folder = item.Folders[0];
        if (!Exists(folder)) return new RestoreResult(RestoreOutcome.FileGone, Missing: FolderNames.Short(folder));

        var host = (IntPtr)item.HostWindow;
        if (host != IntPtr.Zero && Win32.IsWindow(host) && Win32.ClassName(host) == ExplorerSource.WindowClass && await AddTab(host, folder))
        {
            BringForward(host);
            return new RestoreResult(RestoreOutcome.Done, host);
        }
        return await RestoreFolders(item);
    }

    private async Task<RestoreResult> RestoreFolders(ClosedItem item)
    {
        var folders = item.Folders.Where(Exists).ToList();
        if (folders.Count == 0) return new RestoreResult(RestoreOutcome.FileGone, Missing: FolderNames.Short(item.Folders[0]));

        var before = Explorer.Tabs();
        var windowsBefore = before.Select(t => t.Window).ToHashSet();
        var tabsBefore = before.Select(t => t.Handle).ToHashSet();
        Explorer.Launch("explorer.exe", CommandLine.Quote(ExplorerSource.ShellPath(folders[0])), "");
        var first = await Wait(() => Explorer.Tabs().Find(t => t.Handle != IntPtr.Zero && !tabsBefore.Contains(t.Handle) && SameFolder(t.Folder, folders[0])), 10000);
        if (first == null) return new RestoreResult(RestoreOutcome.Failed);

        bool own = !windowsBefore.Contains(first.Window);
        // Windows can be set to open folders as tabs of a window that is already there. That window stays where it is.
        if (own && item.Place != null) Placement.Apply(first.Window, item.Place);

        foreach (var folder in folders.Skip(1))
            if (!await AddTab(first.Window, folder)) Explorer.Launch("explorer.exe", CommandLine.Quote(ExplorerSource.ShellPath(folder)), "");

        if (own && folders.Count == item.Folders.Count && item.ActiveFolder < folders.Count - 1) SelectTab(first.Window, item.ActiveFolder);
        BringForward(first.Window);
        // While Explorer opens a maximized window, it forgets for a moment how large the window is when restored, on a busy computer
        // even after the line above. The window is there, so nobody has to wait until that is over.
        if (own && item.Place != null) _ = PutBack(first.Window, item.Place);
        return new RestoreResult(RestoreOutcome.Done, first.Window);
    }

    // The two commands below are Explorer's own and undocumented. If one stops working, the folder opens in a new window.
    private const int NewTab = 0xA21B, SelectTabCommand = 0xA221;

    private async Task<bool> AddTab(IntPtr window, string folder)
    {
        var had = Explorer.Tabs().Where(t => t.Window == window).Select(t => t.Handle).ToHashSet();
        Win32.PostMessage(Win32.FindWindowEx(window, IntPtr.Zero, ExplorerSource.TabClass, null), Win32.WM_COMMAND, NewTab, IntPtr.Zero);
        var tab = await Wait(() => Explorer.Tabs().Find(t => t.Window == window && t.Handle != IntPtr.Zero && !had.Contains(t.Handle)), 3000);
        if (tab == null) return false;
        Explorer.Navigate(tab.Handle, folder);
        return await Wait(() => Explorer.Tabs().Find(t => t.Handle == tab.Handle && SameFolder(t.Folder, folder)), 4000) != null;
    }

    private static void SelectTab(IntPtr window, int index) =>
        Win32.PostMessage(Win32.FindWindowEx(window, IntPtr.Zero, ExplorerSource.TabClass, null), Win32.WM_COMMAND, SelectTabCommand, index + 1);

    // ---- Programs and documents ----

    private async Task<RestoreResult> RestoreProgram(ClosedItem item)
    {
        bool isFile = item.Document is { } d && !d.Contains("://");
        if (isFile && !File.Exists(item.Document)) return new RestoreResult(RestoreOutcome.FileGone, Missing: Path.GetFileName(item.Document));
        if (item.AppId == null && !File.Exists(item.ExePath)) return new RestoreResult(RestoreOutcome.ProgramGone, Missing: item.AppName);

        var before = Windows(item).ToHashSet();
        var terminals = Terminals(item).ToHashSet();
        var running = Processes(item).ToHashSet();
        string arguments = item.Document != null ? CommandLine.Quote(item.Document) : item.Arguments ?? "";
        if (item.AsAdministrator)
        {
            Explorer.Launch(item.AppId != null ? @"shell:AppsFolder\" + item.AppId : item.ExePath!, arguments, Path.GetDirectoryName(item.ExePath) ?? "", asAdministrator: true);
            if (!await Allowed(item, running)) return new RestoreResult(RestoreOutcome.Failed);
        }
        else if (item.AppId != null) Activate(item.AppId, arguments);
        else Explorer.Launch(item.ExePath!, arguments, Path.GetDirectoryName(item.ExePath) ?? "");

        // Either a new window, or one that was hidden and is shown again. Some programs open a file in a window that is already there.
        IntPtr window = await Wait(() => Windows(item).Cast<IntPtr?>().FirstOrDefault(h => !before.Contains(h!.Value) || ShowsDocument(h.Value, item))
            ?? Terminals(item).Cast<IntPtr?>().FirstOrDefault(h => !terminals.Contains(h!.Value)), before.Count + terminals.Count > 0 ? 8000 : 20000) ?? IntPtr.Zero;
        if (window == IntPtr.Zero && before.Count > 0) window = before.First();
        // Windows Terminal can be set to open everything as a tab of the window that is already there
        if (window == IntPtr.Zero && terminals.Count > 0 && Processes(item).Any(id => !running.Contains(id))) window = terminals.First();
        if (window == IntPtr.Zero) return new RestoreResult(RestoreOutcome.Failed);
        if (before.Contains(window) || terminals.Contains(window)) { BringForward(window); return new RestoreResult(RestoreOutcome.Done, window); }
        // Windows doesn't let a normal program move the windows of one that runs as administrator
        if (item.Place != null && (!item.AsAdministrator || Environment.IsPrivilegedProcess)) await PutBack(window, item.Place, () => NewWindow(item, before));
        return new RestoreResult(RestoreOutcome.Done, window);
    }

    /// <summary>
    /// Windows asks before it starts a program as administrator, and people may take their time to answer.
    /// Nobody tells us about a no. The program just doesn't start.
    /// </summary>
    private static async Task<bool> Allowed(ClosedItem item, HashSet<int> running)
    {
        var (all, quiet) = (Stopwatch.StartNew(), Stopwatch.StartNew());
        while (quiet.ElapsedMilliseconds < 4000 && all.ElapsedMilliseconds < 180000)
        {
            if (Processes(item).Any(id => !running.Contains(id))) return true;
            if (Process.GetProcessesByName("consent").Length > 0) quiet.Restart();
            await Task.Delay(100);
        }
        Log.Write("It was not allowed to run as administrator");
        return false;
    }

    private static List<int> Processes(ClosedItem item) => item.ExePath == null ? [] : [.. Process.GetProcessesByName(ProgramRules.NameOf(item.ExePath)).Select(p => p.Id)];

    /// <summary>Programs with only text, like cmd, have no window of their own. Since Windows 11 it is one of Windows Terminal.</summary>
    private static List<IntPtr> Terminals(ClosedItem item)
    {
        var list = new List<IntPtr>();
        if (item.AppId != null || item.ExePath == null || !Win32.IsConsoleProgram(item.ExePath)) return list;
        Win32.EnumWindows((h, _) => { if (Win32.IsWindowVisible(h) && Win32.ClassName(h) == "CASCADIA_HOSTING_WINDOW_CLASS") list.Add(h); return true; }, IntPtr.Zero);
        return list;
    }

    private static bool ShowsDocument(IntPtr window, ClosedItem item) => item.Document != null && CommandLine.TitleNames(Win32.Title(window), item.Document);

    private static async Task<IntPtr> NewWindow(ClosedItem item, HashSet<IntPtr> before) =>
        await Wait(() => Windows(item).Cast<IntPtr?>().FirstOrDefault(h => !before.Contains(h!.Value)), 10000) ?? IntPtr.Zero;

    /// <summary>Programs often place their window themselves shortly after showing it, so ours is applied until it holds.</summary>
    /// <param name="next">Finds the window that follows a splash screen. Without it, only this window counts, and only while it is in front.</param>
    private static async Task PutBack(IntPtr window, WindowPlace place, Func<Task<IntPtr>>? next = null)
    {
        var (tries, enough) = next == null ? (24, 12) : (12, 4); // when nobody waits, it can take longer
        int held = 0, applied = 0;
        for (int i = 0; i < tries && held < enough; i++)
        {
            if (!Win32.IsWindow(window) || !Win32.IsWindowVisible(window))
            {
                // That was a splash screen; the real window follows
                window = next == null ? IntPtr.Zero : await next();
                if (window == IntPtr.Zero) return;
            }
            // Someone who is already dragging the window knows better where it belongs
            if (Win32.IsKeyDown(1)) return;
            if (next == null && Win32.GetForegroundWindow() is var front && front != IntPtr.Zero && front != window) return;
            // Half a second later only that smaller size can still be wrong. Any other change is somebody at work.
            if (next == null && i >= 4 && !(place.Maximized && Placement.Read(window) is { Maximized: true })) return;
            if (Placement.IsAt(window, place)) held++;
            // Some programs insist on a size of their own. While the window is maximized nobody sees that, so it isn't worth a fight.
            else if (++applied > 3 && place.Maximized && Placement.Read(window) is { Maximized: true }) return;
            else { held = 0; Placement.Apply(window, place); }
            await Task.Delay(120);
        }
    }

    /// <summary>Real windows of the program an item belongs to.</summary>
    private static List<IntPtr> Windows(ClosedItem item)
    {
        var list = new List<IntPtr>();
        Win32.EnumWindows((h, _) =>
        {
            var facts = WindowReader.Facts(h);
            if (WindowFilter.WhyNot(facts) != null) return true;
            var program = WindowReader.Program(h, facts.ClassName, withName: false);
            if (item.AppId != null ? item.AppId == program.AppId : string.Equals(item.ExePath, program.ExePath, StringComparison.OrdinalIgnoreCase)) list.Add(h);
            return true;
        }, IntPtr.Zero);
        return list;
    }

    private static void Activate(string appId, string arguments)
    {
        var manager = (IApplicationActivationManager)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("45BA127D-10A8-46EA-8AB7-56EA9078943C"))!)!;
        try { Marshal.ThrowExceptionForHR(manager.ActivateApplication(appId, arguments, 0, out _)); }
        finally { Marshal.ReleaseComObject(manager); }
    }

    // ---- Browsers ----

    /// <summary>
    /// The page of the stand-in, see below. It leaves as soon as another window or page comes to the front. A page that closes itself
    /// is not put on the browser's own list of closed windows, while a window that is closed from outside is.
    /// </summary>
    private const string StandInTitle = "Unclose: one moment", StandIn = "data:text/html,<title>" + StandInTitle + "</title><meta name=color-scheme content='light dark'>"
        + "<body style='font:16px Segoe UI,sans-serif;display:grid;place-items:center;height:90vh'>One moment..."
        + "<script>resizeTo(420,220);onblur=close;document.onvisibilitychange=()=>close();setTimeout(close,15000)</script>";

    // "Show as tab" of Chromium, which moves the page of a small window into a normal one. The number is Chromium's own and undocumented.
    // If it stops working, the page stays in the small window.
    private const int ShowAsTab = 34029;

    /// <summary>
    /// A browser knows best what was in its window, so it is asked to bring it back itself, with its own Ctrl+Shift+T.
    /// When it has no window left to press that in, it gets a small one for a moment, the stand-in.
    /// </summary>
    /// <remarks>
    /// The switch "--restore-last-session" looks simpler, but it brings back only the window that was closed last, and leaves it on
    /// the browser's list of closed windows. The next Ctrl+Shift+T then opens the same window again instead of the one before it.
    /// </remarks>
    private async Task<RestoreResult> RestoreBrowser(ClosedItem item)
    {
        if (!File.Exists(item.ExePath)) return new RestoreResult(RestoreOutcome.ProgramGone, Missing: item.AppName);
        string arguments = item.Arguments ?? "", data = ProgramRules.DataFolder("x " + arguments);
        // Only windows that share the data folder. Keys must never reach a browser that has nothing to do with this one.
        List<IntPtr> Mine() => Windows(item).Where(h => ProgramRules.DataFolder(WindowReader.Program(h, "", withName: false).CommandLine) is var d
            && string.Equals(d, data, StringComparison.OrdinalIgnoreCase)).ToList();
        var before = Mine(); // topmost first

        if (before.Count == 0 && ProgramRules.IsChromium(item.ExePath))
        {
            Explorer.Launch(item.ExePath!, $"{arguments} {CommandLine.Quote("--app=" + StandIn)}".Trim(), "");
            var standIn = await Wait(() => Mine().Cast<IntPtr?>().FirstOrDefault(h => Win32.Title(h!.Value) == StandInTitle), 15000) ?? IntPtr.Zero;
            if (standIn != IntPtr.Zero)
            {
                ignore(standIn, true);
                // A browser that has only just started doesn't know its own list yet, and then the keys do nothing
                for (int i = 0; i < 3 && Win32.IsWindow(standIn); i++)
                {
                    await Task.Delay(500);
                    await AskBrowser(standIn);
                    IntPtr? Another() => Mine().Cast<IntPtr?>().FirstOrDefault(h => h != standIn);
                    // What was closed last can be a single tab, and that one opens in the window it was asked from: the stand-in
                    bool Landed() => Win32.IsWindow(standIn) && Win32.Title(standIn) is { Length: > 0 } title && title != StandInTitle;
                    var asked = await Wait(() => Another() ?? (Landed() ? standIn : null), 2500);
                    if (asked == null) continue;
                    if (i > 0) Log.Write($"The browser had to be asked {i + 1} times");
                    if (asked == standIn)
                    {
                        Win32.PostMessage(standIn, Win32.WM_SYSCOMMAND, ShowAsTab, IntPtr.Zero);
                        asked = await Wait(Another, 3000);
                        Log.Write(asked != null ? "A tab came back, and moved into a window of its own" : "A tab came back, and stayed in the small window");
                        if (asked == null) ignore(standIn, false);
                    }
                    return new RestoreResult(RestoreOutcome.Done, asked ?? standIn);
                }
            }
            // It has nothing on its list, for example because it forgets everything when it closes. So at least the browser comes back.
        }

        if (before.Count == 0)
        {
            bool restores = ProgramRules.IsChromium(item.ExePath) && !IsRunning(item.ExePath!, data);
            Explorer.Launch(item.ExePath!, (arguments + (restores ? " --restore-last-session" : "")).Trim(), "");
            var opened = await Wait(() => Mine().Cast<IntPtr?>().FirstOrDefault(h => Win32.Title(h!.Value) != StandInTitle), 20000) ?? IntPtr.Zero;
            if (opened == IntPtr.Zero) return new RestoreResult(RestoreOutcome.Failed);
            if (!restores) { await Task.Delay(700); await AskBrowser(opened); }
            else if (item.Place != null) await PutBack(opened, item.Place, () => NewWindow(item, []));
            return new RestoreResult(RestoreOutcome.Done, opened);
        }

        var target = before.Find(h => { var p = WindowReader.Program(h, "", withName: false); return ProgramRules.ProfileArguments(p.Relaunch, p.CommandLine) == item.Arguments; });
        if (target == IntPtr.Zero) target = before[0];
        await AskBrowser(target);
        var back = await Wait(() => Mine().Cast<IntPtr?>().FirstOrDefault(h => !before.Contains(h!.Value)), 4000);
        return new RestoreResult(RestoreOutcome.Done, back ?? target);
    }

    private static bool IsRunning(string exe, string data)
    {
        foreach (var process in Process.GetProcessesByName(ProgramRules.NameOf(exe)))
            using (process)
                if (string.Equals(ProgramRules.DataFolder(WindowReader.CommandLineOf((uint)process.Id)), data, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    private async Task AskBrowser(IntPtr window)
    {
        BringForward(window);
        await Wait(() => Win32.GetForegroundWindow() == window ? "" : null, 1500);
        // The keys of our own shortcut may still be down, and Ctrl+Alt+Shift+T means nothing
        await Wait(() => new[] { Win32.VK_CONTROL, Win32.VK_SHIFT, Win32.VK_MENU, Win32.VK_LWIN, Win32.VK_RWIN, 'T' }.Any(Win32.IsKeyDown) ? null : "", 3000);
        if (Win32.GetForegroundWindow() != window) // never type into something else
        {
            Log.Write("The browser did not come to the front, so it was not asked");
            return;
        }
        beforeKeys();
        Win32.PressKeys(Win32.VK_CONTROL, Win32.VK_SHIFT, 'T');
    }

    // ---- Tools ----

    private static void BringForward(IntPtr window)
    {
        if (Win32.IsIconic(window)) Win32.ShowWindow(window, Win32.SW_RESTORE);
        if (Win32.SetForegroundWindow(window) && Win32.GetForegroundWindow() == window) return;
        // Only the program that got the last key or click may choose which window is in front. Since the shortcut was pressed, that has
        // often become another one, for example the program that was started. A movement of the mouse by nothing counts as well.
        Win32.NudgeMouse();
        Win32.SetForegroundWindow(window);
    }

    private static async Task<T?> Wait<T>(Func<T?> find, int ms)
    {
        var time = Stopwatch.StartNew();
        while (true)
        {
            if (find() is { } found) return found;
            if (time.ElapsedMilliseconds > ms) return default;
            await Task.Delay(40);
        }
    }
}
