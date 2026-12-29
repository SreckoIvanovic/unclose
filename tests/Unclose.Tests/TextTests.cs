using Unclose.Core;

namespace Unclose.Tests;

public sealed class ShortcutTests
{
    [Theory]
    [InlineData("Ctrl+Shift+T", "Ctrl+Shift+T")]
    [InlineData("shift + ctrl + t", "Ctrl+Shift+T")]
    [InlineData("Win+Shift+Z", "Shift+Win+Z")]
    [InlineData("ctrl+alt+f12", "Ctrl+Alt+F12")]
    [InlineData("Ctrl+Delete", "Ctrl+Delete")]
    public void Reads_and_writes(string text, string expected) => Assert.Equal(expected, Shortcut.Parse(text)!.ToString());

    [Theory]
    [InlineData("T")]            // would take the letter from every program
    [InlineData("Shift+T")]      // the same, for capitals
    [InlineData("Ctrl+Shift")]
    [InlineData("Ctrl+T+Z")]
    [InlineData("Ctrl+Banana")]
    [InlineData("Ctrl+F25")]
    [InlineData("")]
    [InlineData(null)]
    public void Refuses_what_cannot_work(string? text) => Assert.Null(Shortcut.Parse(text));

    [Fact]
    public void Knows_the_key_codes()
    {
        Assert.Equal('T', Shortcut.Parse(Shortcut.Default)!.Key);
        Assert.Equal(0x70, Shortcut.Parse("Ctrl+F1")!.Key);
        Assert.Equal(0x87, Shortcut.Parse("Ctrl+F24")!.Key);
        Assert.Null(Shortcut.KeyName(0x10)); // Shift on its own
    }
}

public sealed class ItemTextTests
{
    private static readonly ClosedItem Folders = new() { Kind = ClosedKind.FolderWindow, AppName = "File Explorer", Folders = [@"C:\Users\me\Pictures", @"C:\Users\me\Documents", @"D:\"], ActiveFolder = 1 };

    [Fact]
    public void Folders_go_by_the_tab_that_was_in_front()
    {
        Assert.Equal("Reopened Documents", ItemText.Reopened(Folders));
        Assert.Equal("3 tabs", ItemText.ReopenedDetail(Folders));
        Assert.Equal("File Explorer, 3 tabs", ItemText.Detail(Folders));
        Assert.Equal("Tab in File Explorer", ItemText.Detail(Folders with { Kind = ClosedKind.FolderTab, Folders = [@"D:\"] }));
    }

    [Fact]
    public void An_unlikely_index_does_no_harm() => Assert.Equal("D:", ItemText.Name(Folders with { ActiveFolder = 99 }));

    [Theory]
    [InlineData(@"C:\", "C:")]
    [InlineData(@"C:\Users\me\", "me")]
    [InlineData(@"\\server\share", "share")]
    [InlineData("::{20D04FE0-3AEA-1069-A2D8-08002B30309D}", "This PC")]
    [InlineData("::{00000000-0000-0000-0000-000000000000}", "File Explorer")]
    public void Folder_names(string path, string expected) => Assert.Equal(expected, FolderNames.Short(path));

    [Fact]
    public void Documents_and_programs()
    {
        var word = new ClosedItem { Kind = ClosedKind.Document, AppName = "Word", Document = @"C:\Docs\report.docx" };
        Assert.Equal("Reopened report.docx", ItemText.Reopened(word));
        Assert.Equal("Word", ItemText.ReopenedDetail(word));
        Assert.Equal("my plan.docx", ItemText.Name(word with { Document = "https://d.docs.live.net/1/my%20plan.docx" }));

        var editor = new ClosedItem { Kind = ClosedKind.Program, AppName = "Notepad++", DocumentUnknown = true };
        Assert.Equal("Reopened Notepad++", ItemText.Reopened(editor));
        Assert.Equal("I couldn't tell which file was open", ItemText.ReopenedDetail(editor));
        Assert.Null(ItemText.ReopenedDetail(editor with { DocumentUnknown = false }));
    }

    [Theory]
    [InlineData(5, "just now")]
    [InlineData(61, "1 min ago")]
    [InlineData(3599, "59 min ago")]
    [InlineData(7300, "2 h ago")]
    [InlineData(100000, "yesterday")]
    [InlineData(400000, "4 days ago")]
    public void How_long_ago(int seconds, string expected) => Assert.Equal(expected, ItemText.Ago(TimeSpan.FromSeconds(seconds)));

    [Theory]
    [InlineData(3, 3, "Reopened 3 windows", null)]
    [InlineData(1, 3, "Reopened 1 window", "2 of 3 couldn't be reopened")]
    [InlineData(0, 2, "Couldn't reopen these 2", "They are still on the list")]
    public void Several_at_once(int back, int all, string heading, string? detail) => Assert.Equal((heading, detail), ItemText.ReopenedTogether(back, all));

    [Theory]
    [InlineData(20, "0:00")]
    [InlineData(5 * 60, "-0:05")]
    [InlineData(3 * 3600 + 60, "-3:01")]
    [InlineData(50 * 3600, "-2 d")]
    public void How_far_back_on_the_tape(int seconds, string counter) => Assert.Equal(counter, ItemText.Counter(TimeSpan.FromSeconds(seconds)));

    [Fact]
    public void Administrator_rights_are_mentioned()
    {
        var program = new ClosedItem { Kind = ClosedKind.Program, AppName = "Notepad++", AsAdministrator = true };
        Assert.Equal("Program, as administrator", ItemText.Detail(program));
        Assert.Equal("As administrator", ItemText.ReopenedDetail(program));
        var file = program with { Kind = ClosedKind.Document, Document = @"C:\Users\me\hosts.txt" };
        Assert.Equal("Notepad++, as administrator", ItemText.Detail(file));
        Assert.False(program.SameThingAs(program with { AsAdministrator = false }));
    }
}
