// Tests the real app on the real desktop. Opens and closes only its own windows, but do not touch the computer meanwhile.
//
//   dotnet run -c Release --project tests/Unclose.LiveTests -- [folders] [programs] [store] [word] [excel] [powerpoint]
//
// The app runs with its own data folder, so the settings and the list of the person at the computer stay out of it.
using System.Diagnostics;
using System.Text.Json;
using System.Windows.Automation;
using Unclose.Core;
using Unclose.Native;
using Unclose.Services;

static class Program
{
    private static readonly string Work = Path.Combine(AppContext.BaseDirectory, "work"), Data = Path.Combine(Work, "data");
    // Set UNCLOSE_EXE to test another build, such as the published one
    private static readonly string Exe = Environment.GetEnvironmentVariable("UNCLOSE_EXE") ?? Path.Combine(AppContext.BaseDirectory, "Unclose.exe");
    private static readonly ExplorerSource Explorer = new();
    private static int _failed;

    [STAThread]
    static int Main(string[] args)
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2); // measure in the same pixels as the app
        // A copy with this name is a program like any other, see tools/try-package.ps1
        if (Path.GetFileNameWithoutExtension(Environment.ProcessPath) == "Unclose sample") { SampleWindow.Run("files"); return 0; }
        if (args is ["window", var mode]) { SampleWindow.Run(mode); return 0; }
        if (args is ["documents", var program, .. var files]) { MakeDocuments(program, files); return 0; }
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        var run = RunAll(args.Length == 0 ? ["folders", "programs"] : args);
        while (!run.IsCompleted) { Application.DoEvents(); Thread.Sleep(5); }
        run.GetAwaiter().GetResult();
        Console.WriteLine(_failed == 0 ? "ALL GOOD" : $"{_failed} FAILED");
        return _failed;
    }

    private static Process _app = null!;

    static async Task StartApp(params string[] args)
    {
        _app = Process.Start(Exe, ["--data-dir", Data, .. args])!;
        await Task.Delay(2500);
    }

    static async Task RestartApp(Settings settings)
    {
        _app.Kill();
        await _app.WaitForExitAsync();
        JsonFile.Write(Path.Combine(Data, "settings.json"), settings);
        await StartApp();
    }

    static async Task RunAll(string[] what)
    {
        if (Process.GetProcessesByName("Unclose").Length > 0) { Console.WriteLine("Unclose is already running, quit it first"); _failed++; return; }
        if (Directory.Exists(Data)) Directory.Delete(Data, true);
        Directory.CreateDirectory(Data);
        foreach (var f in new[] { "Alpha", "Beta", "Gamma" }) Directory.CreateDirectory(Path.Combine(Work, f));
        bool screens = what is ["screens"];
        JsonFile.Write(Path.Combine(Data, "settings.json"), new Settings { Welcomed = !screens });

        await StartApp(screens ? ["--settings"] : []);
        try
        {
            foreach (var name in what)
            {
                await Settled();
                Console.WriteLine($"== {name}");
                await (name switch
                {
                    "folders" => Folders(),
                    "folders-back" => FoldersBack(3),
                    "folders-back-10" => FoldersBack(10),
                    "programs-back" => ProgramsBack(),
                    "programs" => Programs(),
                    "store" => Store(),
                    "special" => SpecialFolders(),
                    "notepad" => Notepad(),
                    "maximized" => Maximized(),
                    "shutdown" => Shutdown(),
                    "word-document" => WordDocument(),
                    "menu" => Menu(),
                    "shortcut" => ChangeShortcut(),
                    "settings" => SettingsStay(),
                    "forget" => ForgetEverything(),
                    "rules" => Rules(),
                    "handover" => Handover(),
                    "desktops" => Desktops(),
                    "store-back" => StoreBack(),
                    "two-store" => TwoStoreApps(),
                    "administrator" => Administrator(),
                    "console" => ConsoleProgram(),
                    "browser" => Browser("chrome", @"Google\Chrome\Application\chrome.exe"),
                    "brave" => Browser("brave", @"BraveSoftware\Brave-Browser\Application\brave.exe"),
                    "edge" => Browser("msedge", @"Microsoft\Edge\Application\msedge.exe"),
                    "firefox" => Firefox(),
                    "screens" => Screens(),
                    "looks" => Looks(),
                    "together" => Together(),
                    "start" => StartWithWindows(),
                    "popular" => Popular(),
                    "taskbar" => Taskbar(),
                    "word" => Office("Word.Application", "WINWORD", ".docx", "OpusApp"),
                    "excel" => Office("Excel.Application", "EXCEL", ".xlsx", "XLMAIN"),
                    "powerpoint" => Office("PowerPoint.Application", "POWERPNT", ".pptx", "PPTFrameClass"),
                    _ => throw new ArgumentException("Unknown test: " + name),
                });
            }
            await Idle(_app);
        }
        finally
        {
            if (!_app.HasExited) _app.Kill();
            Console.WriteLine("== log"); Console.WriteLine(File.ReadAllText(Path.Combine(Data, "log.txt")));
        }
    }

    /// <summary>Until everything that the last test closed is on the list.</summary>
    static async Task Settled()
    {
        int count = Count();
        for (int quiet = 0; quiet < 8; quiet++) { await Task.Delay(100); if (Count() != count) (count, quiet) = (Count(), 0); }
    }

    /// <summary>What the whole screen shows, to find out what went wrong. Only on the computers that GitHub tests on: nobody's windows are there.</summary>
    static void Look(string name)
    {
        if (!OnGitHub) return;
        var all = Screen.PrimaryScreen!.Bounds;
        using var picture = new Bitmap(all.Width, all.Height);
        using (var g = Graphics.FromImage(picture)) g.CopyFromScreen(all.Location, Point.Empty, all.Size);
        picture.Save(Path.Combine(Directory.CreateDirectory(Path.Combine(Work, "screens")).FullName, name + ".png"));
    }

    // ---- Tests ----

    /// <summary>File Explorer has tabs since Windows 11 22H2.</summary>
    static readonly bool OnGitHub = Environment.GetEnvironmentVariable("CI") != null;
    static readonly bool HasTabs = Environment.OSVersion.Version.Build >= 22621;

    static async Task Folders()
    {
        if (!HasTabs) { await FoldersWithoutTabs(); return; }
        var w = await OpenFolder("Alpha");
        await AddTab(w, "Beta"); await AddTab(w, "Gamma");
        await Task.Delay(1500);
        var before = Count();
        CloseActiveTab(w); // Gamma, the last one added
        Check("a closed tab is on the list", await Until(() => Last() is { Kind: ClosedKind.FolderTab } i && Is(i.Folders[0], "Gamma")), Show(Last()));
        await Task.Delay(500);
        CloseWindow(w);
        Check("a closed window is one item with its tabs", await Until(() => Last() is { Kind: ClosedKind.FolderWindow, Folders.Count: 2 } i && Is(i.Folders[0], "Alpha") && Is(i.Folders[1], "Beta")), Show(Last()));
        await Task.Delay(700);
        Check("and nothing else", Count() == before + 2, $"{Count() - before} new items");

        var first = await OpenFolder("Alpha");
        await Task.Delay(1600);
        var second = await OpenFolder("Beta");
        CloseWindow(first);
        Check("a folder closed right after another one opened is on the list", await Until(() => Count() == before + 3 && Last() is { Folders: [var f, ..] } && Is(f, "Alpha")), Show(Last()));
        CloseWindow(second);
        await Until(() => Count() == before + 4);
    }

    /// <summary>Windows 10: every folder has a window of its own, and tabs from a list that was made elsewhere become windows.</summary>
    static async Task FoldersWithoutTabs()
    {
        Console.WriteLine("   this File Explorer has no tabs");
        var w = await OpenFolder("Alpha");
        Win32.SetWindowPos(w, 0, 200, 100, 700, 500, Win32.SWP_NOZORDER);
        await Task.Delay(2000);
        var place = Placement.Read(w);
        int before = Count();
        CloseWindow(w);
        Check("a closed folder is on the list", await Until(() => Count() == before + 1 && Last() is { Kind: ClosedKind.FolderWindow, Folders.Count: 1 } i && Is(i.Folders[0], "Alpha")), Show(Last()));
        Press();
        var old = w;
        Check("and comes back", await Until(() => (w = Explorer.Tabs().Find(t => Is(t.Folder, "Alpha"))?.Window ?? 0) != 0 && w != old, 10000));
        Check("to the same place", await Until(() => Placement.Read(w) == place, 3000), $"{Placement.Read(w)?.Bounds} instead of {place?.Bounds}");
        await Task.Delay(1700);
        CloseWindow(w);
        await Task.Delay(1500);

        _app.Kill();
        await _app.WaitForExitAsync();
        JsonFile.Write(Path.Combine(Data, "closed.json"), new List<ClosedItem> { new() { Kind = ClosedKind.FolderWindow, Folders = [Path.Combine(Work, "Beta"), Path.Combine(Work, "Gamma")], ClosedAt = DateTime.UtcNow } });
        await StartApp();
        Press();
        Check("two tabs become two windows", await Until(() => Explorer.Tabs().Count(t => Is(t.Folder, "Beta") || Is(t.Folder, "Gamma")) == 2, 15000));
        await Task.Delay(1700);
        foreach (var t in Explorer.Tabs().Where(t => Is(t.Folder, "Beta") || Is(t.Folder, "Gamma"))) CloseWindow(t.Window);
        await Task.Delay(1500);
    }

    static async Task FoldersBack(int times)
    {
        if (!HasTabs) { Console.WriteLine("   skipped: this File Explorer has no tabs"); return; }
        var w = await OpenFolder("Alpha");
        await AddTab(w, "Beta"); await AddTab(w, "Gamma");
        Win32.SetWindowPos(w, 0, 300, 120, 900, 560, Win32.SWP_NOZORDER);
        await Task.Delay(1500);
        int tabs = 0, windows = 0, places = 0;
        var time = new List<long>();
        for (int i = 0; i < times; i++)
        {
            int before = Count();
            CloseActiveTab(w);
            await Task.Delay(120); // quicker than people are
            Press();
            if (await Until(() => FoldersIn(w) == "Alpha,Beta,Gamma")) tabs++;
            await Task.Delay(600);

            var place = Placement.Read(w);
            before = Count();
            CloseWindow(w);
            await Until(() => Count() == before + 1);
            var s = Stopwatch.StartNew();
            Press();
            var old = w;
            if (await Until(() => (w = Explorer.Tabs().Find(t => Is(t.Folder, "Alpha"))?.Window ?? 0) != 0 && w != old && FoldersIn(w) == "Alpha,Beta,Gamma", 10000)) windows++;
            time.Add(s.ElapsedMilliseconds);
            if (await Until(() => Placement.Read(w) == place, 2000)) places++;
            await Task.Delay(700);
        }
        Check("the tab came back to its window", tabs == times, $"{tabs} of {times}");
        Check("the window came back with all tabs", windows == times, $"{windows} of {times}, {time.Average():0} ms on average");
        Check("and to the same place", places == times, $"{places} of {times}");
        CloseWindow(w);
    }

    static async Task ProgramsBack()
    {
        var w = await OpenProgram("charmap.exe", "charmap");
        Win32.SetWindowPos(w, 0, 420, 160, 0, 0, Win32.SWP_NOZORDER | Win32.SWP_NOSIZE);
        await Task.Delay(2500);
        var place = Placement.Read(w);
        int before = Count();
        CloseWindow(w);
        await Until(() => Count() == before + 1);
        Press();
        var old = w;
        Check("a program comes back", await Until(() => (w = WindowOf("charmap")) != 0 && w != old, 8000));
        Check("to the same place", await Until(() => Placement.Read(w) == place, 3000), $"{Placement.Read(w)?.Bounds} instead of {place?.Bounds}");

        await Task.Delay(1500);
        CloseWindow(w);
        await Until(() => WindowOf("charmap") == 0);
    }

    static async Task Programs()
    {
        int before = Count();
        var w = await OpenSample("normal", "Unclose sample");
        await Task.Delay(2000);
        CloseWindow(w);
        Check("a closed program is on the list", await Until(() => Count() == before + 1 && Last() is { Kind: ClosedKind.Program }), Show(Last()));

        before = Count();
        await OpenSample("normal", "Unclose sample");
        await Task.Delay(2000);
        KillSamples();
        Check("a program that crashed is on the list", await Until(() => Count() == before + 1));

        before = Count();
        await OpenSample("blink", "Unclose sample blink");
        await Task.Delay(2500);
        Check("a window that blinked is not", Count() == before);

        w = await OpenSample("splash", "Unclose sample", 8000);
        await Task.Delay(1800);
        Check("a splash screen is not", Count() == before);
        CloseWindow(w);
        Check("but the window after it is", await Until(() => Count() == before + 1));

        before = Count();
        w = await OpenSample("dialog", "Unclose sample");
        await Task.Delay(4500);
        Check("a dialog is not", Count() == before, $"{Count() - before} new items");
        CloseWindow(w);
        await Until(() => Count() == before + 1);

        before = Count();
        w = await OpenSample("tray", "Unclose sample tray");
        await Task.Delay(2000);
        CloseWindow(w);
        Check("a program that closed to the tray is on the list", await Until(() => Count() == before + 1));
        Win32.PostMessage(w, 0x0012, 0, 0);
        KillSamples();

        before = Count();
        w = await OpenSample("self-hiding", "Unclose sample shy");
        await Task.Delay(1000);
        var other = await OpenSample("normal", "Unclose sample");
        await Task.Delay(9000);
        Check("a window that hid by itself is not", Count() == before);
        CloseWindow(other);
        await Until(() => Count() == before + 1);
        KillSamples();
    }

    /// <summary>A program that hides next to the clock, closed from its menu on the taskbar while another window is in front. With the real mouse.</summary>
    static async Task Taskbar()
    {
        var home = Cursor.Position;
        var front = await OpenProgram("charmap.exe", "charmap");
        var w = await OpenSample("tray", "Unclose sample tray");
        Win32.SetForegroundWindow(front);
        await Task.Delay(3000);
        int before = Count();
        var close = await CloseOnTaskbar();
        Check("its menu on the taskbar has Close window", close != null);
        if (close is { } at)
        {
            await Glide(at);
            mouse_event(2, 0, 0, 0, 0); mouse_event(4, 0, 0, 0, 0);
            bool hidden = await Until(() => !Win32.IsWindowVisible(w));
            Check("it is on the list", hidden && await Until(() => Count() == before + 1, 3000), $"hidden: {hidden}");
        }
        KillSamples();
        await Glide(home);
        CloseWindow(front);
        await Until(() => WindowOf("charmap") == 0);
    }

    /// <summary>Moves the mouse like a hand does. A jump doesn't always count as pointing at something.</summary>
    static async Task Glide(Point to)
    {
        var from = Cursor.Position;
        for (int i = 1; i <= 12; i++)
        {
            Cursor.Position = new Point(from.X + (to.X - from.X) * i / 12, from.Y + (to.Y - from.Y) * i / 12);
            mouse_event(1, i % 2 == 0 ? 1 : -1, 0, 0, 0);
            await Task.Delay(15);
        }
        await Task.Delay(300);
    }

    static async Task<Point?> CloseOnTaskbar()
    {
        static Point Middle(AutomationElement e) { var r = e.Current.BoundingRectangle; return new((int)(r.Left + r.Width / 2), (int)(r.Top + r.Height / 2)); }
        // Named after the window or after the program, depending on whether the taskbar combines its buttons
        var button = AutomationElement.FromHandle(FindWindow(h => Win32.ClassName(h) == "Shell_TrayWnd")).FindAll(TreeScope.Descendants, Condition.TrueCondition)
            .Cast<AutomationElement>().FirstOrDefault(b => b.Current.Name.StartsWith("Unclose sample tray") || b.Current.Name.StartsWith("Unclose.LiveTests"));
        if (button == null) return null;
        var at = Middle(button);
        await Glide(at);
        mouse_event(8, 0, 0, 0, 0); mouse_event(16, 0, 0, 0, 0);
        AutomationElement? close = null;
        await Until(() =>
        {
            var menu = Win32.GetAncestor(WindowFromPoint(new Win32.POINT { X = at.X, Y = at.Y - 100 }), 2);
            if (Win32.ClassName(menu) != "Windows.UI.Core.CoreWindow") return false;
            close = AutomationElement.FromHandle(menu).FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, "Close window"));
            return close != null;
        }, 5000);
        await Task.Delay(500); // it slides in
        return close == null ? null : Middle(close);
    }

    static async Task Store()
    {
        if (Process.GetProcessesByName("CalculatorApp").Length > 0) { Console.WriteLine("   skipped: Calculator is already open"); return; }
        int before = Count();
        Explorer.Launch("explorer.exe", @"shell:AppsFolder\Microsoft.WindowsCalculator_8wekyb3d8bbwe!App", Work);
        IntPtr w = 0;
        await Until(() => (w = FindWindow(h => Win32.ClassName(h) == WindowReader.FrameClass && !Win32.IsCloaked(h)
            && WindowReader.Program(h, WindowReader.FrameClass).AppId?.Contains("WindowsCalculator") == true)) != 0, 12000);
        Check("Calculator opened", w != 0);
        if (w == 0) return;
        await Task.Delay(3000);
        CloseWindow(w);
        Check("a closed Store app is on the list", await Until(() => Count() == before + 1 && Last() is { Kind: ClosedKind.StoreApp, AppId: { } }), Show(Last()));
    }

    static async Task Office(string progId, string exe, string ext, string cls)
    {
        if (Process.GetProcessesByName(exe).Length > 0) { Console.WriteLine($"   skipped: {exe} is already open"); return; }
        string one = Path.Combine(Work, "One" + ext), two = Path.Combine(Work, "Two" + ext);
        // In a process of its own, so that nothing here holds on to Office
        using (var maker = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, ["documents", progId, one, two]) { UseShellExecute = false })!) await maker.WaitForExitAsync();
        if (!await Until(() => Process.GetProcessesByName(exe).Length == 0, 15000)) { Check("documents were prepared", false); return; }

        IntPtr Find(string doc) => FindWindow(h => Win32.ClassName(h) == cls && Win32.Title(h).Contains(Path.GetFileNameWithoutExtension(doc)));
        foreach (var doc in new[] { one, two })
        {
            Explorer.Launch(doc, "", Work);
            await Until(() => Find(doc) != 0, 30000);
        }
        await Task.Delay(exe == "POWERPNT" ? 7000 : 2000); // PowerPoint needs a while before it can be asked anything
        foreach (var doc in new[] { two, one })
        {
            CloseWindow(Find(doc));
            Check($"remembers {Path.GetFileName(doc)}", await Until(() => string.Equals(Last()?.Document, doc, StringComparison.OrdinalIgnoreCase)), Show(Last()));
        }
        // Both come back, the last one closed first
        foreach (var doc in new[] { one, two })
        {
            await Task.Delay(300);
            var time = Stopwatch.StartNew();
            Press();
            Check($"{Path.GetFileName(doc)} comes back", await Until(() => Find(doc) != 0, 25000), $"{time.ElapsedMilliseconds} ms");
        }
        await Task.Delay(exe == "POWERPNT" ? 6000 : 2500);
        foreach (var doc in new[] { two, one }) { CloseWindow(Find(doc)); await Until(() => Find(doc) == 0); }
        var s = Stopwatch.StartNew();
        Check("quits, nothing of ours keeps it alive", await Until(() => Process.GetProcessesByName(exe).Length == 0, 15000), $"{s.ElapsedMilliseconds} ms");
    }

    static bool LogHas(string text)
    {
        using var log = new StreamReader(new FileStream(Path.Combine(Data, "log.txt"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
        return log.ReadToEnd().Contains(text);
    }

    static async Task Maximized()
    {
        var w = await OpenFolder("Alpha");
        Win32.ShowWindow(w, Win32.SW_RESTORE);
        await Task.Delay(500);
        Win32.SetWindowPos(w, 0, 200, 100, 800, 500, Win32.SWP_NOZORDER);
        await Task.Delay(500);
        Win32.ShowWindow(w, Win32.SW_SHOWMAXIMIZED);
        await Task.Delay(1500);
        var place = Placement.Read(w);
        Check("the size before it was maximized is known", place is { Maximized: true, Bounds: { Width: 800, Height: 500 } }, $"{place?.Bounds.Width}x{place?.Bounds.Height}");
        IntPtr back = 0;
        int before;
        for (int time = 1; time <= 3; time++) // Explorer places its window itself as well, sometimes a little later
        {
            before = Count();
            CloseWindow(w);
            await Until(() => Count() == before + 1);
            await Task.Delay(200);
            Press();
            await Until(() => (back = Explorer.Tabs().Find(t => Is(t.Folder, "Alpha"))?.Window ?? 0) != 0 && back != w, 8000);
            Check($"a maximized window comes back maximized, time {time}", await Until(() => Placement.Read(back) is { Maximized: true }, 3000));
            await Task.Delay(1500); // until Unclose is done with it
            Win32.ShowWindow(back, Win32.SW_RESTORE);
            Check("and is as big as before when restored", await Until(() => Placement.Read(back) is { Maximized: false } p && p.Bounds == place!.Bounds, 3000), Placement.Read(back) is { } now && place is { } then ? $"off by {now.Bounds.Left - then.Bounds.Left}, {now.Bounds.Top - then.Bounds.Top}, {now.Bounds.Right - then.Bounds.Right}, {now.Bounds.Bottom - then.Bounds.Bottom}, maximized {now.Maximized}" : "");
            await Task.Delay(1200);
            if (time == 3) break;
            Win32.ShowWindow(back, Win32.SW_SHOWMAXIMIZED);
            await Task.Delay(1500);
            w = back;
        }

        // Closed while minimized: comes back open, not as a button on the taskbar
        Win32.ShowWindow(back, 6);
        await Task.Delay(700);
        before = Count();
        CloseWindow(back);
        await Until(() => Count() == before + 1);
        await Task.Delay(200);
        Press();
        await Until(() => (w = Explorer.Tabs().Find(t => Is(t.Folder, "Alpha"))?.Window ?? 0) != 0 && w != back, 8000);
        Check("a minimized window comes back open", await Until(() => !Win32.IsIconic(w) && Placement.Read(w)?.Bounds == place!.Bounds, 3000));
        // Whoever moves it now has the last word
        await Task.Delay(700);
        Win32.SetWindowPos(w, 0, 260, 140, 700, 450, Win32.SWP_NOZORDER);
        await Task.Delay(1500);
        Check("and stays where somebody puts it a moment later", Placement.Read(w)?.Bounds is { Left: 260, Top: 140, Width: 700, Height: 450 }, $"{Placement.Read(w)?.Bounds}");
        CloseWindow(w);
        await Task.Delay(700);
    }

    static async Task Shutdown()
    {
        var messages = Win32.FindWindowEx(0, 0, null, "Unclose messages");
        var w = await OpenFolder("Alpha");
        await Task.Delay(1800);
        int before = Count();
        Win32.PostMessage(messages, 0x0011, 0, 0); // Windows asks whether it may shut down
        await Task.Delay(200);
        CloseWindow(w);
        Check("what closes during a shutdown is not on the list", await Until(() => LogHas("Windows is shutting down")) && Count() == before);
        Win32.PostMessage(messages, 0x0016, 0, 0); // the shutdown was cancelled
        w = await OpenFolder("Beta");
        await Task.Delay(1800);
        CloseWindow(w);
        Check("after a cancelled shutdown everything goes on", await Until(() => Count() == before + 1));
    }

    /// <summary>Ctrl+W in Word closes the document and leaves an empty window.</summary>
    static async Task WordDocument()
    {
        if (Process.GetProcessesByName("WINWORD").Length > 0) { Console.WriteLine("   skipped: Word is already open"); return; }
        string file = Path.Combine(Work, "One.docx");
        using (var maker = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, ["documents", "Word.Application", file]) { UseShellExecute = false })!) await maker.WaitForExitAsync();
        await Until(() => Process.GetProcessesByName("WINWORD").Length == 0, 15000);
        IntPtr Word() => FindWindow(h => Win32.ClassName(h) == "OpusApp");
        Explorer.Launch(file, "", Work);
        await Until(() => Word() is var h && h != 0 && Win32.Title(h).Contains("One"), 30000);
        await Task.Delay(3000);
        int before = Count();
        Win32.SetForegroundWindow(Word());
        await Task.Delay(500);
        if (Win32.GetForegroundWindow() != Word()) { Check("Word came to the front", false); return; }
        Win32.PressKeys(Win32.VK_CONTROL, 'W');
        Check("a document closed inside Word is on the list", await Until(() => Count() == before + 1 && string.Equals(Last()?.Document, file, StringComparison.OrdinalIgnoreCase)) && Word() != 0, Show(Last()));
        await Task.Delay(500);
        Press();
        Check("and comes back", await Until(() => Win32.Title(Word()).Contains("One"), 10000));
        await Task.Delay(2500);
        for (int i = 0; i < 3 && Word() != 0; i++) { CloseWindow(Word()); await Task.Delay(1500); }
        Check("Word is closed", Word() == 0);
    }

    private static readonly Color Plain = Color.FromArgb(70, 20, 90); // like no theme, and so dark that the shadow of a window hardly shows

    /// <summary>Covers the whole screen, so that pictures show only our own windows.</summary>
    static Form Backdrop()
    {
        var form = new Form { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, Bounds = Screen.PrimaryScreen!.Bounds, BackColor = Plain, TopMost = true, ShowInTaskbar = false, Text = "Backdrop" };
        form.Show();
        return form;
    }

    /// <summary>In front of the backdrop, which is in front of everything else.</summary>
    static void ToFront(IntPtr window, bool stay = true) => Win32.SetWindowPos(window, stay ? -1 : -2, 0, 0, 0, 0, Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);

    static bool IsOurs(IntPtr window) => Win32.ProcessOf(window) is var p && (p == _app.Id || p == Environment.ProcessId);

    /// <summary>
    /// Saves nothing unless all four corners show the backdrop: the screen of the person at the computer is none of our business.
    /// A picture of nothing but the backdrop is a failure too.
    /// </summary>
    static bool SavePicture(Rectangle area, string name)
    {
        area.Intersect(Screen.PrimaryScreen!.Bounds);
        using var picture = new Bitmap(area.Width, area.Height);
        using (var g = Graphics.FromImage(picture)) g.CopyFromScreen(area.Location, Point.Empty, area.Size);
        bool Backdrop(int x, int y) => picture.GetPixel(x, y) is var c && Math.Abs(c.R - Plain.R) + Math.Abs(c.G - Plain.G) + Math.Abs(c.B - Plain.B) < 60;
        // With a contrast theme, Windows draws a border all around, up to the corners
        if (OnGitHub && SystemInformation.HighContrast) { }
        else if (!Backdrop(1, 1) || !Backdrop(area.Width - 2, 1) || !Backdrop(1, area.Height - 2) || !Backdrop(area.Width - 2, area.Height - 2))
            return false;
        int seen = 0, looked = 0;
        for (int x = 0; x < area.Width; x += 5) for (int y = 0; y < area.Height; y += 5) { looked++; if (!Backdrop(x, y)) seen++; }
        if (seen < looked / 5) return false;
        picture.Save(Path.Combine(Directory.CreateDirectory(Path.Combine(Work, "screens")).FullName, name + ".png"));
        return true;
    }

    static async Task<IntPtr> OpenMenu()
    {
        IntPtr tray = 0;
        Win32.EnumWindows((h, _) => { if (Win32.ProcessOf(h) != _app.Id || !Win32.ClassName(h).StartsWith("WindowsForms10.Window.0")) return true; tray = h; return false; }, 0);
        Cursor.Position = new Point(700, 500);
        Win32.PostMessage(tray, 0x800, 0, 0x205); // what Windows sends for a right click on the icon
        await Task.Delay(900);
        return FindWindow(h => Win32.ProcessOf(h) == _app.Id && Win32.ClassName(h).StartsWith("HwndWrapper") && ((long)Win32.GetWindowLongPtr(h, Win32.GWL_EXSTYLE) & Win32.WS_EX_TOPMOST) != 0);
    }

    static async Task Menu()
    {
        var menu = await OpenMenu();
        Check("the menu opens", menu != 0);
        Win32.GetWindowRect(menu, out var r);
        // Only the menu itself, without the round corners, behind which other windows show
        using var picture = new Bitmap(r.Right - r.Left - 16, r.Bottom - r.Top - 16);
        using (var g = Graphics.FromImage(picture)) g.CopyFromScreen(r.Left + 8, r.Top + 8, 0, 0, picture.Size);
        picture.Save(Path.Combine(Directory.CreateDirectory(Path.Combine(Work, "screens")).FullName, "menu.png"));
        if (IsOurs(Win32.GetForegroundWindow())) Win32.PressKeys(0x1B);
    }

    /// <summary>A button, switch or box of a window, by the name a screen reader says.</summary>
    static T Part<T>(IntPtr window, string name, AutomationPattern pattern) where T : BasePattern =>
        (T)AutomationElement.FromHandle(window).FindFirst(TreeScope.Descendants, new AndCondition(
            new PropertyCondition(AutomationElement.NameProperty, name), new PropertyCondition(AutomationElement.IsEnabledProperty, true),
            new PropertyCondition(AutomationElement.IsControlElementProperty, true), new NotCondition(new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text))))
        .GetCurrentPattern(pattern);

    static async Task SettingsStay()
    {
        string closed = Path.Combine(Data, "closed.json");
        const string card = "Show a card when something comes back", keep = "Remember after a restart", never = "Programs that never go on the list";
        async Task<IntPtr> Open()
        {
            _app.Kill();
            await _app.WaitForExitAsync();
            await StartApp("--settings");
            return FindWindow(h => Win32.Title(h) == "Unclose settings");
        }
        Settings Saved() => Settings.Load(Path.Combine(Data, "settings.json"));

        var w = await Open();
        Part<TogglePattern>(w, card, TogglePattern.Pattern).Toggle();
        Part<SelectionItemPattern>(w, "50", SelectionItemPattern.Pattern).Select();
        Part<ValuePattern>(w, never, ValuePattern.Pattern).SetValue("charmap");
        Check("changes are saved at once", await Until(() => Saved() is { ShowCard: false, Remember: 50, Excluded: ["charmap"] }, 2000));

        int before = Count();
        var program = await OpenProgram("charmap.exe", "charmap");
        await Task.Delay(2000);
        CloseWindow(program);
        Check("and count at once", await Until(() => LogHas("excluded program")) && Count() == before);

        w = await Open();
        Check("and are still there after a restart", Part<TogglePattern>(w, card, TogglePattern.Pattern).Current.ToggleState == ToggleState.Off
            && Part<SelectionItemPattern>(w, "50", SelectionItemPattern.Pattern).Current.IsSelected
            && Part<ValuePattern>(w, never, ValuePattern.Pattern).Current.Value.Trim() == "charmap");

        var folder = await OpenFolder("Alpha");
        await Task.Delay(2000);
        CloseWindow(folder);
        bool written = await Until(() => File.Exists(closed));
        Part<TogglePattern>(w, keep, TogglePattern.Pattern).Toggle();
        Check("without remembering after a restart the file goes at once", written && await Until(() => !File.Exists(closed), 2000) && !Saved().KeepAfterRestart);
        CloseWindow(w);
    }

    static async Task ForgetEverything()
    {
        await RestartApp(new Settings { Welcomed = true });
        string closed = Path.Combine(Data, "closed.json");
        var folder = await OpenFolder("Alpha");
        await Task.Delay(2000);
        CloseWindow(folder);
        bool written = await Until(() => File.Exists(closed) && Last() is { Kind: ClosedKind.FolderWindow });
        Part<InvokePattern>(await OpenMenu(), "Forget everything", InvokePattern.Pattern).Invoke();
        Check("\"Forget everything\" deletes the file", written && await Until(() => !File.Exists(closed), 2000));
        if (!Press()) return;
        await Task.Delay(3000);
        Check("and nothing comes back", !LogHas("Reopened") && !Explorer.Tabs().Any(t => Is(t.Folder, "Alpha")));
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern void mouse_event(uint flags, int x, int y, uint data, IntPtr extra);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Win32.POINT at);

    static async Task ChangeShortcut()
    {
        await RestartApp(new Settings { Welcomed = true });
        _app.Kill();
        await StartApp("--settings");
        IntPtr w = FindWindow(h => Win32.Title(h) == "Unclose settings");
        async Task Type(params int[] keys)
        {
            ToFront(w);
            await Task.Delay(200);
            var box = AutomationElement.FromHandle(w).FindFirst(TreeScope.Descendants, new AndCondition(
                new PropertyCondition(AutomationElement.NameProperty, "Shortcut"), new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit))).Current.BoundingRectangle;
            Cursor.Position = new Point((int)(box.Left + box.Width / 2), (int)(box.Top + box.Height / 2));
            // Never click into a window that isn't ours
            IntPtr there = Win32.GetAncestor(WindowFromPoint(new Win32.POINT { X = Cursor.Position.X, Y = Cursor.Position.Y }), 2);
            if (there != w) { Check("nothing covers the settings", false, $"not clicked, {Who(there)} is there"); return; }
            mouse_event(2, 0, 0, 0, 0); mouse_event(4, 0, 0, 0, 0);
            await Task.Delay(400);
            if (Win32.GetForegroundWindow() != w) { Check("the settings are in front", false, "instead: " + InFront()); return; }
            Win32.PressKeys(keys);
            await Task.Delay(500);
        }
        string Saved() => Settings.Load(Path.Combine(Data, "settings.json")).Shortcut;
        await Type(Win32.VK_CONTROL, Win32.VK_MENU, 'U');
        Check("a new shortcut works at once", Saved() == "Ctrl+Alt+U" && !IsHeld(), Saved());
        Win32.RegisterHotKey(0, 98, Win32.MOD_CONTROL | Win32.MOD_ALT, 'Y');
        await Type(Win32.VK_CONTROL, Win32.VK_MENU, 'Y');
        Win32.UnregisterHotKey(0, 98);
        Check("one that is taken is refused", Saved() == "Ctrl+Alt+U", Saved());
        await Type(Win32.VK_CONTROL, Win32.VK_SHIFT, 'T');
        Check("and back to the usual one", Saved() == "Ctrl+Shift+T", Saved());
        CloseWindow(w);
        await Until(() => FindWindow(h => Win32.Title(h) == "Unclose settings") == 0);
        Process.Start(Exe, ["--data-dir", Data]);
        Check("starting it twice shows the settings of the first", await Until(() => FindWindow(h => Win32.Title(h) == "Unclose settings") is var h && h != 0 && Win32.ProcessOf(h) == _app.Id));
        CloseWindow(FindWindow(h => Win32.Title(h) == "Unclose settings"));
    }

    /// <summary>A program that says in its title which file it shows, and a file that is deleted meanwhile.</summary>
    static async Task Notepad()
    {
        if (Process.GetProcessesByName("Notepad").Length > 0) { Console.WriteLine("   skipped: Notepad is already open"); return; }
        string file = Path.Combine(Work, "Unclose note.txt");
        File.WriteAllText(file, "A test of Unclose.");
        IntPtr Find() => FindWindow(h => Win32.Title(h).Contains("Unclose note"));
        Explorer.Launch("notepad.exe", CommandLine.Quote(file), Work);
        await Until(() => Find() != 0, 10000);
        await Task.Delay(2200);
        int before = Count();
        CloseWindow(Find());
        Check("Notepad remembers its file", await Until(() => Count() == before + 1 && string.Equals(Last()?.Document, file, StringComparison.OrdinalIgnoreCase)), Show(Last()));
        await Task.Delay(500);
        Press();
        Check("and comes back with it", await Until(() => Find() != 0, 10000));
        await Task.Delay(2500);
        before = Count();
        CloseWindow(Find());
        await Until(() => Count() == before + 1);
        File.Delete(file);
        await Task.Delay(500);
        Press();
        Check("a deleted file is reported, not opened", await Until(() => LogHas("FileGone")) && Find() == 0);
    }

    static async Task Rules()
    {
        // The list survives a restart
        var w = await OpenFolder("Alpha");
        await Task.Delay(1800);
        CloseWindow(w);
        await Until(() => Last()?.Folders.Count == 1);
        await RestartApp(new Settings { Welcomed = true, Excluded = ["charmap"] });
        Check("the list survives a restart", Last() is { Kind: ClosedKind.FolderWindow });

        // An excluded program
        var map = await OpenProgram("charmap.exe", "charmap");
        await Task.Delay(1800);
        CloseWindow(map);
        Check("an excluded program is not on the list", await Until(() => LogHas("excluded program")) && Last() is { Kind: ClosedKind.FolderWindow });
        await Task.Delay(300);
        Press();
        Check("so the folder closed before it comes back", await Until(() => Explorer.Tabs().Any(t => Is(t.Folder, "Alpha")), 8000));
        await Task.Delay(1800);
        CloseWindow(Explorer.Tabs().First(t => Is(t.Folder, "Alpha")).Window);
        await Until(() => Last() != null);

        // Not remembered after a restart, and a program that keeps the shortcut
        await Handover();
    }

    static async Task Handover()
    {
        await RestartApp(new Settings { Welcomed = true, KeepAfterRestart = false, OwnShortcut = ["charmap"] });
        Check("without \"remember after a restart\" the file is gone", !File.Exists(Path.Combine(Data, "closed.json")));
        var map = await OpenProgram("charmap.exe", "charmap");
        // The one that Explorer starts comes to the front by itself, but not while somebody types somewhere else
        AutomationElement.FromHandle(map).SetFocus();
        await Task.Delay(1000);
        bool front = Win32.GetForegroundWindow() == map;
        bool left = front && !IsHeld();
        var late = Stopwatch.StartNew();
        if (front && !left) await Until(() => !IsHeld(), 10000);
        Check("the shortcut is left to a program with its own", left, left ? null : front ? $"{(IsHeld() ? "still held" : "held")} after another {late.ElapsedMilliseconds} ms, {InFront()} in front" : "the window did not come to the front");
        // Back and forth, as fast as somebody with Alt+Tab
        var other = await OpenSample("normal", "Unclose sample");
        int right = 0;
        var wrong = new List<string>();
        for (int i = 0; i < 20; i++)
        {
            var next = i % 2 == 0 ? other : map;
            AutomationElement.FromHandle(next).SetFocus();
            await Task.Delay(400);
            if (Win32.GetForegroundWindow() != next) continue; // not brought to the front, so it says nothing
            bool mine = next == other;
            if (IsHeld() != mine) await Task.Delay(1000); // a slow computer gets a second look
            if (IsHeld() == mine) right++; else wrong.Add(mine ? "not held" : "held");
        }
        Check("each time when the window in front changes", wrong.Count == 0 && right > 10, $"{right} right, wrong: {(wrong.Count == 0 ? "none" : string.Join(", ", wrong))}");
        CloseWindow(other);
        CloseWindow(map);
        await Task.Delay(1000);
        Check("and taken back afterwards", IsHeld());
    }

    /// <summary>Windows on another virtual desktop are hidden, not closed.</summary>
    static async Task Desktops()
    {
        var w = await OpenFolder("Alpha");
        await Task.Delay(2000);
        int before = Count();
        Win32.PressKeys(Win32.VK_CONTROL, Win32.VK_LWIN, 'D');      // new desktop
        await Task.Delay(2500);
        Check("switching to another desktop closes nothing", Count() == before && Win32.IsCloaked(w), $"{Count() - before} new items, test folder hidden: {Win32.IsCloaked(w)}");
        Win32.PressKeys(Win32.VK_CONTROL, Win32.VK_LWIN, 0x73);     // close the new, empty desktop
        await Task.Delay(2500);
        Check("coming back neither", Count() == before && !Win32.IsCloaked(w));
        CloseWindow(w);
        Check("the window is still followed", await Until(() => Count() == before + 1));
    }

    /// <summary>Places that are not folders on a disk.</summary>
    static async Task SpecialFolders()
    {
        foreach (var (name, id) in new[] { ("This PC", "::{20D04FE0-3AEA-1069-A2D8-08002B30309D}"), HasTabs ? ("Home", "::{F874310E-B6B7-47DC-BC84-B9E6B38F5903}") : ("Quick access", "::{679F85CB-0220-4080-B29B-5540CC05AAB6}"), ("Recycle Bin", "::{645FF040-5081-101B-9F08-00AA002F954E}") })
        {
            if (Explorer.Tabs().Any(t => t.Folder.StartsWith(id, StringComparison.OrdinalIgnoreCase))) { Console.WriteLine($"   skipped: {name} is already open"); continue; }
            ExplorerTab? Find() => Explorer.Tabs().Find(t => t.Folder.StartsWith(id, StringComparison.OrdinalIgnoreCase));
            Explorer.Launch("explorer.exe", "shell:" + id, "");
            if (!await Until(() => Find() != null, 8000)) { Check($"{name} opened", false); continue; }
            await Task.Delay(1800);
            int before = Count();
            CloseWindow(Find()!.Window);
            await Until(() => Count() == before + 1);
            Press();
            Check($"{name} comes back", await Until(() => Find() != null, 8000), Show(Last()));
            await Task.Delay(1700);
            if (Find() is { } mine) CloseWindow(mine.Window);
            await Task.Delay(600);
        }
    }

    static async Task StoreBack()
    {
        IntPtr Calculator() => FindWindow(h => Win32.ClassName(h) == WindowReader.FrameClass && !Win32.IsCloaked(h)
            && WindowReader.Program(h, WindowReader.FrameClass).AppId?.Contains("WindowsCalculator") == true);
        if (Calculator() != 0) { Console.WriteLine("   skipped: Calculator is already open"); return; }
        Explorer.Launch("explorer.exe", @"shell:AppsFolder\Microsoft.WindowsCalculator_8wekyb3d8bbwe!App", Work);
        await Until(() => Calculator() != 0, 12000);
        var w = Calculator();
        await Task.Delay(1500);
        Win32.SetWindowPos(w, 0, 260, 140, 0, 0, Win32.SWP_NOSIZE | Win32.SWP_NOZORDER);
        await Task.Delay(1500);
        var place = Placement.Read(w);
        int before = Count();
        CloseWindow(w);
        await Until(() => Count() == before + 1);
        await Task.Delay(1000);
        Press();
        Check("a Store app comes back", await Until(() => Calculator() != 0, 10000));
        Check("to the same place", await Until(() => Placement.Read(Calculator()) == place, 4000), $"{Placement.Read(Calculator())?.Bounds.Left} instead of {place?.Bounds.Left}");
        await Task.Delay(1700);
        CloseWindow(Calculator());
        await Task.Delay(600);
    }

    /// <summary>The windows of all Store apps belong to one process, so two at once must not be taken for each other.</summary>
    static async Task TwoStoreApps()
    {
        const string calculator = "Microsoft.WindowsCalculator_8wekyb3d8bbwe!App", clock = "Microsoft.WindowsAlarms_8wekyb3d8bbwe!App";
        IntPtr Of(string app) => FindWindow(h => WindowFilter.WhyNot(WindowReader.Facts(h)) == null && WindowReader.Program(h, Win32.ClassName(h)).AppId == app);
        if (Of(calculator) != 0 || Of(clock) != 0) { Console.WriteLine("   skipped: Calculator or Clock is already open"); return; }
        foreach (var app in new[] { calculator, clock }) Explorer.Launch("explorer.exe", @"shell:AppsFolder\" + app, Work);
        if (!await Until(() => Of(calculator) != 0 && Of(clock) != 0, 20000)) { Check("both apps opened", false); return; }
        await Task.Delay(2500);
        Win32.SetWindowPos(Of(calculator), 0, 120, 90, 0, 0, Win32.SWP_NOSIZE | Win32.SWP_NOZORDER);
        Win32.SetWindowPos(Of(clock), 0, 420, 160, 0, 0, Win32.SWP_NOSIZE | Win32.SWP_NOZORDER);
        await Task.Delay(2500);
        var places = new Dictionary<string, WindowPlace?> { [calculator] = Placement.Read(Of(calculator)), [clock] = Placement.Read(Of(clock)) };
        Console.WriteLine($"   windows: {Win32.ClassName(Of(calculator))}, {Win32.ClassName(Of(clock))}");
        int before = Count();
        CloseWindow(Of(calculator));
        Check("only the closed one is on the list", await Until(() => Count() == before + 1 && Last()?.AppId == calculator) && Of(clock) != 0, Show(Last()));
        CloseWindow(Of(clock));
        Check("then the other one", await Until(() => Count() == before + 2 && Last()?.AppId == clock), Show(Last()));
        foreach (var app in new[] { clock, calculator })
        {
            await Task.Delay(1000);
            if (!Press()) return;
            string name = app == clock ? "Clock" : "Calculator";
            Check(name + " comes back", await Until(() => Of(app) != 0, 12000));
            Check("to its own place", await Until(() => Placement.Read(Of(app)) == places[app], 5000), $"{Placement.Read(Of(app))?.Bounds} instead of {places[app]?.Bounds}");
            Check("and the other one stays as it was", app == clock ? Of(calculator) == 0 : Placement.Read(Of(clock)) == places[clock]);
        }
        await Task.Delay(1700);
        CloseWindow(Of(clock)); CloseWindow(Of(calculator));
        await Task.Delay(800);
    }

    /// <summary>Chrome with an empty profile of its own. The person's Chrome has another data folder and is never touched.</summary>
    static string? InPrograms(string path) =>
        new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 }.Select(f => Path.Combine(Environment.GetFolderPath(f), path)).FirstOrDefault(File.Exists);

    static async Task Browser(string name, string path)
    {
        if (InPrograms(path) is not { } chrome) { Console.WriteLine($"   skipped: {name} is not installed"); return; }
        string profile = NewProfile(name + "-profile");
        // A profile that has seen the welcome screen, and the news of this version
        string NewProfile(string folder)
        {
            folder = Path.Combine(Work, folder);
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "First Run"), "");
            File.WriteAllText(Path.Combine(folder, "Local State"), $$$"""{"browser":{"last_whats_new_version":{{{FileVersionInfo.GetVersionInfo(chrome).FileMajorPart}}}}}""");
            return folder;
        }
        // The welcome screen of Edge only listens to the switch that companies use
        if (OnGitHub && name == "msedge") Microsoft.Win32.Registry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Edge", "HideFirstRunExperience", 1);
        string page1 = Path.Combine(Work, "one.html"), page2 = Path.Combine(Work, "two.html");
        File.WriteAllText(page1, "<title>Unclose test one</title>one"); File.WriteAllText(page2, "<title>Unclose test two</title>two");
        void Open(params string[] args) => Process.Start(new ProcessStartInfo(chrome, [$"--user-data-dir={profile}", "--no-first-run", "--no-default-browser-check", .. args]) { UseShellExecute = false });
        List<string> Mine()
        {
            var titles = new List<string>();
            Win32.EnumWindows((h, _) =>
            {
                if (Win32.IsWindowVisible(h) && Win32.ClassName(h) == "Chrome_WidgetWin_1" && ProgramRules.DataFolder(WindowReader.CommandLineOf(Win32.ProcessOf(h))) == profile && Win32.Title(h) is { Length: > 0 } t)
                    titles.Add(t.Split(" - ")[0]);
                return true;
            }, 0);
            return titles;
        }
        IntPtr Find(string title) => FindWindow(h => Win32.Title(h).StartsWith(title) && ProgramRules.DataFolder(WindowReader.CommandLineOf(Win32.ProcessOf(h))) == profile);

        Open(page1);
        await Until(() => Mine().Contains("Unclose test one"), 60000); // the first start on a new computer takes a while
        Open("--new-window", page2);
        Check("two windows of the test profile are open", await Until(() => Mine().Count == 2, 10000), string.Join(", ", Mine()));
        await Task.Delay(2500);

        CloseWindow(Find("Unclose test two"));
        Check("a closed browser window is on the list", await Until(() => Last() is { Kind: ClosedKind.Browser }), Last()?.Kind.ToString());
        await Task.Delay(300);
        Press();
        Check("the browser brings it back itself", await Until(() => Mine().Contains("Unclose test two"), 8000), string.Join(", ", Mine()));
        await Task.Delay(2500);

        CloseWindow(Find("Unclose test two"));
        await Until(() => !Mine().Contains("Unclose test two"));
        await Task.Delay(2500);
        CloseWindow(Find("Unclose test one"));
        await Until(() => Mine().Count == 0);
        await Task.Delay(3000);
        Press();
        Check("after the last window, the session comes back", await Until(() => Mine().Contains("Unclose test one"), 15000), string.Join(", ", Mine()));
        Look(name + "-session");
        await Task.Delay(2500);

        // Both closed, one after the other, so the browser has ended. Each press brings back one, and none comes twice.
        int before = Count();
        if (Mine().Count == 1) { Open("--new-window", page2); await Until(() => Mine().Count == 2, 10000); await Task.Delay(2500); }
        CloseWindow(Find("Unclose test one"));
        await Until(() => !Mine().Contains("Unclose test one"));
        await Task.Delay(1000);
        CloseWindow(Find("Unclose test two"));
        await Until(() => Mine().Count == 0);
        Check("both are on the list", await Until(() => Count() >= before + 2), $"{Count() - before}");
        await Task.Delay(3000);
        Press();
        Check("the first press brings back the one closed last", await Until(() => Mine() is ["Unclose test two"], 15000), string.Join(", ", Mine()));
        await Task.Delay(1500);
        Look(name + "-both");
        Press();
        Check("the second press the other one", await Until(() => Mine().Order().SequenceEqual(["Unclose test one", "Unclose test two"]), 8000), string.Join(", ", Mine()));
        await Task.Delay(1500);
        Check("and what Unclose used for that is on no list", Mine().Count == 2 && LogHas("opened by Unclose for a moment"), $"{Mine().Count} windows");
        await CloseAll();

        // The last thing closed can also be a tab: here its window stayed open with only an empty page, and browsers forget those.
        // The browser opens such a tab in the window it was asked from, which is the small one that Unclose uses.
        // A new profile, because Brave would open the last session here.
        profile = NewProfile(name + "-profile-tab");
        Open(page1);
        await Until(() => Mine().Contains("Unclose test one"), 60000);
        await Task.Delay(2500);
        var window = Find("Unclose test one");
        // The browser's own commands, so no keys go astray: a new tab, back to the first one, close it
        foreach (int command in new[] { 34014, 34018, 34015 }) { Win32.PostMessage(window, Win32.WM_SYSCOMMAND, command, 0); await Task.Delay(1000); }
        Check("a tab is closed, and an empty page is left", await Until(() => Mine() is [var left] && !left.StartsWith("Unclose test")), string.Join(", ", Mine()));
        await Task.Delay(1500);
        await CloseAll();
        await Task.Delay(3000);
        Press();
        Check("a tab comes back in a real window", await Until(() => Win32.Title(Find("Unclose test one")).Contains(" - "), 15000) && Mine().Count == 1,
            $"{Mine().Count} windows, " + (Find("Unclose test one") is var small && small != 0 ? Placement.Read(small)?.Bounds.ToString() : "none with that page"));
        Look(name + "-tab");
        await Task.Delay(1500);
        before = Count();
        await CloseAll();
        Check("and Unclose remembers that window", await Until(() => Count() == before + 1), $"{Count() - before}");

        async Task CloseAll()
        {
            for (int i = 0; i < 5 && FindWindow(h => ProgramRules.DataFolder(WindowReader.CommandLineOf(Win32.ProcessOf(h))) == profile && Win32.ClassName(h) == "Chrome_WidgetWin_1") is var w && w != 0; i++)
            { CloseWindow(w); await Task.Delay(800); }
        }
    }

    /// <summary>
    /// A program that runs as administrator. This one is part of Windows, which gives it those rights without asking when the settings
    /// are the usual ones, so nobody has to answer a question here.
    /// </summary>
    static async Task Administrator()
    {
        const string path = @"C:\Windows\System32\msconfig.exe";
        if (Process.GetProcessesByName("msconfig").Length > 0) { Console.WriteLine("   skipped: it is already open"); return; }
        Explorer.Launch(path, "", "");
        IntPtr w = 0;
        await Until(() => (w = WindowOf("msconfig")) != 0, 10000);
        if (w == 0 || !WindowReader.Program(w, "").AsAdministrator) { if (w != 0) CloseWindow(w); Console.WriteLine("   skipped: everything runs with the same rights here"); return; }
        await Task.Delay(1800);
        CloseWindow(w);
        Check("it is remembered with its rights", await Until(() => Last() is { AsAdministrator: true }));
        await Task.Delay(500);
        Press();
        IntPtr back = 0;
        Check("it comes back", await Until(() => (back = WindowOf("msconfig")) != 0 && back != w, 15000));
        Check("as administrator", back != 0 && WindowReader.Program(back, "").AsAdministrator);
        await Task.Delay(2000);
        Look("administrator");
        CloseWindow(back);
        await Task.Delay(700);
    }

    /// <summary>A program with only text. It comes back in a window of Windows Terminal, or in a plain one on older computers.</summary>
    static async Task ConsoleProgram()
    {
        // The old kind of console window belongs to the program itself. Programs that run as administrator get that one everywhere.
        string cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe"), title = "Unclose console";
        const string terminal = "CASCADIA_HOSTING_WINDOW_CLASS", plain = "ConsoleWindowClass";
        List<IntPtr> Consoles()
        {
            var all = new List<IntPtr>();
            Win32.EnumWindows((h, _) => { if (Win32.IsWindowVisible(h) && Win32.ClassName(h) is terminal or plain) all.Add(h); return true; }, 0);
            return all;
        }
        var had = Consoles();
        Process.Start(new ProcessStartInfo("conhost.exe", $"\"{cmd}\" /k title {title}") { UseShellExecute = true });
        IntPtr w = 0;
        await Until(() => (w = Consoles().Find(h => !had.Contains(h))) != 0, 8000);
        await Task.Delay(1800);
        int before = Count();
        CloseWindow(w);
        bool listed = await Until(() => Count() == before + 1);
        Check("a closed console window is on the list", listed, Show(Last()));
        if (!listed) return;
        await Task.Delay(500);
        Press();
        IntPtr back = 0;
        Check("it comes back", await Until(() => (back = Consoles().Find(h => !had.Contains(h) && h != w)) != 0, 15000), back == 0 ? "" : Win32.ClassName(back));
        Check("and Unclose knows that", await Until(() => LogHas("Reopened Program: Done"), 5000));
        await Task.Delay(1500);
        if (back != 0) CloseWindow(back);
        await Task.Delay(700);
    }

    /// <summary>
    /// Programs that many people have, listed by tools/try-programs.ps1: each is opened, closed and brought back.
    /// Only on the computers that GitHub tests on, because it closes whatever turns up.
    /// </summary>
    static async Task Popular()
    {
        if (!OnGitHub) { Console.WriteLine("   skipped: only on GitHub"); return; }
        foreach (var line in File.ReadAllLines(Environment.GetEnvironmentVariable("UNCLOSE_PROGRAMS")!))
        {
            var parts = line.Split('\t');
            await Settled();
            var since = DateTime.Now;
            int failed = _failed;
            try { await Popular(parts[0], parts[1], parts[2], parts[3]); }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { Check(parts[0], false, ex.Message); }
            Console.WriteLine($"RESULT\t{parts[0]}\t{(_failed == failed ? "good" : "BAD")}");
            await Task.Delay(500);
            KillSince(since);
            await Task.Delay(1500);
        }
    }

    static async Task Popular(string name, string exe, string file, string mainTitle)
    {
        Console.WriteLine($"-- {name}{(file == "" ? "" : " with " + Path.GetFileName(file))}");
        List<IntPtr> Real()
        {
            var found = new List<IntPtr>();
            Win32.EnumWindows((h, _) => { if (WindowFilter.WhyNot(WindowReader.Facts(h)) == null && !IsOurs(h) && !IsBrowser(h)) found.Add(h); return true; }, 0);
            return found;
        }
        // Some open a page in the browser to sign in
        static bool IsBrowser(IntPtr h) => ProgramRules.IsBrowser(WindowReader.Program(h, "", withName: false).ExePath);
        var old = Real();
        long Size(IntPtr h) => Win32.GetWindowRect(h, out var r) ? (long)(r.Right - r.Left) * (r.Bottom - r.Top) : 0;
        IntPtr Biggest() => Real().Except(old).OrderByDescending(Size).FirstOrDefault();
        async Task<IntPtr> Settle(int ms) // until the biggest window has stayed the same for four seconds
        {
            var s = Stopwatch.StartNew();
            (IntPtr Window, string Title) last = default;
            for (int quiet = 0; quiet < 20 && s.ElapsedMilliseconds < ms; quiet++)
            {
                await Task.Delay(200);
                var now = Biggest();
                if (now == 0 || (now, Win32.Title(now)) != last) (last, quiet) = ((now, Win32.Title(now)), 0);
            }
            return last.Window;
        }

        int before = Count();
        if (exe.StartsWith("shell:")) Explorer.Launch("explorer.exe", exe, Work);
        else Explorer.Launch(exe, file == "" ? "" : CommandLine.Quote(file), Path.GetDirectoryName(exe)!);
        await Until(() => Biggest() != 0, 45000);
        // "~" stands before the title when nothing asks, the main window just takes its time
        bool slow = mainTitle.StartsWith('~');
        mainTitle = mainTitle.TrimStart('~');
        if (slow) await Until(() => System.Text.RegularExpressions.Regex.IsMatch(Win32.Title(Biggest()), mainTitle), 300000);
        var w = await Settle(60000);
        if (slow && !System.Text.RegularExpressions.Regex.IsMatch(Win32.Title(w), mainTitle)) { Look(name + " did not get ready"); Check("it got ready", false, Win32.Title(w)); return; }
        if (w == 0) { Look(name + " did not open"); Check("it opened", false); return; }
        Check("nothing is on the list while it starts", Count() == before, Count() == before ? null : Show(Last()));

        // Questions of the first start: Enter, and if that isn't an answer, the X
        for (int i = 0; i < 8 && w != 0 && (!IsWindowEnabled(w) || !System.Text.RegularExpressions.Regex.IsMatch(Win32.Title(w), mainTitle)); i++)
        {
            uint process = Win32.ProcessOf(w);
            var question = IsWindowEnabled(w) ? w : FindWindow(h => h != w && Win32.ProcessOf(h) == process && IsWindowEnabled(h) && Size(h) > 10000);
            Console.WriteLine($"   answering \"{Win32.Title(question)}\"");
            Win32.SetForegroundWindow(question);
            await Task.Delay(300);
            if (i % 2 == 0 && Win32.GetForegroundWindow() == question) Win32.PressKeys(0x0D); else CloseWindow(question);
            w = await Settle(30000);
        }
        if (w == 0) { Look(name + " asked and left"); Check("it stayed open", false); return; }

        if (Placement.Read(w) is { Maximized: false })
        {
            Win32.GetWindowRect(w, out var r);
            Win32.SetWindowPos(w, 0, r.Left + 30, r.Top + 20, 0, 0, Win32.SWP_NOZORDER | Win32.SWP_NOSIZE);
            await Task.Delay(2500);
        }
        string title = Win32.Title(w);
        var place = Placement.Read(w);
        bool shown = file != "" && title.Contains(Path.GetFileNameWithoutExtension(file), StringComparison.OrdinalIgnoreCase);
        Console.WriteLine($"   {Who(w)}: \"{title}\", {place}, {Real().Except(old).Count()} windows");
        Look(name + " 1 open");

        // Close it as people do, in front. Some open a page in the browser that covers them.
        Win32.SetForegroundWindow(w);
        await Until(() => Win32.GetForegroundWindow() == w, 3000);
        await Task.Delay(1500);
        before = Count();
        CloseWindow(w);
        if (!await Until(() => !Win32.IsWindowVisible(w), 10000)) { Look(name + " did not close"); Check("it closed", false); return; }
        await Until(() => Count() > before, 5000);
        await Task.Delay(1500);
        Check("closing it adds one thing to the list", Count() == before + 1, $"{Count() - before}: {Show(Last())}");
        if (shown) Check("with its file", await Until(() => string.Equals(Last()?.Document, file, StringComparison.OrdinalIgnoreCase)), Last()?.Document ?? "none");
        if (Count() == before) return;

        var rest = Real();
        IntPtr Back() => Real().Where(h => !rest.Contains(h)).OrderByDescending(Size).FirstOrDefault();
        await Until(IsHeld, 3000);
        if (!Press()) return;
        if (!await Until(() => slow ? System.Text.RegularExpressions.Regex.IsMatch(Win32.Title(Back()), mainTitle) : Back() != 0, 90000)) { Look(name + " did not come back"); Check("it comes back", false, title); return; }
        await Settle(40000);
        w = Back() is var b && b != 0 ? b : Biggest();
        Look(name + " 2 back");
        Check("it comes back", w != 0, Win32.Title(w));
        if (shown) Check("with the file in it", Win32.Title(w).Contains(Path.GetFileNameWithoutExtension(file), StringComparison.OrdinalIgnoreCase), Win32.Title(w));
        Check("to the same place", await Until(() => Placement.Read(w) == place, 3000), $"{Placement.Read(w)} instead of {place}");
        Check("and only once", Real().Except(rest).Count() == 1, string.Join(" | ", Real().Except(rest).Select(h => Win32.Title(h))));
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr h);

    /// <summary>Everything that was started since then and isn't part of Windows.</summary>
    static void KillSince(DateTime since)
    {
        string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        foreach (var p in Process.GetProcesses())
            try
            {
                if (p.Id != _app.Id && p.Id != Environment.ProcessId && p.StartTime > since && p.MainModule?.FileName is { } path && !path.StartsWith(windows, StringComparison.OrdinalIgnoreCase)) p.Kill();
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
    }

    /// <summary>
    /// Only on the computers that GitHub tests on: Firefox gets no profile of its own here, because Unclose opens it the usual way again.
    /// </summary>
    static async Task Firefox()
    {
        if (!OnGitHub || InPrograms(@"Mozilla Firefox\firefox.exe") is not { } firefox) { Console.WriteLine("   skipped: no Firefox to try things with"); return; }
        string page1 = Path.Combine(Work, "one.html"), page2 = Path.Combine(Work, "two.html");
        File.WriteAllText(page1, "<title>Unclose test one</title>one"); File.WriteAllText(page2, "<title>Unclose test two</title>two");
        // A new Firefox first wants its terms to be read, and lets no key through until then
        File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(firefox)!, "distribution")).FullName, "policies.json"),
            """{"policies":{"SkipTermsOfUse":true,"DontCheckDefaultBrowser":true,"OverrideFirstRunPage":"","OverridePostUpdatePage":"","DisableTelemetry":true}}""");
        IntPtr Find(string title) => FindWindow(h => Win32.ClassName(h) == "MozillaWindowClass" && Win32.Title(h).StartsWith(title));
        void Open(string page) => Process.Start(new ProcessStartInfo(firefox, ["-new-window", new Uri(page).AbsoluteUri]) { UseShellExecute = false });
        Open(page1);
        await Until(() => Find("Unclose test one") != 0, 40000);
        await Task.Delay(4000); // the first start of a new profile
        Open(page2);
        Check("two windows of Firefox are open", await Until(() => Find("Unclose test two") != 0, 15000));
        await Task.Delay(3000);
        Look("firefox-1");
        CloseWindow(Find("Unclose test two"));
        Check("a closed window is on the list", await Until(() => Last() is { Kind: ClosedKind.Browser }), Last()?.Kind.ToString());
        await Task.Delay(300);
        Press();
        Check("Firefox brings it back itself", await Until(() => Find("Unclose test two") != 0, 10000));
        Look("firefox-2");
        await Task.Delay(3000);

        CloseWindow(Find("Unclose test two"));
        await Until(() => Find("Unclose test two") == 0);
        await Task.Delay(2500);
        CloseWindow(Find("Unclose test one"));
        await Until(() => Process.GetProcessesByName("firefox").Length == 0, 15000);
        await Task.Delay(2000);
        Press();
        Check("after the last window, the session comes back", await Until(() => Find("Unclose test one") != 0, 30000));
        Look("firefox-3");
        await Task.Delay(1500);
        for (int i = 0; i < 5 && FindWindow(h => Win32.ClassName(h) == "MozillaWindowClass") is var w && w != 0; i++) { CloseWindow(w); await Task.Delay(1000); }
    }

    /// <summary>Pictures of the app's own windows, in front of a plain background so that nothing else gets into them.</summary>
    static async Task Screens()
    {
        using var back = Backdrop();
        IntPtr Ours(string title) => FindWindow(h => Win32.Title(h) == title && ProgramRules.NameOf(WindowReader.Program(h, "", withName: false).ExePath) == "Unclose");
        async Task Take(string title, string file)
        {
            IntPtr w = 0;
            if (!await Until(() => (w = Ours(title)) != 0)) { Check(file, false, "no such window"); return; }
            ToFront(w);
            await Task.Delay(700);
            Win32.GetWindowRect(w, out var r);
            Check(file, SavePicture(Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom), file));
        }

        await Take("Unclose settings", "settings");
        CloseWindow(Ours("Unclose settings"));
        await Take("Unclose", "welcome-1");
        CloseWindow(Ours("Unclose"));
        await Task.Delay(400);
        Press();
        await Take("Unclose", "welcome-2");
        CloseWindow(Ours("Unclose"));

        foreach (var name in new[] { "Alpha", "Beta" })
        {
            var w = await OpenFolder(name);
            if (name == "Beta" && HasTabs) await AddTab(w, "Gamma");
            await Task.Delay(1700);
            int before = Count();
            CloseWindow(w);
            await Until(() => Count() == before + 1);
        }
        var map = await OpenProgram("charmap.exe", "charmap");
        await Task.Delay(1700);
        CloseWindow(map);
        await Task.Delay(700);
        Cursor.Position = new Point(back.Width / 2, back.Height / 2);
        await Task.Delay(100);
        Win32.KeysDown(Win32.VK_CONTROL, Win32.VK_SHIFT, 'T');
        await Task.Delay(600);
        Win32.KeysUp(Win32.VK_CONTROL, Win32.VK_SHIFT, 'T');
        // A mouse that rests in the middle of the screen, on one of the rows, must not get in the way of the keys
        await Take("Recently closed", "list");
        Win32.PressKeys(0x28); // down, to the folder with two tabs
        await Task.Delay(200);
        Win32.PressKeys(0x0D);
        await Until(() => FindWindow(h => Win32.ClassName(h) == ExplorerSource.WindowClass && FoldersIn(h) == (HasTabs ? "Beta,Gamma" : "Beta")) != 0, 8000);
        await Until(() => Ours("Unclose") != 0);
        await Take("Unclose", "card");
        Check("the arrow keys and Enter picked the folder", FoldersIn(Explorer.Tabs().Find(t => Is(t.Folder, "Beta"))?.Window ?? 0) == (HasTabs ? "Beta,Gamma" : "Beta"));
        if (Explorer.Tabs().Find(t => Is(t.Folder, "Beta")) is { } mine) CloseWindow(mine.Window);
    }

    /// <summary>Every theme: chosen in the settings, then the card of a folder that comes back, and the list. With pictures of all of it.</summary>
    static async Task Looks()
    {
        _app.Kill();
        await _app.WaitForExitAsync();
        JsonFile.Write(Path.Combine(Data, "settings.json"), new Settings { Welcomed = true });
        ClosedItem Folder(int secondsAgo, params string[] names) =>
            new() { Kind = names.Length > 1 ? ClosedKind.FolderWindow : ClosedKind.FolderTab, Folders = [.. names.Select(n => Path.Combine(Work, n))], ClosedAt = DateTime.UtcNow.AddSeconds(-secondsAgo) };
        JsonFile.Write(Path.Combine(Data, "closed.json"), new List<ClosedItem> { HasTabs ? Folder(5, "Alpha", "Beta") : Folder(5, "Alpha"), Folder(30, "Gamma"), Folder(400, "Beta"), Folder(9000, "Alpha", "Gamma") });
        using var back = Backdrop();
        await StartApp("--settings");
        IntPtr Ours(string title) => FindWindow(h => Win32.Title(h) == title && Win32.ProcessOf(h) == _app.Id);
        bool Picture(IntPtr w, string file) { Win32.GetWindowRect(w, out var r); return SavePicture(Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom), file); }

        foreach (string theme in Themes.All.Select(t => t.Name).Reverse())
        {
            var settings = Ours("Unclose settings");
            Part<SelectionItemPattern>(settings, "Theme: " + theme, SelectionItemPattern.Pattern).Select();
            bool saved = await Until(() => Settings.Load(Path.Combine(Data, "settings.json")).Theme == theme, 2000);
            ToFront(settings);
            await Task.Delay(400);
            Check($"{theme}: chosen", saved && Picture(settings, "settings-" + theme), saved ? "no picture of it" : "not saved");
            ToFront(settings, stay: false);

            back.Activate();
            ToFront(back.Handle);
            Win32.KeysDown(Win32.VK_CONTROL, Win32.VK_SHIFT, 'T');
            await Task.Delay(500);
            Win32.KeysUp(Win32.VK_CONTROL, Win32.VK_SHIFT, 'T');
            bool open = await Until(() => Ours("Recently closed") != 0, 3000);
            await Task.Delay(700);
            Win32.PressKeys(0x28);
            await Task.Delay(700);
            Check($"{theme}: the list", open && Picture(Ours("Recently closed"), "list-" + theme));
            Win32.PressKeys(0x1B);
            Check($"{theme}: Esc closes it", await Until(() => Ours("Recently closed") == 0, 2000));

            // A tray menu in front would hold the shortcut back, a folder of its own does not
            back.Activate();
            await Task.Delay(200);
            if (!Press()) return;
            IntPtr card = 0;
            await Until(() => (card = Ours("Unclose")) != 0, 8000);
            await Until(() => FoldersIn(Explorer.Tabs().Find(t => Is(t.Folder, "Alpha"))?.Window ?? 0) == (HasTabs ? "Alpha,Beta" : "Alpha"), 8000);
            await Task.Delay(900); // it has to come to rest
            bool focus = Win32.ProcessOf(Win32.GetForegroundWindow()) != _app.Id;
            ToFront(back.Handle);
            ToFront(card);
            await Task.Delay(100);
            bool drawn = Picture(card, "card-" + theme);
            Check($"{theme}: the card, without taking the focus", focus && drawn, focus ? drawn ? null : "no picture of it" : "it has the focus");
            Check($"{theme}: the card goes away", await Until(() => Ours("Unclose") == 0, 6000));

            // Closed again, it is the last one on the list again
            int before = Count();
            await Task.Delay(300);
            CloseWindow(Explorer.Tabs().Find(t => Is(t.Folder, "Alpha"))!.Window);
            await Until(() => Count() == before + 1);
        }
        CloseWindow(Ours("Unclose settings"));
    }

    /// <summary>Three windows closed right after each other, and all back with Shift+Enter in the list.</summary>
    static async Task Together()
    {
        await RestartApp(new Settings { Welcomed = true });
        File.Delete(Path.Combine(Data, "closed.json"));
        await RestartApp(new Settings { Welcomed = true });
        var one = await OpenFolder("Alpha");
        if (HasTabs) await AddTab(one, "Beta");
        var map = await OpenProgram("charmap.exe", "charmap");
        var two = await OpenFolder("Gamma");
        if (two == one) throw new InvalidOperationException("File Explorer opened the second folder as a tab");
        await Task.Delay(2000);
        int before = Count();
        foreach (var w in new[] { one, map, two }) { CloseWindow(w); await Task.Delay(400); }
        await Until(() => Count() == before + 3);
        Win32.KeysDown(Win32.VK_CONTROL, Win32.VK_SHIFT, 'T');
        await Task.Delay(500);
        Win32.KeysUp(Win32.VK_CONTROL, Win32.VK_SHIFT, 'T');
        IntPtr list = 0;
        await Until(() => (list = FindWindow(h => Win32.Title(h) == "Recently closed" && Win32.ProcessOf(h) == _app.Id)) != 0, 3000);
        await Task.Delay(500);
        Check("the list offers all three", Part<InvokePattern>(list, "Reopen all 3 that were closed within the same minute", InvokePattern.Pattern) != null);
        Win32.PressKeys(Win32.VK_SHIFT, 0x0D);
        Check("and Shift+Enter brings them back", await Until(() => FoldersIn(Explorer.Tabs().Find(t => Is(t.Folder, "Alpha"))?.Window ?? 0) == (HasTabs ? "Alpha,Beta" : "Alpha")
            && Explorer.Tabs().Any(t => Is(t.Folder, "Gamma")) && WindowOf("charmap") != 0, 20000));
        Check("the one closed first is in front again", await Until(() => Win32.GetForegroundWindow() is var f && Explorer.Tabs().Any(t => t.Window == f && Is(t.Folder, "Alpha")), 4000), InFront());
        Check("none of them is on the list any more", await Until(() => List().Count == 0, 3000), $"{List().Count} are");
        await Task.Delay(1000);
        foreach (string name in new[] { "Alpha", "Gamma" }) if (Explorer.Tabs().Find(t => Is(t.Folder, name)) is { } mine) CloseWindow(mine.Window);
        CloseWindow(WindowOf("charmap"));
    }

    /// <summary>Only on the computers that GitHub tests on: it is a setting of Windows and not of this copy of the app.</summary>
    static async Task StartWithWindows()
    {
        if (Environment.GetEnvironmentVariable("CI") == null) { Console.WriteLine("   skipped: it would change what starts with this computer"); return; }
        _app.Kill();
        await _app.WaitForExitAsync();
        await StartApp("--settings");
        IntPtr w = FindWindow(h => Win32.Title(h) == "Unclose settings");
        string? Run() => Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run", "Unclose", null) as string;
        var turn = Part<TogglePattern>(w, "Start with Windows", TogglePattern.Pattern);
        Check("off at first", turn.Current.ToggleState == ToggleState.Off && Run() == null);
        turn.Toggle();
        Check("on", await Until(() => Run()?.Trim('"').Equals(Exe, StringComparison.OrdinalIgnoreCase) == true), Run());
        turn.Toggle();
        Check("and off again", await Until(() => Run() == null));
        CloseWindow(w);
    }

    static async Task Idle(Process app)
    {
        await Task.Delay(3000); // the last card has to go away first
        // Up to three times: .NET tidies up after itself a while after there was something to do
        double percent = 100;
        for (int i = 0; i < 3 && percent >= 0.5; i++)
        {
            app.Refresh();
            var cpu = app.TotalProcessorTime;
            await Task.Delay(5000);
            app.Refresh();
            percent = (app.TotalProcessorTime - cpu).TotalMilliseconds / 5000 / Environment.ProcessorCount * 100;
            if (percent >= 0.5) Console.WriteLine($"   busy {percent:0.000}% of the processor");
        }
        Check("almost no processor time when idle", percent < 0.5, $"{percent:0.000}% of the processor, {app.PrivateMemorySize64 / 1048576} MB");
    }

    // ---- Tools ----

    static void Check(string what, bool ok, string? detail = null)
    {
        Console.WriteLine($"   {(ok ? "ok  " : "FAIL")} {what}{(detail == null ? "" : $" ({detail})")}");
        if (!ok) _failed++;
    }

    static async Task<bool> Until(Func<bool> condition, int ms = 5000)
    {
        var s = Stopwatch.StartNew();
        while (!condition()) { if (s.ElapsedMilliseconds > ms) return false; await Task.Delay(50); }
        return true;
    }

    static List<ClosedItem> List()
    {
        try { return JsonSerializer.Deserialize<List<ClosedItem>>(File.ReadAllText(Path.Combine(Data, "closed.json"))) ?? []; }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { return []; }
    }
    // Counted in the log: the list itself merges a program that was opened and closed again
    static int Count()
    {
        using var log = new StreamReader(new FileStream(Path.Combine(Data, "log.txt"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
        return log.ReadToEnd().Split('\n').Count(l => l.TrimEnd().EndsWith("went away: kept"));
    }
    static ClosedItem? Last() => List().FirstOrDefault();
    static string Show(ClosedItem? i) => i == null ? "nothing" : $"{i.Kind} {i.AppName} {Path.GetFileName(i.Document)} [{string.Join(", ", i.Folders.Select(FolderNames.Short))}] {i.Arguments}".Trim();
    static bool Is(string path, string name) => string.Equals(path, Path.Combine(Work, name), StringComparison.OrdinalIgnoreCase);

    static IntPtr FindWindow(Func<IntPtr, bool> match)
    {
        IntPtr found = 0;
        Win32.EnumWindows((h, _) => { if (!Win32.IsWindowVisible(h) || !match(h)) return true; found = h; return false; }, 0);
        return found;
    }

    static async Task<IntPtr> OpenSample(string mode, string title, int ms = 6000)
    {
        Process.Start(new ProcessStartInfo(Environment.ProcessPath!, ["window", mode]) { UseShellExecute = false });
        IntPtr w = 0;
        await Until(() => (w = FindWindow(h => Win32.Title(h) == title && Win32.ProcessOf(h) != Environment.ProcessId)) != 0, ms);
        return w;
    }
    /// <summary>Which program is in front, without its title: that could belong to the person at the computer.</summary>
    static string InFront() => Who(Win32.GetForegroundWindow());
    static string Who(IntPtr window) => ProgramRules.NameOf(WindowReader.Program(window, "", withName: false).ExePath) + " " + Win32.ClassName(window);
    static IntPtr WindowOf(string process) =>
        FindWindow(h => WindowFilter.WhyNot(WindowReader.Facts(h)) == null && ProgramRules.NameOf(WindowReader.Program(h, "", withName: false).ExePath).Equals(process, StringComparison.OrdinalIgnoreCase));

    static async Task<IntPtr> OpenProgram(string file, string process)
    {
        if (WindowOf(process) != 0) throw new InvalidOperationException(process + " is already open");
        Explorer.Launch(file, "", Work);
        await Until(() => WindowOf(process) != 0, 10000);
        return WindowOf(process);
    }

    /// <summary>
    /// The real shortcut, as if typed. Only while Unclose holds it: otherwise the keys would reach whatever program is in front,
    /// and a browser there would reopen a tab of the person at the computer.
    /// </summary>
    static bool Press()
    {
        if (!IsHeld()) { Check("Unclose holds the shortcut", false, "not pressed"); return false; }
        Win32.PressKeys(Win32.VK_CONTROL, Win32.VK_SHIFT, 'T');
        return true;
    }

    static bool IsHeld()
    {
        if (!Win32.RegisterHotKey(0, 99, Win32.MOD_CONTROL | Win32.MOD_SHIFT, 'T')) return true;
        Win32.UnregisterHotKey(0, 99);
        return false;
    }

    static string FoldersIn(IntPtr window) => string.Join(',', Explorer.Tabs().Where(t => t.Window == window).Select(t => Path.GetFileName(t.Folder)).Order());

    static void KillSamples()
    {
        foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(Environment.ProcessPath)!))
            if (p.Id != Environment.ProcessId) p.Kill();
    }

    static void CloseWindow(IntPtr w) => Win32.PostMessage(w, Win32.WM_SYSCOMMAND, (IntPtr)Win32.SC_CLOSE, 0);

    static async Task<IntPtr> OpenFolder(string name)
    {
        string path = Path.Combine(Work, name);
        Process.Start("explorer.exe", $"\"{path}\"");
        ExplorerTab? tab = null;
        await Until(() => (tab = Explorer.Tabs().Find(t => Is(t.Folder, name))) != null, 10000);
        return tab?.Window ?? throw new InvalidOperationException("File Explorer did not open");
    }

    static async Task AddTab(IntPtr window, string name)
    {
        var had = Explorer.Tabs().Where(t => t.Window == window).Select(t => t.Handle).ToHashSet();
        Win32.PostMessage(Win32.FindWindowEx(window, 0, ExplorerSource.TabClass, null), Win32.WM_COMMAND, 0xA21B, 0);
        ExplorerTab? tab = null;
        await Until(() => (tab = Explorer.Tabs().Find(t => t.Window == window && t.Handle != 0 && !had.Contains(t.Handle))) != null);
        if (tab == null) throw new InvalidOperationException("The tab did not open");
        Explorer.Navigate(tab.Handle, Path.Combine(Work, name));
        await Until(() => Explorer.Tabs().Any(t => t.Handle == tab.Handle && Is(t.Folder, name)));
    }

    // Whichever tab gets this command, File Explorer closes the active one
    static void CloseActiveTab(IntPtr window) =>
        Win32.PostMessage(Win32.FindWindowEx(window, 0, ExplorerSource.TabClass, null), Win32.WM_COMMAND, 0xA021, 1);

    static void MakeDocuments(string progId, params string[] files)
    {
        dynamic app = Activator.CreateInstance(Type.GetTypeFromProgID(progId)!)!;
        try
        {
            foreach (var f in files)
            {
                if (File.Exists(f)) File.Delete(f);
                if (progId.StartsWith("Word")) { dynamic d = app.Documents.Add(); d.SaveAs2(f); d.Close(0); }
                else if (progId.StartsWith("Excel")) { dynamic d = app.Workbooks.Add(); d.SaveAs(f); d.Close(false); }
                else { dynamic d = app.Presentations.Add(0); d.SaveAs(f); d.Close(); }
            }
        }
        finally { app.Quit(); }
    }
}
