using Microsoft.Win32;
using Unclose.Native;

namespace Unclose.Services;

/// <summary>Starting with Windows: the Run key, or the startup task of the package in the Store build.</summary>
public static class AutoStart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", Name = "Unclose";
    private const string StartupTaskId = "UncloseStartup"; // must match the TaskId in store/AppxManifest.xml

    public static async void Apply(bool enabled)
    {
        try
        {
            if (Win32.IsPackaged())
            {
                var task = await Windows.ApplicationModel.StartupTask.GetAsync(StartupTaskId);
                if (enabled) Log.Write("Startup task: " + await task.RequestEnableAsync());
                else task.Disable();
                return;
            }
            using var key = Registry.CurrentUser.CreateSubKey(RunKey, true);
            if (enabled) key.SetValue(Name, $"\"{Environment.ProcessPath}\"");
            else key.DeleteValue(Name, false);
        }
        catch (Exception ex) { Log.Error("Start with Windows", ex); }
    }
}
