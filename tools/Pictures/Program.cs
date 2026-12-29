// Draws the pictures for the README and the Microsoft Store, and the frames of the film. The card, the list and the settings are the
// real ones; the desktop and the windows on it are stand-ins (Props.cs).
//
//   dotnet run -c Release --project tools/Pictures -- pictures <folder>
//   dotnet run -c Release --project tools/Pictures -- hero <folder>                 one picture without words, for the top of a Store page
//   dotnet run -c Release --project tools/Pictures -- film <folder> [from] [to]     60 frames a second, 1920 x 1080
//   dotnet run -c Release --project tools/Pictures -- short <folder>                the beginning of it, smaller, for the README
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Unclose.Core;
using Unclose.Services;
using Unclose.UI;

namespace Unclose.Pictures;

internal static class Program
{
    private static DateTime Now => DateTime.UtcNow;

    private static (ClosedItem Item, Drawing Icon)[] Items =>
    [
        (new() { Kind = ClosedKind.FolderWindow, Folders = [@"C:\-\Holiday", @"C:\-\Photos", @"C:\-\Tickets"], ClosedAt = Now.AddSeconds(-4) }, Props.Folder),
        (new() { Kind = ClosedKind.Document, AppName = "Word", Document = @"C:\-\report.docx", ClosedAt = Now.AddSeconds(-7) }, Props.Document),
        (new() { Kind = ClosedKind.Program, AppName = "Player", ClosedAt = Now.AddSeconds(-11) }, Props.Player),
        (new() { Kind = ClosedKind.Document, AppName = "Excel", Document = @"C:\-\budget 2027.xlsx", ClosedAt = Now.AddMinutes(-12) }, Props.Sheet),
        (new() { Kind = ClosedKind.Browser, AppName = "Browser", ClosedAt = Now.AddMinutes(-48) }, Props.Globe),
        (new() { Kind = ClosedKind.FolderTab, Folders = [@"C:\-\Invoices"], ClosedAt = Now.AddHours(-3) }, Props.Folder),
    ];

    private static readonly CardMessage
        Working = new(CardKind.Working, "Reopening Holiday", null, "Holiday"),
        Done = new(CardKind.Done, "Reopened Holiday", "3 tabs", "Holiday"),
        DoneReport = new(CardKind.Done, "Reopened report.docx", null, "report.docx", 1);

