using Unclose.Core;

namespace Unclose.Tests;

public sealed class WindowFilterTests
{
    private static readonly WindowFacts Normal = new("Notepad", HasTitle: true, HasOwner: false, IsVisible: true, IsCloaked: false,
        IsToolWindow: false, NeverTakesFocus: false, IsForcedOnTaskbar: false, IsChild: false, Width: 800, Height: 600);

    [Fact]
    public void A_normal_window_counts() => Assert.Null(WindowFilter.WhyNot(Normal));

    [Fact]
    public void Everything_else_does_not()
    {
        Assert.Equal("dialog", WindowFilter.WhyNot(Normal with { HasOwner = true }));
        Assert.Equal("dialog", WindowFilter.WhyNot(Normal with { HasOwner = true, OwnerIsVisible = true, IsForcedOnTaskbar = true }));
        Assert.Equal("no title", WindowFilter.WhyNot(Normal with { HasTitle = false }));
        Assert.Equal("not visible", WindowFilter.WhyNot(Normal with { IsVisible = false }));
        Assert.Equal("hidden by Windows", WindowFilter.WhyNot(Normal with { IsCloaked = true }));
        Assert.Equal("helper window", WindowFilter.WhyNot(Normal with { IsToolWindow = true }));
        Assert.Equal("overlay", WindowFilter.WhyNot(Normal with { NeverTakesFocus = true }));
        Assert.Equal("too small", WindowFilter.WhyNot(Normal with { Width = 1, Height = 1 }));
        Assert.Equal("part of another window", WindowFilter.WhyNot(Normal with { IsChild = true }));
        Assert.Equal("part of Windows", WindowFilter.WhyNot(Normal with { ClassName = "Shell_TrayWnd" }));
    }

    [Fact]
    public void A_window_that_asks_for_a_taskbar_button_counts_even_with_an_owner() =>
        Assert.Null(WindowFilter.WhyNot(Normal with { HasOwner = true, IsToolWindow = true, IsForcedOnTaskbar = true }));
}

public sealed class CloseRulesTests
{
    private static readonly CloseFacts Closed = new() { Lifetime = TimeSpan.FromMinutes(5), JustUsed = true };

    [Fact]
    public void A_closed_window_is_kept()
    {
        Assert.Null(CloseRules.WhyNot(Closed));
        Assert.Null(CloseRules.WhyNot(Closed with { JustUsed = false })); // closed from the taskbar
    }

    [Fact]
    public void A_window_that_hid_itself_counts_only_right_after_it_was_used()
    {
        Assert.Null(CloseRules.WhyNot(Closed with { OnlyHidden = true }));
        Assert.NotNull(CloseRules.WhyNot(Closed with { OnlyHidden = true, JustUsed = false }));
        Assert.NotNull(CloseRules.WhyNot(Closed with { OnlyHidden = true, MovedToOtherDesktop = true }));
    }

    [Fact]
    public void A_splash_screen_is_not_kept()
    {
        Assert.NotNull(CloseRules.WhyNot(Closed with { Lifetime = TimeSpan.FromSeconds(1) }));
        Assert.NotNull(CloseRules.WhyNot(Closed with { Lifetime = TimeSpan.FromSeconds(8), GaveWayToAnother = true }));
        Assert.NotNull(CloseRules.WhyNot(Closed with { Lifetime = TimeSpan.FromSeconds(40), GaveWayToAnother = true, NoCloseButton = true }));
    }

    [Fact]
    public void An_old_window_is_kept_even_if_another_just_opened() =>
        Assert.Null(CloseRules.WhyNot(Closed with { GaveWayToAnother = true }));

    [Fact]
    public void A_window_without_an_X_is_kept_when_no_other_follows() => Assert.Null(CloseRules.WhyNot(Closed with { NoCloseButton = true }));

    [Fact]
    public void Nothing_is_kept_while_shutting_down_or_paused()
    {
        Assert.NotNull(CloseRules.WhyNot(Closed with { WindowsIsShuttingDown = true }));
        Assert.NotNull(CloseRules.WhyNot(Closed with { Paused = true }));
        Assert.NotNull(CloseRules.WhyNot(Closed with { Excluded = true }));
    }
}

public sealed class ProgramRulesTests
{
    [Theory]
    [InlineData(@"C:\Program Files\LibreOffice\program\soffice.bin", @"C:\Program Files\LibreOffice\program\soffice.exe")]
    [InlineData(@"C:\Steam\bin\cef\cef.win64\steamwebhelper.exe", @"C:\Steam\steam.exe")]
    [InlineData(@"C:\Other\steamwebhelper.exe", @"C:\Other\steamwebhelper.exe")] // nothing above it
    [InlineData(@"C:\Tools\viewer.bin", @"C:\Tools\viewer.bin")] // nothing next to it
    [InlineData(@"C:\Tools\viewer.exe", @"C:\Tools\viewer.exe")]
    [InlineData("", "")]
    [InlineData(null, null)]
    public void The_file_that_starts_a_program(string? windowOf, string? starter) => Assert.Equal(starter, ProgramRules.StarterOf(windowOf,
        f => f is @"C:\Program Files\LibreOffice\program\soffice.exe" or @"C:\Steam\steam.exe"));

