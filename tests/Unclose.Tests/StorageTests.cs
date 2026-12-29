using System.IO;
using Unclose.Core;
using Unclose.Services;

namespace Unclose.Tests;

/// <summary>Every test uses its own temporary folder, never the real settings of the person running them.</summary>
public sealed class StorageTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "Unclose.Tests", Guid.NewGuid().ToString("N"));
    private string FilePath => Path.Combine(_dir, "file.json");

    public StorageTests() => Directory.CreateDirectory(AppFolder.Dir = _dir);
    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void Missing_file_means_defaults()
    {
        var s = Settings.Load(FilePath);

        Assert.Equal("Ctrl+Shift+T", s.Shortcut);
        Assert.Equal(25, s.Remember);
        Assert.True(s.KeepAfterRestart);
        Assert.Equal("Enamel", s.Theme);
        Assert.Contains("Code", s.OwnShortcut);
        Assert.False(File.Exists(FilePath));
    }

    [Fact]
    public void Settings_are_read_back()
    {
        JsonFile.Write(FilePath, new Settings { Shortcut = "Win+Shift+Z", Remember = 50, Excluded = ["Čitač"], OwnShortcut = [], ShowCard = false });

        var s = Settings.Load(FilePath);

        Assert.Equal("Win+Shift+Z", s.Shortcut);
        Assert.Equal(50, s.Remember);
        Assert.Equal(["Čitač"], s.Excluded);
        Assert.Empty(s.OwnShortcut);
        Assert.False(s.ShowCard);
    }

    [Fact]
    public void Strange_values_are_put_right()
    {
        File.WriteAllText(FilePath, """{ "Remember": -5, "Excluded": null, "OwnShortcut": null, "Shortcut": null, "Theme": "Marble", "FromANewerVersion": 1 }""");

        var s = Settings.Load(FilePath);

        Assert.Equal(1, s.Remember);
        Assert.Empty(s.Excluded);
        Assert.NotEmpty(s.OwnShortcut);
        Assert.Equal(Shortcut.Default, s.Shortcut);
        Assert.Equal("Enamel", s.Theme);
    }

    [Theory]
    [InlineData("")]
    [InlineData("""{ "Remember": 50 """)]
    public void A_typo_is_kept_as_a_copy(string typo)
    {
        File.WriteAllText(FilePath, typo);

        Assert.Equal(25, Settings.Load(FilePath).Remember);
        JsonFile.Write(FilePath, new Settings());

        Assert.Equal(typo, File.ReadAllText(JsonFile.InvalidCopyPath(FilePath)));
    }

    [Fact]
    public void The_closed_list_survives_a_restart()
    {
        var item = new ClosedItem
        {
            Kind = ClosedKind.FolderWindow, AppName = "File Explorer", Folders = [@"C:\Muzika", @"C:\Čaj"], ActiveFolder = 1,
            Place = new WindowPlace(new PixelRect(-8, 0, 900, 700), true), ClosedAt = DateTime.UtcNow, HostWindow = 1234,
        };
        JsonFile.Write(FilePath, new List<ClosedItem> { item });

        var back = Assert.Single(JsonFile.Read<List<ClosedItem>>(FilePath)!);

        Assert.True(back.SameThingAs(item));
        Assert.Equal(item.Place, back.Place);
        Assert.Equal(item.ClosedAt, back.ClosedAt);
        Assert.Equal(1, back.ActiveFolder);
        Assert.Equal(0, back.HostWindow); // a window handle means nothing later
    }

    [Fact]
    public void The_log_does_not_repeat_what_an_error_says()
    {
        Log.Error("Reading", new IOException(@"C:\Users\me\secret plan.docx is in use"));

        Assert.DoesNotContain("secret", File.ReadAllText(AppFolder.Log));
    }
}
