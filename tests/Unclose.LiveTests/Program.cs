// Tests the real app on the real desktop. Opens and closes only its own windows, but do not touch the computer meanwhile.
//
//   dotnet run -c Release --project tests/Unclose.LiveTests -- [folders] [programs] [store] [word] [excel] [powerpoint]
//
// The app runs with its own data folder, so the settings and the list of the person at the computer stay out of it.
using System.Diagnostics;
using System.Text.Json;
using Unclose.Core;
using Unclose.Native;
using Unclose.Services;

static class Program
{
    private static readonly string Work = Path.Combine(AppContext.BaseDirectory, "work"), Data = Path.Combine(Work, "data");
    private static readonly ExplorerSource Explorer = new();
    private static int _failed;

    [STAThread]
    static int Main(string[] args)
    {
        if (args is ["window", var mode]) { SampleWindow.Run(mode); return 0; }
        if (args is ["documents", var program, .. var files]) { MakeDocuments(program, files); return 0; }
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        var run = RunAll(args.Length == 0 ? ["folders", "programs"] : args);
        while (!run.IsCompleted) { Application.DoEvents(); Thread.Sleep(5); }
        run.GetAwaiter().GetResult();
        Console.WriteLine(_failed == 0 ? "ALL GOOD" : $"{_failed} FAILED");
        return _failed;
    }

    static async Task RunAll(string[] what)
    {
        if (Process.GetProcessesByName("Unclose").Length > 0) { Console.WriteLine("Unclose is already running, quit it first"); _failed++; return; }
        if (Directory.Exists(Data)) Directory.Delete(Data, true);
        Directory.CreateDirectory(Data);
        foreach (var f in new[] { "Alpha", "Beta", "Gamma" }) Directory.CreateDirectory(Path.Combine(Work, f));
        JsonFile.Write(Path.Combine(Data, "settings.json"), new Settings { Welcomed = true });

        using var app = Process.Start(Path.Combine(AppContext.BaseDirectory, "Unclose.exe"), ["--data-dir", Data])!;
        try
        {
            await Task.Delay(2500);
            foreach (var name in what)
            {
                Console.WriteLine($"== {name}");
                await (name switch
                {
                    "folders" => Folders(),
                    "programs" => Programs(),
                    "store" => Store(),
                    "word" => Office("Word.Application", "WINWORD", ".docx", "OpusApp"),
                    "excel" => Office("Excel.Application", "EXCEL", ".xlsx", "XLMAIN"),
                    "powerpoint" => Office("PowerPoint.Application", "POWERPNT", ".pptx", "PPTFrameClass"),
                    _ => throw new ArgumentException("Unknown test: " + name),
                });
            }
            await Idle(app);
        }
        finally
        {
            if (!app.HasExited) app.Kill();
            Console.WriteLine("== log"); Console.WriteLine(File.ReadAllText(Path.Combine(Data, "log.txt")));
        }
    }

    // ---- Tests ----

    static async Task Folders()
    {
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
    }

    static async Task Programs()
    {
        int before = Count();
        var w = await OpenSample("normal", "Unclose sample");
        await Task.Delay(2000);
        CloseWindow(w);
        Check("a closed program is on the list", await Until(() => Count() == before + 1 && Last()!.Kind == ClosedKind.Program), Show(Last()));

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
        Check("a dialog is not", Count() == before);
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
        var s = Stopwatch.StartNew();
        Check("quits, nothing of ours keeps it alive", await Until(() => Process.GetProcessesByName(exe).Length == 0, 15000), $"{s.ElapsedMilliseconds} ms");
    }

    static async Task Idle(Process app)
    {
        app.Refresh();
        var cpu = app.TotalProcessorTime;
        await Task.Delay(5000);
        app.Refresh();
        double percent = (app.TotalProcessorTime - cpu).TotalMilliseconds / 5000 / Environment.ProcessorCount * 100;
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