    [Fact]
    public void Windows_would_ask_what_to_open_it_with() => Assert.NotNull(ProgramRules.WhyNotReopen(@"C:\Tools\viewer.bin"));

    [Theory]
    [InlineData(@"C:\Windows\System32\msiexec.exe")]
    [InlineData(@"C:\Downloads\vlc-setup.exe")]
    [InlineData(@"C:\Downloads\Setup_1.2.exe")]
    [InlineData(@"C:\Downloads\AppInstaller.exe")]
    [InlineData(@"C:\Apps\unins000.exe")]
    [InlineData(@"C:\Users\me\AppData\Local\Temp\x\tool.exe")]
    [InlineData(@"C:\Java\bin\javaw.exe")]
    [InlineData("")]
    [InlineData(null)]
    public void Never_reopened(string? exe) => Assert.NotNull(ProgramRules.WhyNotReopen(exe, @"C:\Users\me\AppData\Local\Temp\"));

    [Theory]
    [InlineData(@"C:\Windows\System32\notepad.exe")]
    [InlineData(@"C:\Program Files\Microsoft Office\root\Office16\WINWORD.EXE")]
    [InlineData(@"C:\Apps\Settings.exe")]
    [InlineData(@"C:\Users\me\AppData\Local\Discord\app-1.0.9\Discord.exe")]
    public void Reopened(string exe) => Assert.Null(ProgramRules.WhyNotReopen(exe, @"C:\Users\me\AppData\Local\Temp\"));

    [Fact]
    public void Names_match_with_or_without_the_extension_and_in_any_case()
    {
        Assert.True(ProgramRules.Matches(["Code"], @"C:\x\code.EXE"));
        Assert.True(ProgramRules.Matches([" spotify.exe "], @"C:\x\Spotify.exe"));
        Assert.False(ProgramRules.Matches(["Code"], @"C:\x\Code - Insiders.exe"));
        Assert.False(ProgramRules.Matches([""], null));
    }

    [Fact]
    public void Browsers_with_different_data_folders_are_kept_apart()
    {
        Assert.Equal(@"C:\My test", ProgramRules.DataFolder("\"C:\\chrome.exe\" \"--user-data-dir=C:\\My test\" --x"));
        Assert.Equal("", ProgramRules.DataFolder("\"C:\\chrome.exe\" --profile-directory=Default", null));
    }

    [Fact]
    public void Only_the_profile_survives_from_a_browser_command_line()
    {
        Assert.Equal("\"--profile-directory=Profile 1\"",
            ProgramRules.ProfileArguments("\"C:\\chrome.exe\" --profile-directory=\"Profile 1\" --remote-debugging-port=9 https://example.com"));
        Assert.Null(ProgramRules.ProfileArguments("\"C:\\chrome.exe\" https://example.com --incognito"));
    }
}

public sealed class ScreenFitTests
{
    private static readonly PixelRect Main = new(0, 0, 1920, 1040);
    private static readonly PixelRect Second = new(1920, 0, 3840, 1080);

    [Fact]
    public void A_window_on_a_screen_does_not_move()
    {
        var w = new PixelRect(100, 100, 900, 700);
        Assert.Equal(w, ScreenFit.Fit(w, [Main]));
        var overTheEdge = new PixelRect(-300, 200, 500, 900);
        Assert.Equal(overTheEdge, ScreenFit.Fit(overTheEdge, [Main]));
        var snapped = new PixelRect(-8, 0, 968, 1048);
        Assert.Equal(snapped, ScreenFit.Fit(snapped, [Main]));
    }

    [Fact]
    public void A_window_from_a_missing_screen_moves_to_the_nearest_one()
    {
        var w = new PixelRect(2500, 100, 3300, 700);
        Assert.Equal(w, ScreenFit.Fit(w, [Main, Second]));
        Assert.Equal(new PixelRect(1120, 100, 1920, 700), ScreenFit.Fit(w, [Main]));
    }

    [Fact]
    public void A_window_bigger_than_the_screen_is_made_smaller() =>
        Assert.Equal(Main, ScreenFit.Fit(new PixelRect(5000, 5000, 9000, 9000), [Main]));

    [Fact]
    public void A_title_bar_above_the_screen_is_brought_down() =>
        Assert.Equal(0, ScreenFit.Fit(new PixelRect(100, -500, 900, 300), [Main]).Top);
}
