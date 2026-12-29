using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Unclose.Core;
using Unclose.Services;
using Unclose.UI;

namespace Unclose.Tests;

/// <summary>Draws every theme, so that a mistake in a template is found here and not on somebody's screen.</summary>
public class LookTests
{
    public static TheoryData<string> Names => [.. Themes.All.Select(t => t.Name)];

    private static readonly DateTime Now = DateTime.UtcNow;
    internal static readonly ClosedItem[] Items =
    [
        new() { Kind = ClosedKind.FolderWindow, Folders = [@"C:\Work\Documents", @"C:\Work\Invoices", @"C:\Work\Photos"], ClosedAt = Now.AddSeconds(-20) },
        new() { Kind = ClosedKind.Document, AppName = "Word", Document = @"C:\Work\report.docx", ClosedAt = Now.AddSeconds(-31) },
        new() { Kind = ClosedKind.StoreApp, AppName = "Calculator", ClosedAt = Now.AddSeconds(-44) },
        new() { Kind = ClosedKind.Document, AppName = "Excel", Document = @"C:\Work\budget 2027.xlsx", ClosedAt = Now.AddMinutes(-12) },
        new() { Kind = ClosedKind.Browser, AppName = "Firefox", ClosedAt = Now.AddMinutes(-48) },
        new() { Kind = ClosedKind.Program, AppName = "A program with a name that is far too long for one line of the list", ClosedAt = Now.AddHours(-3) },
        new() { Kind = ClosedKind.FolderTab, Folders = [@"C:\Work\Holiday"], ClosedAt = Now.AddDays(-1.2) },
    ];

    internal static readonly (string Name, CardMessage Message)[] Messages =
    [
        ("done", new(CardKind.Done, "Reopened Documents", "3 tabs", "Documents")),
        ("working", new(CardKind.Working, "Reopening report.docx", null, "report.docx", 1)),
        ("nothing", new(CardKind.Note, "Nothing to reopen yet")),
        ("gone", new(CardKind.Problem, "report.docx is no longer there", null, "report.docx", 1, Link: "Open its folder", OnLink: () => { })),
        ("long", new(CardKind.Done, "Reopened A program with a name that is far too long for one line", "I couldn't tell which file was open", "A program with a name that is far too long for one line", 2)),
        ("taken", new(CardKind.Note, "Another app is using Ctrl+Shift+T", "Pick a different shortcut", Link: "Open settings", OnLink: () => { })),
    ];

    [Fact]
    public void A_mouse_that_rests_below_the_list_selects_nothing()
    {
        var mouse = new ListWindow.RestingMouse();
        Native.Win32.GetCursorPos(out var here);
        Assert.False(mouse.Moved(here));
        Assert.True(mouse.Moved(new() { X = here.X + 1, Y = here.Y }));
        Assert.False(mouse.Moved(new() { X = here.X + 1, Y = here.Y }));
        Assert.True(mouse.Moved(here));
    }

    private static readonly Brush Desk = new SolidColorBrush(Color.FromRgb(0x8F, 0xA3, 0xAD));

    internal static CardFace Face(string theme, CardMessage message, params double[] steps)
    {
        Skin.Use(Themes.Find(theme));
        var face = CardFace.For(Skin.Current);
        face.Say(message);
        face.Enter();
        if (steps.Length == 0) face.Step(double.PositiveInfinity);
        foreach (double step in steps) for (double t = 0; t < step; t += 1 / 60.0) face.Step(1 / 60.0);
        return face;
    }

    [Theory, MemberData(nameof(Names))]
    public void Every_message_fits_on_the_card(string theme) => Ui.Run(() =>
    {
        foreach (var (name, message) in Messages)
        {
            var face = Face(theme, message);
            var picture = Ui.Draw(face, behind: Desk);
            Assert.InRange(picture.PixelWidth / 2, 150, 520);
            Assert.InRange(picture.PixelHeight / 2, 60, 260);
            Assert.False(face.Moving, $"{theme}, {name}: it does not come to rest");
            Ui.Keep(picture, $"card-{theme}-{name}");
        }
    });

    [Theory, MemberData(nameof(Names))]
    public void The_card_comes_and_goes_by_itself(string theme) => Ui.Run(() =>
    {
        var face = Face(theme, Messages[0].Message, 0.2);
        Assert.True(face.Moving);
        for (int i = 0; i < 60 * 12 && face.Moving; i++) face.Step(1 / 60.0);
        Assert.False(face.Moving, "It still moves after twelve seconds");
        face.Leave();
        for (int i = 0; i < 60 * 3 && face.Moving; i++) face.Step(1 / 60.0);
        Assert.False(face.Moving, "It never leaves");
    });

    internal static ListWindow List(string theme, IReadOnlyList<ClosedItem> items, int selected = 0)
    {
        Skin.Use(Themes.Find(theme));
        var window = new ListWindow(items, _ => { }, _ => { });
        window.Select(selected);
        return window;
    }

    /// <summary>The content of a window, drawn without showing the window.</summary>
    internal static RenderTargetBitmap DrawInside(Window window, Brush? behind = null, double scale = 2)
    {
        var content = (FrameworkElement)window.Content;
        window.Content = null;
        var frame = new Border { Child = content, Resources = window.Resources };
        foreach (var p in new[] { Control.FontFamilyProperty, Control.FontSizeProperty, Control.ForegroundProperty }) frame.SetValue(p, window.GetValue(p));
        frame.UseLayoutRounding = true;
        frame.Background = window.Background;
        if (window is ListWindow list) { Ui.Draw(frame, 1); list.ShowTape(); }
        return Ui.Draw(frame, scale, behind);
    }

