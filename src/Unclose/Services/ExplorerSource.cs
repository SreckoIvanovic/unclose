using System.Runtime.InteropServices;
using Unclose.Native;

namespace Unclose.Services;

public sealed record ExplorerTab(IntPtr Window, IntPtr Handle, string Folder);

/// <summary>Talks to File Explorer. Use one instance per thread, and only on a thread with a message loop.</summary>
public sealed class ExplorerSource
{
    public const string WindowClass = "CabinetWClass", TabClass = "ShellTabWindowClass";

    private readonly dynamic _shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!)!;

    /// <summary>Every open tab. The shell lists tabs of one window as separate windows with the same handle.</summary>
    public List<ExplorerTab> Tabs() => Each((window, tab, item) => new ExplorerTab(window, tab, FolderOf(item)));

    /// <summary>Sends an open tab to another folder.</summary>
    public bool Navigate(IntPtr tab, string folder) =>
        Each<object>((_, handle, item) =>
        {
            if (handle != tab) return null;
            item.Navigate2(ShellPath(folder));
            return item;
        }).Count > 0;

    /// <summary>Starts a program the way a double click in Explorer does, as Explorer's child and not ours.</summary>
    /// <remarks>A program started directly by a Store app would share that app's private copy of AppData.</remarks>
    public void Launch(string file, string arguments, string folder, bool asAdministrator = false)
    {
        // Only the program that got the last key or click may bring a window to the front. Without passing that on, the new window, or the
        // question from Windows, opens behind the others. A browser even believes that nobody can see such a window and ignores its keys.
        Win32.NudgeMouse();
        Win32.AllowSetForegroundWindow(Win32.ASFW_ANY);
        object empty = 0, empty2 = 0;
        dynamic desktop = _shell.Windows().FindWindowSW(ref empty, ref empty2, 8, out int _, 1); // SWC_DESKTOP, SWFO_NEEDDISPATCH
        desktop.Document.Application.ShellExecute(file, arguments, folder, asAdministrator ? "runas" : "open", Win32.SW_SHOWNORMAL);
    }

    /// <summary>"::{...}" is how the shell names This PC, Home and the like; opening one needs the "shell:" prefix.</summary>
    public static string ShellPath(string folder) => folder.StartsWith("::{", StringComparison.Ordinal) ? "shell:" + folder : folder;

    private List<T> Each<T>(Func<IntPtr, IntPtr, dynamic, T?> read) where T : class
    {
        var list = new List<T>();
        dynamic windows = _shell.Windows();
        int count = windows.Count;
        for (int i = 0; i < count; i++)
        {
            object? item = null;
            try
            {
                item = windows.Item(i);
                if (item == null) continue;
                IntPtr window = (IntPtr)Convert.ToInt64(((dynamic)item).HWND);
                if (read(window, TabHandle(item), item) is T result) list.Add(result);
            }
            catch (Exception ex) when (ex is COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or InvalidCastException)
            {
                // The window closed while it was being read
            }
        }
        return list;
    }

    private static IntPtr TabHandle(object item)
    {
        var browser = typeof(IShellBrowserCom).GUID;
        return item is IServiceProviderCom services && services.QueryService(ref browser, ref browser, out var o) == 0
            && o is IShellBrowserCom b && b.GetWindow(out var tab) == 0 ? tab : IntPtr.Zero;
    }

    private static string FolderOf(dynamic item)
    {
        try { return (string)item.Document.Folder.Self.Path ?? ""; }
        catch (Exception ex) when (ex is COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { return ""; }
    }
}
