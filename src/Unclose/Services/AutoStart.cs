using Microsoft.Win32;
using Unclose.Native;
using Windows.ApplicationModel;

namespace Unclose.Services;

/// <summary>
/// Start with Windows. Windows itself keeps this setting (it can be changed in Task Manager too), so it is always asked
/// and never remembered here. The Store package has to go another way than a program that was simply copied.
/// </summary>
internal static class AutoStart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", Name = "Unclose";
    private const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private const string TaskId = "UncloseStartup"; // must match the TaskId in store/AppxManifest.xml

    public static async Task<bool> IsOnAsync()
    {
        try
        {
            if (Win32.IsPackaged()) return (await StartupTask.GetAsync(TaskId)).State is StartupTaskState.Enabled or StartupTaskState.EnabledByPolicy;
            return Read(Registry.CurrentUser, Environment.ProcessPath);
        }
        catch (Exception ex) { Log.Error("Start with Windows", ex); return false; }
    }

    /// <returns>Whether it is on afterwards: Windows can refuse if it was switched off in Task Manager.</returns>
    public static async Task<bool> SetAsync(bool on)
    {
        try
        {
            if (!Win32.IsPackaged()) Write(Registry.CurrentUser, Environment.ProcessPath, on);
            else if (await StartupTask.GetAsync(TaskId) is var task && on) await task.RequestEnableAsync();
            else task.Disable();
        }
        catch (Exception ex) { Log.Error("Start with Windows", ex); }
        bool now = await IsOnAsync();
        Log.Write($"Start with Windows: {(now ? "on" : "off")}");
        return now;
    }

    /// <param name="user">HKEY_CURRENT_USER, or something that stands in for it in a test.</param>
    internal static bool Read(RegistryKey user, string? program)
    {
        using var run = user.OpenSubKey(RunKey);
        using var approved = user.OpenSubKey(ApprovedKey);
        return IsOn(run?.GetValue(Name) as string, approved?.GetValue(Name) as byte[], program);
    }

    internal static void Write(RegistryKey user, string? program, bool on)
    {
        using var run = user.CreateSubKey(RunKey);
        if (on) run.SetValue(Name, $"\"{program}\""); else run.DeleteValue(Name, false);
        using var approved = user.OpenSubKey(ApprovedKey, writable: true);
        approved?.DeleteValue(Name, false);
    }

    /// <param name="approved">Task Manager's own list: an odd first byte means switched off there.</param>
    internal static bool IsOn(string? command, byte[]? approved, string? program) =>
        command != null && program != null && command.Trim('"').Equals(program, StringComparison.OrdinalIgnoreCase)
        && (approved is not { Length: > 0 } || (approved[0] & 1) == 0);
}