    [Theory, MemberData(nameof(Names))]
    public void The_list_shows_everything(string theme) => Ui.Run(() =>
    {
        foreach (int selected in new[] { 0, 3 })
        {
            var picture = DrawInside(List(theme, Items, selected), Desk);
            Assert.InRange(picture.PixelHeight / 2, 240, 760);
            Ui.Keep(picture, $"list-{theme}-{selected}");
        }
        Ui.Keep(DrawInside(List(theme, []), Desk), $"list-{theme}-empty");
    });

    [Theory, MemberData(nameof(Names))]
    public void The_settings_fit_on_a_small_screen(string theme) => Ui.Run(() =>
    {
        Skin.Use(Themes.Find(theme));
        var window = new SettingsWindow(new Settings { Theme = theme }, _ => { }, _ => true, _ => { }, _ => Task.FromResult(false)) { MaxHeight = double.PositiveInfinity };
        var picture = DrawInside(window);
        Assert.InRange(picture.PixelHeight / 2, 400, 700);
        Assert.InRange(picture.PixelWidth / 2, 600, 900);
        Ui.Keep(picture, $"settings-{theme}");
        Ui.Keep(DrawInside(new WelcomeWindow("Ctrl+Shift+T", cameBack: false)), $"welcome-{theme}");
        Ui.Keep(DrawInside(new WelcomeWindow("Ctrl+Shift+T", cameBack: true)), $"welcome-back-{theme}");
    });

    private static void With(double textScale, bool contrast, Action check) => Ui.Run(() =>
    {
        (Skin.TextScale, Skin.PretendContrast) = (textScale, contrast);
        try { check(); }
        finally { (Skin.TextScale, Skin.PretendContrast, Skin.PretendRoom) = (1, null, null); Skin.Use(Themes.Enamel); }
    });

    [Theory, MemberData(nameof(Names))]
    public void The_largest_text_still_fits_on_the_screen(string theme) => With(2.25, false, () =>
    {
        var room = new Size(1024, 720); // about the smallest screen that Windows 11 still runs on
        Skin.PretendRoom = room;
        var many = Enumerable.Range(0, 10).Select(i => Items[i % Items.Length] with { Id = Guid.NewGuid() }).ToList();
        var list = DrawInside(List(theme, many), Desk, scale: 1);
        Ui.Keep(list, $"large-list-{theme}");
        Assert.True(list.PixelWidth <= room.Width + 1 && list.PixelHeight <= room.Height + 1, $"The list is {list.PixelWidth} x {list.PixelHeight}, the screen {room.Width} x {room.Height}");
        foreach (var (name, message) in Messages)
        {
            var face = Face(theme, message);
            Skin.Scale(face);
            var card = Ui.Draw(face, 1, Desk);
            Assert.True(card.PixelWidth <= room.Width && card.PixelHeight <= room.Height / 1.5, $"The card '{name}' is {card.PixelWidth} x {card.PixelHeight}");
            if (name == "long") Ui.Keep(card, $"large-card-{theme}");
        }
        // The settings may scroll, but only down
        Skin.Use(Themes.Find(theme));
        var settings = DrawInside(new SettingsWindow(new Settings { Theme = theme }, _ => { }, _ => true, _ => { }, _ => Task.FromResult(false)) { MaxHeight = double.PositiveInfinity }, scale: 1);
        Ui.Keep(settings, $"large-settings-{theme}");
        Assert.True(settings.PixelWidth <= room.Width - 34, $"The settings are {settings.PixelWidth} wide, the screen {room.Width}");
    });

    [Fact]
    public void A_contrast_theme_of_Windows_comes_first() => With(1, true, () =>
    {
        Skin.Use(Themes.Neon);
        Assert.Equal("Windows", Skin.Current.Name);
        Assert.Equal("Neon", Skin.Chosen.Name);
        Assert.Equal(SystemColors.WindowColor, ((SolidColorBrush)Application.Current.Resources["Board"]).Color);
        foreach (var (name, message) in Messages) Ui.Keep(Ui.Draw(Face("Neon", message), behind: Desk), $"contrast-card-{name}");
        Ui.Keep(DrawInside(List("Neon", Items, 2), Desk), "contrast-list");
        Ui.Keep(DrawInside(new SettingsWindow(new Settings(), _ => { }, _ => true, _ => { }, _ => Task.FromResult(true))), "contrast-settings");
    });

    /// <summary>What a screen reader says about everything the Tab and arrow keys can reach.</summary>
    [Fact]
    public void Everything_has_a_name() => Ui.Run(() =>
    {
        foreach (var window in new Window[]
        {
            new SettingsWindow(new Settings(), _ => { }, _ => true, _ => { }, _ => Task.FromResult(false)),
            new WelcomeWindow("Ctrl+Shift+T", cameBack: true), new WatchWindow([]), List("Paper", Items), List("Reel", Items),
        })
        {
            var content = (FrameworkElement)window.Content;
            DrawInside(window, scale: 1);
            var all = Everything(content).OfType<Control>().Where(c => c is { Focusable: true, IsVisible: true } && c is not (ScrollViewer or ContextMenu)).ToList();
            Assert.NotEmpty(all.Where(_ => window is not WatchWindow).DefaultIfEmpty());
            foreach (var c in all)
                Assert.False(string.IsNullOrWhiteSpace(System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(c)?.GetName()), $"{window.GetType().Name}: a {c.GetType().Name} '{c.Name}' has no name");
        }

        static IEnumerable<DependencyObject> Everything(DependencyObject from)
        {
            yield return from;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(from); i++)
                foreach (var x in Everything(VisualTreeHelper.GetChild(from, i))) yield return x;
        }
    });
}