    [STAThread]
    private static void Main(string[] args)
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Unclose;component/UI/Theme.xaml") });
        Skin.Use(Themes.Enamel);
        string folder = Path.GetFullPath(args[1]);
        switch (args[0])
        {
            case "pictures": Pictures(folder); break;
            case "hero": Stage.Save(Hero().Picture(1.5), Path.Combine(folder, "hero.png")); break;
            case "film": Frames(Film(), folder, 60, 1.5, args.Length > 2 ? int.Parse(args[2]) : 0, args.Length > 3 ? int.Parse(args[3]) : int.MaxValue); break;
            case "short": Frames(Short(), folder, 20, 0.75, 0, int.MaxValue); break;
            default: throw new ArgumentException("pictures, hero, film or short?");
        }
    }

    /// <summary>Plays everything from the beginning, but draws only the frames that are asked for. So several can work on one film.</summary>
    private static void Frames(Stage stage, string folder, int perSecond, double scale, int from, int to)
    {
        stage.Begin();
        if (from == 0) { Directory.CreateDirectory(folder); File.WriteAllLines(Path.Combine(folder, "sounds.txt"), stage.Sounds.OrderBy(s => s.At).Select(s => FormattableString.Invariant($"{s.At:0.000} {s.Name}"))); }
        int all = (int)(stage.Length * perSecond);
        for (int i = 0; i < Math.Min(all, to); i++)
        {
            if (i >= from) Stage.Save(stage.Picture(scale), Path.Combine(folder, $"{i:00000}.png"));
            stage.Step(1.0 / perSecond);
        }
        Console.WriteLine($"{Math.Min(all, to) - from} of {all} frames");
    }

    // ---- The film ----

    /// <summary>One folder is closed and comes back.</summary>
    private static double First(Stage s, double t, bool talk, out Prop folder)
    {
        folder = s.Window(Props.FolderWindow(640, 430, "Holiday", "Photos", "Tickets"), 150, 74, 640, 430);
        s.MouseShown(t + 0.2, true);
        s.MouseCloses(t + 0.4, 0.9, folder);
        if (talk) s.Say(t + 1.7, "Closed the wrong window?");
        s.KeysShown(t + 2.3, true);
        s.Keys(t + 3.0, t + 3.25);
        s.Card(t + 3.1, "Enamel", Working);
        s.Sound(t + 3.15, "drop");
        s.Open(t + 4.0, folder);
        s.Card(t + 4.15, "Enamel", Done);
        s.Sound(t + 4.25, "bell");
        if (talk) s.Say(t + 4.2, "It's back. With all its tabs.");
        s.CardLeaves(t + 6.6);
        return t + 7.2;
    }

    private static Stage Short()
    {
        var s = new Stage();
        s.Length = First(s, 0, talk: false, out _) + 0.3;
        return s;
    }

    private static Stage Film()
    {
        var s = new Stage();
        double t = First(s, 0, talk: true, out var folder);

        // Three at once
        var report = s.Window(Props.DocumentWindow(470, 420, "report.docx"), 610, 100, 470, 420, open: false);
        var player = s.Window(Props.PlayerWindow(400, 260), 790, 230, 400, 260, open: false);
        s.KeysShown(t - 0.4, false);
        s.Say(t, "Closed a few too many?");
        s.Open(t - 0.1, report);
        s.Open(t + 0.15, player);
        s.MouseCloses(t + 0.9, 0.5, player);
        s.MouseCloses(t + 1.6, 0.4, report);
        s.MouseCloses(t + 2.2, 0.5, folder);
        t += 3.2;
        s.Say(t, "Hold the shortcut for the list");
        s.KeysShown(t, true);
        s.Keys(t + 0.5, t + 1.5);
        FrameworkElement? list = null;
        s.At(t + 0.95, () => { list = s.ShowList("Enamel", Items, scale: 1.02, y: 296); list.Opacity = 0; });
        s.Tween(t + 0.96, 0.18, p => { if (list != null) list.Opacity = p; });
        s.KeysShown(t + 1.9, false);
        s.Say(t + 2.1, "and bring them back together.");
        s.At(t + 2.0, () => s.MouseTo(s.Time, 0.9, Button().X, Button().Y));
        s.Sound(t + 3.3, "click");
        s.Tween(t + 3.35, 0.14, p => { if (list != null) list.Opacity = 1 - p; });
        s.At(t + 3.5, s.HideList);
        s.Card(t + 3.6, "Enamel", new(CardKind.Working, "Reopening 1 of 3", "Holiday", "1 of 3: Holiday"));
        s.Sound(t + 3.65, "drop");
        s.Open(t + 4.1, folder);
        s.Card(t + 4.2, "Enamel", new(CardKind.Working, "Reopening 2 of 3", "report.docx", "2 of 3: report.docx"));
        s.Open(t + 4.6, report);
        s.Card(t + 4.7, "Enamel", new(CardKind.Working, "Reopening 3 of 3", "Player", "3 of 3: Player"));
        s.Open(t + 5.1, player);
        s.Card(t + 5.2, "Enamel", new(CardKind.Done, "Reopened 3 windows", null, "3 windows"));
        s.Sound(t + 5.3, "bell");
        s.MouseShown(t + 5.0, false);
        s.CardLeaves(t + 7.3);
        t += 7.8;

        // The themes
        foreach (var w in new[] { folder, report, player }) s.Close(t - 0.1, w);
        s.At(t + 0.05, () => s.WordsAt = 400);
        s.Say(t + 0.1, "Eight themes to choose from");
        foreach (var (theme, message, icon) in new[] { ("Paper", DoneReport, Props.Document), ("Reel", Done, Props.Folder), ("Neon", Done, Props.Folder), ("Cassette", DoneReport, Props.Document), ("Steel", Done, Props.Folder), ("Snow", DoneReport, Props.Document) })
        {
            double start = t + 0.2;
            s.At(start, () => { s.ShowList(theme, Items, selected: theme is "Reel" or "Cassette" ? 2 : 1, scale: 1, x: 400, y: 290); s.ShowCard(theme, message, icon); s.Dark = theme == "Neon"; });
            s.Sound(start, "tick");
            t += 1.5;
        }
        s.CardLeaves(t + 0.1);
        s.At(t + 0.3, s.HideList);

        // The end
        s.Say(t + 0.5, "");
        var end = s.Window(Props.Draw(dc =>
        {
            var name = Props.Text("Unclose", 92, Props.B("#17352B"), Props.Signs);
            dc.DrawText(name, new Point(640 - name.Width / 2, 330));
            var line = Props.Text("Free and open source. The list never leaves your computer.", 24, Props.B("#38524A"));
            dc.DrawText(line, new Point(640 - line.Width / 2, 446));
        }), 0, 0, 1280, 720, open: false);
        s.At(t + 0.4, () => s.ShowIcon(0));
        s.Tween(t + 0.5, 0.4, p => { end.Shown = p; s.ShowIcon(p); });
        s.Sound(t + 0.6, "bell");
        s.Length = t + 3.6;
        return s;

        Point Button()
        {
            var button = s.List!.TogetherButton;
            return button.TranslatePoint(new Point(button.ActualWidth / 2, button.ActualHeight * 0.55), s);
        }
    }

    private static void ShowIcon(this Stage s, double shown)
    {
        if (s.Tag is not Image image)
        {
            image = new Image { Source = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Unclose;component/Assets/Unclose.png")), Width = 190 };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            s.Tag = image;
            s.Put(image, 640 - 95, 124);
        }
        image.Opacity = shown;
    }

    // ---- The pictures ----

    private static void Pictures(string folder)
    {
        var s = Scene("It comes back, to the same place, with all its tabs", keys: true);
        s.Window(Props.FolderWindow(640, 430, "Holiday", "Photos", "Tickets"), 130, 74, 640, 430);
        s.ShowCard("Enamel", Done, Props.Folder, 1.5);
        Keep("1-back");

        s = Scene("Hold the shortcut to pick from the last ten", keys: true);
        Desk(s);
        s.ShowList("Enamel", Items, 1, 1.05);
        Keep("2-list");

        s = Scene("Closed three things in a row? Bring them back together", "\"Reopen these 3\" returns everything that was closed within the same minute");
        s.Window(Props.FolderWindow(640, 430, "Holiday", "Photos", "Tickets"), 90, 74, 640, 430);
        s.Window(Props.DocumentWindow(470, 420, "report.docx"), 560, 130, 470, 420);
        s.Window(Props.PlayerWindow(400, 260), 790, 300, 400, 260);
        s.ShowCard("Enamel", new(CardKind.Done, "Reopened 3 windows", null, "3 windows"), null, 1.4);
        Keep("3-together");

        s = Scene("Paper: a drawer of index cards", "Every kind of thing has a color of its own");
        s.ShowList("Paper", Items, 1, 1.05, x: 420, y: 296);
        s.ShowCard("Paper", DoneReport, Props.Document, 1.35);
        s.WordsAt = 420;
        Keep("4-paper");

        s = Scene("Reel: everything you closed is on the tape");
        s.ShowList("Reel", Items, 2, 1.25, x: 520, y: 270);
        s.ShowCard("Reel", Done, Props.Folder, 1.3);
        s.WordsAt = 470;
        Keep("5-reel");

        s = Scene("Neon: the shop sign at night");
        s.Dark = true;
        s.ShowList("Neon", Items, 0, 1.05, x: 400, y: 296);
        s.ShowCard("Neon", Done, Props.Folder, 1.5);
        Keep("6-neon");

        s = Scene("Eight themes, and only the settings you need");
        s.Put(Settings("Enamel", 0.82), 0, 0);
        Center(s);
        Keep("7-settings");

        s = Scene("Snow, the plain one", "The list stays on your computer. Unclose never goes online.");
        s.ShowList("Snow", Items, 3, 1.05, x: 420, y: 296);
        s.ShowCard("Snow", new(CardKind.Done, "Reopened budget 2027.xlsx", null, "budget 2027.xlsx", 1), Props.Sheet, 1.4);
        s.WordsAt = 420;
        Keep("8-snow");

        // For the README, without a desktop: every list and card, and the settings
        foreach (var theme in Themes.All)
        {
            var one = new Stage { Dark = theme.Name == "Neon" };
            one.ShowList(theme.Name, Items, 1, 1, x: 330, y: 300);
            one.ShowCard(theme.Name, Done, Props.Folder, 1.2);
            one.Step(0);
            Still(one);
            Stage.Save(one.Picture(0.75), Path.Combine(folder, "themes", theme.Name.ToLowerInvariant() + ".png"));
        }

        void Keep(string name) { Still(s); Stage.Save(s.Picture(1.5), Path.Combine(folder, name + ".png")); }
    }

    private static Stage Hero()
    {
        var s = new Stage();
        s.Window(Props.PlayerWindow(400, 260), 60, 330, 400, 260);
        s.Window(Props.DocumentWindow(470, 420, ""), 120, 190, 470, 420);
        s.Window(Props.FolderWindow(640, 430, "", "", ""), 200, 90, 640, 430);
        s.ShowIcon(1);
        var icon = (Image)s.Tag;
        icon.Width = 380;
        Canvas.SetLeft(icon, 830);
        Canvas.SetTop(icon, 190);
        return s;
    }

    private static Stage Scene(string title, string under = "", bool keys = false)
    {
        var s = new Stage();
        s.Say(0, title, under);
        if (keys) s.KeysShown(0, true);
        s.Begin();
        for (int i = 0; i < 30; i++) s.Step(1 / 60.0);
        return s;
    }

    /// <summary>Lets everything come to rest.</summary>
    private static void Still(Stage s) { for (int i = 0; i < 90; i++) s.Step(1 / 60.0); }

    private static void Desk(Stage s)
    {
        s.Window(Props.DocumentWindow(470, 420, "report.docx"), 90, 60, 470, 420);
        s.Window(Props.PlayerWindow(400, 260), 800, 200, 400, 260);
    }

    private static FrameworkElement Settings(string theme, double scale)
    {
        Skin.Use(Themes.Find(theme));
        var window = new SettingsWindow(new Settings { Theme = theme, Excluded = ["Player"] }, _ => { }, _ => true, _ => { }, _ => Task.FromResult(true)) { MaxHeight = double.PositiveInfinity };
        return Stage.Detach(window, scale);
    }

    private static void Center(Stage s)
    {
        var part = (FrameworkElement)((Canvas)s.Children[4]).Children[^1];
        part.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Canvas.SetLeft(part, 640 - part.DesiredSize.Width / 2);
        Canvas.SetTop(part, 14);
    }
}
