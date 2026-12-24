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

/// <summary>Opens closed things again and puts them where they were. Works on its own thread, one item at a time.</summary>
public sealed class Restorer : IDisposable
{
    private readonly StaThread _thread = new("Restorer");
    private readonly SemaphoreSlim _oneAtATime = new(1);
    private ExplorerSource? _explorer;
    private ExplorerSource Explorer => _explorer ??= new ExplorerSource();

    public void Dispose() => _thread.Dispose();

    public Task<RestoreResult> Restore(ClosedItem item) => _thread.Run(async () =>
    {
        await _oneAtATime.WaitAsync();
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
        finally { _oneAtATime.Release(); }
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
        if (own && item.Place != null && !Placement.IsAt(first.Window, item.Place)) Placement.Apply(first.Window, item.Place);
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
        string arguments = item.Document != null ? CommandLine.Quote(item.Document) : item.Arguments ?? "";
        if (item.AppId != null) Activate(item.AppId, arguments);
        else Explorer.Launch(item.ExePath!, arguments, Path.GetDirectoryName(item.ExePath) ?? "");

        // Either a new window, or one that was hidden and is shown again
        IntPtr window = await Wait(() => Windows(item).Cast<IntPtr?>().FirstOrDefault(h => !before.Contains(h!.Value)), 20000) ?? IntPtr.Zero;
        // Some programs open a file in a window that is already there
        if (window == IntPtr.Zero) return new RestoreResult(before.Count > 0 ? RestoreOutcome.Done : RestoreOutcome.Failed, before.FirstOrDefault());
        if (item.Place != null) await PutBack(window, item, before);
        return new RestoreResult(RestoreOutcome.Done, window);
    }

    /// <summary>Programs often place their window themselves shortly after showing it, so ours is applied until it holds.</summary>
    private static async Task PutBack(IntPtr window, ClosedItem item, HashSet<IntPtr> before)
    {
        int held = 0;
        for (int i = 0; i < 12 && held < 4; i++)
        {
            if (!Win32.IsWindow(window) || !Win32.IsWindowVisible(window))
            {
                // That was a splash screen; the real window follows
                window = await Wait(() => Windows(item).Cast<IntPtr?>().FirstOrDefault(h => !before.Contains(h!.Value)), 10000) ?? IntPtr.Zero;
                if (window == IntPtr.Zero) return;
            }
            // Someone who is already dragging the window knows better where it belongs
            if (Win32.IsKeyDown(1)) return;
            if (Placement.IsAt(window, item.Place!)) held++;
            else { held = 0; Placement.Apply(window, item.Place!); }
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

    private Task<RestoreResult> RestoreBrowser(ClosedItem item) => RestoreProgram(item);

    // ---- Tools ----

    private static void BringForward(IntPtr window)
    {
        if (Win32.IsIconic(window)) Win32.ShowWindow(window, Win32.SW_RESTORE);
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
