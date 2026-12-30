using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Unclose.Core;
using Unclose.Native;

namespace Unclose.Services;

/// <summary>What is known about the program a window belongs to.</summary>
/// <param name="AppId">Identity in the Start menu, for packaged (Store) apps only.</param>
/// <param name="Relaunch">The command a window gives Windows for starting it again, e.g. a web app installed from a browser.</param>
/// <param name="RelaunchName">The name that goes with that command.</param>
/// <param name="AsAdministrator">Somebody allowed it more rights than programs usually get.</param>
public sealed record ProgramInfo(string Name, string? ExePath, string? CommandLine, string? AppId, string? Relaunch, string? RelaunchName, bool AsAdministrator);

/// <summary>Reads windows of other programs, from the outside and without special rights.</summary>
public static class WindowReader
{
    public const string FrameClass = "ApplicationFrameWindow";

    public static WindowFacts Facts(IntPtr h)
    {
        long style = Win32.GetWindowLongPtr(h, Win32.GWL_STYLE), ex = Win32.GetWindowLongPtr(h, Win32.GWL_EXSTYLE);
        Win32.GetWindowRect(h, out var r);
        bool measurable = !Win32.IsIconic(h); // a minimized window reports a tiny size
        var owner = Win32.GetWindow(h, Win32.GW_OWNER);
        return new WindowFacts(Win32.ClassName(h), Win32.Title(h).Length > 0, owner != IntPtr.Zero,
            Win32.IsWindowVisible(h), Win32.IsCloaked(h), (ex & Win32.WS_EX_TOOLWINDOW) != 0, (ex & Win32.WS_EX_NOACTIVATE) != 0,
            (ex & Win32.WS_EX_APPWINDOW) != 0, (style & Win32.WS_CHILD) != 0,
            measurable ? r.Right - r.Left : 1000, measurable ? r.Bottom - r.Top : 1000, owner != IntPtr.Zero && Win32.IsWindowVisible(owner));
    }

    public static ProgramInfo Program(IntPtr hwnd, string className, bool withName = true)
    {
        uint pid = Win32.ProcessOf(hwnd);
        string? exe = null, line = null, appId = null;
        bool admin = false;
        var process = Win32.OpenProcess(Win32.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (process != IntPtr.Zero)
        {
            try
            {
                var sb = new StringBuilder(2048);
                int n = sb.Capacity;
                if (Win32.QueryFullProcessImageName(process, 0, sb, ref n)) exe = ProgramRules.StarterOf(sb.ToString(), File.Exists);
                line = CommandLineOf(process);
                appId = AppIdOf(process);
                admin = IsAsAdministrator(process);
            }
            finally { Win32.CloseHandle(process); }
        }

        var (windowId, relaunch, relaunchName) = Relaunch(hwnd);
        if (className == FrameClass)
        {
            // Classic Store apps live in a frame that belongs to another process
            exe = line = null;
            appId = windowId;
        }
        string name = !withName ? "" : className == ExplorerSource.WindowClass ? "File Explorer" : (appId != null ? AppName(appId) : null) ?? FileName(exe);
        return new ProgramInfo(name, exe, line, appId, relaunch, relaunchName, admin);
    }

    /// <summary>False as well where everything runs with the same rights, because then there is nothing to ask for.</summary>
    private static bool IsAsAdministrator(IntPtr process)
    {
        if (!Win32.OpenProcessToken(process, Win32.TOKEN_QUERY, out var token)) return false;
        try { return Win32.GetTokenInformation(token, Win32.TokenElevationType, out int type, sizeof(int), out _) && type == Win32.TokenElevationTypeFull; }
        finally { Win32.CloseHandle(token); }
    }

    public static string? CommandLineOf(uint pid)
    {
        var process = Win32.OpenProcess(Win32.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (process == IntPtr.Zero) return null;
        try { return CommandLineOf(process); }
        finally { Win32.CloseHandle(process); }
    }

    private static string? CommandLineOf(IntPtr process)
    {
        int size = 4096;
        for (int attempt = 0; attempt < 3; attempt++)
        {
            var buffer = Marshal.AllocHGlobal(size);
            try
            {
                int status = Win32.NtQueryInformationProcess(process, Win32.ProcessCommandLineInformation, buffer, size, out int need);
                if (status == 0) return Marshal.PtrToStringUni(Marshal.ReadIntPtr(buffer, IntPtr.Size), (ushort)Marshal.ReadInt16(buffer) / 2);
                if (need <= size) return null;
                size = need;
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }
        return null;
    }

    private static string? AppIdOf(IntPtr process)
    {
        int n = 0;
        if (Win32.GetApplicationUserModelId(process, ref n, null) != 122 || n <= 0) return null; // ERROR_INSUFFICIENT_BUFFER
        var sb = new StringBuilder(n);
        return Win32.GetApplicationUserModelId(process, ref n, sb) == 0 ? sb.ToString() : null;
    }

    private static (string? Id, string? Command, string? Name) Relaunch(IntPtr hwnd)
    {
        var iid = typeof(IPropertyStore).GUID;
        if (Win32.SHGetPropertyStoreForWindow(hwnd, ref iid, out var o) != 0 || o is not IPropertyStore store) return default;
        try
        {
            const string appUserModel = "9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3";
            return (Text(store, new PROPERTYKEY(appUserModel, 5)), Text(store, new PROPERTYKEY(appUserModel, 2)), Text(store, new PROPERTYKEY(appUserModel, 4)));
        }
        finally { Marshal.ReleaseComObject(o); }

        static string? Text(IPropertyStore s, PROPERTYKEY key)
        {
            if (s.GetValue(ref key, out var v) != 0) return null;
            string? text = v.Text;
            Win32.PropVariantClear(ref v);
            return string.IsNullOrEmpty(text) ? null : text;
        }
    }

    private static string FileName(string? exe)
    {
        if (exe == null) return "";
        try
        {
            var info = FileVersionInfo.GetVersionInfo(exe);
            // "Word" reads better than "Microsoft Word", which is how Office describes itself
            string? s = info.FileDescription?.Trim();
            if (s is { Length: > 0 and <= 60 }) return s.StartsWith("Microsoft ", StringComparison.Ordinal) && s.Length > 12 ? s["Microsoft ".Length..] : s;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }
        return Path.GetFileNameWithoutExtension(exe);
    }

    public static string? AppName(string appId)
    {
        var iid = typeof(IShellItem).GUID;
        if (Win32.SHCreateItemFromParsingName(@"shell:AppsFolder\" + appId, IntPtr.Zero, ref iid, out var o) != 0 || o is not IShellItem item) return null;
        try { return item.GetDisplayName(0, out var name) == 0 && !string.IsNullOrWhiteSpace(name) ? name : null; }
        finally { Marshal.ReleaseComObject(o); }
    }
}
