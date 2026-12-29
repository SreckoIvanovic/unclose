using Microsoft.Win32;
using Unclose.Services;

namespace Unclose.Tests;

public class AutoStartTests
{
    private const string Program = @"C:\Apps\Unclose.exe";

    [Fact]
    public void Windows_keeps_the_answer()
    {
        string path = @"Software\Unclose.Tests-" + Guid.NewGuid().ToString("n");
        using var user = Registry.CurrentUser.CreateSubKey(path);
        try
        {
            Assert.False(AutoStart.Read(user, Program));
            AutoStart.Write(user, Program, true);
            Assert.True(AutoStart.Read(user, Program));
            Assert.False(AutoStart.Read(user, @"D:\Another copy\Unclose.exe"));

            // Switched off in Task Manager, and then on again here
            using (var approved = user.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run")) approved.SetValue("Unclose", new byte[] { 3, 0, 0, 0 });
            Assert.False(AutoStart.Read(user, Program));
            AutoStart.Write(user, Program, true);
            Assert.True(AutoStart.Read(user, Program));

            AutoStart.Write(user, Program, false);
            Assert.False(AutoStart.Read(user, Program));
        }
        finally { Registry.CurrentUser.DeleteSubKeyTree(path); }
    }
}
