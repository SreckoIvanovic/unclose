using Unclose.Core;

namespace Unclose.Tests;

public sealed class CommandLineTests
{
    [Theory]
    [InlineData("notepad.exe", new[] { "notepad.exe" })]
    [InlineData("\"C:\\Program Files\\App\\app.exe\" \"C:\\My files\\a b.txt\" -x", new[] { "C:\\Program Files\\App\\app.exe", "C:\\My files\\a b.txt", "-x" })]
    [InlineData("\"C:\\a.exe\"  \"C:\\dir\\\\\" next", new[] { "C:\\a.exe", "C:\\dir\\", "next" })]
    [InlineData("a.exe \"say \\\"hi\\\"\" --p=\"one two\"", new[] { "a.exe", "say \"hi\"", "--p=one two" })]
    [InlineData("a.exe \"\" x", new[] { "a.exe", "", "x" })]
    [InlineData("  ", new string[0])]
    [InlineData(null, new string[0])]
    public void Splits_like_Windows(string? line, string[] expected) => Assert.Equal(expected, CommandLine.Split(line));

    [Theory]
    [InlineData("plain")]
    [InlineData("two words")]
    [InlineData("C:\\ends with\\")]
    [InlineData("a \"quoted\" word")]
    [InlineData("back\\\"slash")]
    [InlineData("")]
    public void A_quoted_argument_survives(string arg) =>
        Assert.Equal(["x.exe", arg, "end"], CommandLine.Split("x.exe " + CommandLine.Quote(arg) + " end"));

    [Theory]
    [InlineData("\"C:\\np.exe\" \"C:\\Docs\\report.txt\"", "*report.txt - Notepad++", "C:\\Docs\\report.txt")]
    [InlineData("\"C:\\w.exe\" /n \"C:\\Docs\\my report.docx\" /o", "my report - Word", "C:\\Docs\\my report.docx")]
    [InlineData("\"C:\\w.exe\" \"C:\\Docs\\report.docx\"", "report.docx - Word", "C:\\Docs\\report.docx")]
    [InlineData("\"C:\\v.exe\" \"C:\\a.mp4\" \"C:\\b.mp4\"", "b.mp4 - Player", "C:\\b.mp4")]
    [InlineData("\"C:\\np.exe\" \"\\\\server\\share\\plan.txt\"", "plan.txt - Editor", "\\\\server\\share\\plan.txt")]
    public void Finds_the_document_when_the_title_agrees(string line, string title, string expected) =>
        Assert.Equal(expected, CommandLine.FindDocument(line, title));

    [Theory]
    [InlineData("\"C:\\np.exe\" \"C:\\Docs\\report.txt\"", "other.txt - Notepad++")]   // another file was opened later
    [InlineData("\"C:\\np.exe\" \"C:\\Docs\\report.txt\"", "Notepad++")]
    [InlineData("\"C:\\np.exe\" \"C:\\Docs\\report.txt\"", "report.docx - Editor")]     // same name, different file
    [InlineData("\"C:\\np.exe\" \"C:\\Docs\\port.txt\"", "report.txt - Editor")]
    [InlineData("\"C:\\np.exe\" report.txt", "report.txt - Editor")]                    // relative: relative to what?
    [InlineData("\"C:\\w.exe\" -Embedding", "Document1 - Word")]
    [InlineData("\"C:\\w.exe\" /automation -ServerName:App.X", "App")]
    [InlineData("\"C:\\c.exe\" --type=renderer", "renderer")]
    [InlineData("\"C:\\np.exe\"", "report.txt - Notepad++")]
    [InlineData(null, null)]
    public void Prefers_no_document_to_a_wrong_one(string? line, string? title) => Assert.Null(CommandLine.FindDocument(line, title));

    [Fact]
    public void Knows_whether_a_file_was_opened_at_all()
    {
        Assert.True(CommandLine.StartedWithFile("\"C:\\np.exe\" \"C:\\Docs\\report.txt\""));
        Assert.False(CommandLine.StartedWithFile("\"C:\\np.exe\" --new-window"));
    }
}
