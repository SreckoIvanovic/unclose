using Unclose.Core;

namespace Unclose.Tests;

public class ThemeTests
{
    public static TheoryData<string> Names => [.. Themes.All.Select(t => t.Name)];

    [Theory, MemberData(nameof(Names))]
    public void Text_can_be_read_everywhere(string name)
    {
        var t = Themes.Find(name);
        (string Where, Rgb Text, Rgb On)[] pairs =
        [
            ("window", t.Text, t.Back), ("panel", t.Text, t.Panel), ("button", t.Text, t.Raised),
            ("quiet on the window", t.Quiet, t.Back), ("quiet on a panel", t.Quiet, t.Panel),
            ("chosen", t.OnFill, t.Fill), ("link", t.Accent, t.Back), ("link on a panel", t.Accent, t.Panel),
            ("board", t.Ink, t.Board), ("quiet on the board", t.InkQuiet, t.Board),
            ("picked", t.OnPick, t.Pick), ("quiet when picked", t.OnPickQuiet, t.Pick),
            .. t.Look == Look.Sign ? [("closed", t.OnShut, t.Shut)] : Array.Empty<(string, Rgb, Rgb)>(),
            .. t.Cards.Select((c, i) => ($"card {i}", t.OnCard, c)),
        ];
        Assert.All(pairs, p => Assert.True(p.Text.Contrast(p.On) >= 4.5, $"{name}, {p.Where}: {p.Text.Contrast(p.On):0.00}"));
    }

    [Theory, MemberData(nameof(Names))]
    public void What_is_chosen_stands_out(string name)
    {
        var t = Themes.Find(name);
        Assert.True(t.Fill.Contrast(t.Panel) >= 3, $"{name}, a switch that is on: {t.Fill.Contrast(t.Panel):0.00}");
        Assert.True(t.Accent.Contrast(t.Back) >= 3, $"{name}, the frame around the focus: {t.Accent.Contrast(t.Back):0.00}");
    }

    [Fact]
    public void Every_look_comes_in_two_themes()
    {
        Assert.Equal(8, Themes.All.Count);
        Assert.All(Themes.All.GroupBy(t => t.Look), look => Assert.Equal(2, look.Count()));
        Assert.Equal(8, Themes.All.Select(t => t.Name).Distinct().Count());
    }

    [Fact]
    public void An_unknown_theme_is_the_usual_one()
    {
        Assert.Same(Themes.Enamel, Themes.Find("Marble"));
        Assert.Same(Themes.Enamel, Themes.Find(null));
        Assert.Same(Themes.Neon, Themes.Find("neon"));
    }

    [Fact]
    public void Contrast_is_measured_like_everybody_does()
    {
        Assert.Equal(21, new Rgb(255, 255, 255).Contrast(new Rgb(0, 0, 0)), 1);
        Assert.Equal(4.54, Rgb.Parse("#767676").Contrast("#FFFFFF"), 2);
    }
}
