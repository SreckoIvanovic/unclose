/// <summary>Windows of this test program itself, each behaving the way some kind of real program does.</summary>
static class SampleWindow
{
    public static void Run(string mode)
    {
        Application.EnableVisualStyles();
        switch (mode)
        {
            case "normal": Application.Run(Make("Unclose sample")); break;
            case "splash":
                // A short welcome picture, then the real window
                var splash = Make("Unclose sample is starting");
                var main = Make("Unclose sample");
                After(splash, 3000, () => { main.Show(); splash.Close(); });
                splash.Show();
                main.FormClosed += (_, _) => Application.ExitThread();
                Application.Run();
                break;
            case "blink":
                var blink = Make("Unclose sample blink");
                After(blink, 700, blink.Close);
                Application.Run(blink);
                break;
            case "dialog":
                var owner = Make("Unclose sample");
                var dialog = Make("Unclose sample question");
                owner.Shown += (_, _) => { After(dialog, 2500, dialog.Close); dialog.Show(owner); };
                Application.Run(owner);
                break;
            case "tray":
                // Closing only hides the window, the program goes on next to the clock
                var tray = Make("Unclose sample tray");
                tray.FormClosing += (_, e) => { e.Cancel = true; tray.Hide(); };
                Application.Run(tray);
                break;
            case "files":
                // A program with files of its own. See tools/try-package.ps1.
                File.WriteAllText(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Unclose sample.txt"), "");
                Application.Run(Make("Unclose sample files"));
                break;
            case "self-hiding":
                // Hides although nobody touched it
                var shy = Make("Unclose sample shy");
                After(shy, 8000, shy.Hide);
                Application.Run(shy);
                break;
        }
    }

    private static Form Make(string title) => new() { Text = title, StartPosition = FormStartPosition.Manual, Location = new Point(500, 300), Size = new Size(560, 360) };

    private static void After(Form form, int ms, Action action)
    {
        var t = new System.Windows.Forms.Timer { Interval = ms };
        t.Tick += (_, _) => { t.Stop(); action(); };
        form.Shown += (_, _) => t.Start();
    }
}
