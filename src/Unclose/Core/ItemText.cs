using System.IO;

namespace Unclose.Core;

/// <summary>How closed things are written on the screen.</summary>
public static class ItemText
{
    /// <summary>"report.docx", "Documents", "Spotify"</summary>
    public static string Name(ClosedItem i) => i switch
    {
        { Document: { } d } => FileName(d),
        { Folders.Count: > 0 } => FolderNames.Short(i.Folders[Math.Clamp(i.ActiveFolder, 0, i.Folders.Count - 1)]),
        _ => i.AppName,
    };

    /// <summary>The second, quieter line in the list.</summary>
    public static string Detail(ClosedItem i) => i switch
    {
        { Kind: ClosedKind.FolderTab } => "Tab in File Explorer",
        { Folders.Count: > 1 } => $"File Explorer, {i.Folders.Count} tabs",
        { Folders.Count: 1 } => "File Explorer",
        { Kind: ClosedKind.Browser } => "Browser window",
        { AsAdministrator: true } => (i.Document == null ? "Program" : i.AppName) + ", as administrator",
        { Document: not null } => i.AppName,
        _ => "Program",
    };

    public static string Reopened(ClosedItem i) => "Reopened " + Name(i);

    /// <summary>What to add on the card after reopening, or null when there is nothing worth adding.</summary>
    public static string? ReopenedDetail(ClosedItem i) => i switch
    {
        { Folders.Count: > 1 } => $"{i.Folders.Count} tabs",
        { DocumentUnknown: true } => "I couldn't tell which file was open",
        { AsAdministrator: true } => "As administrator",
        { Document: not null } => i.AppName,
        _ => null,
    };

    /// <summary>Which of the four colors its card has in the drawer.</summary>
    public static int Drawer(ClosedItem i) => i switch
    {
        { Folders.Count: > 0 } => 0,
        { Document: not null } => 1,
        { Kind: ClosedKind.Browser } => 3,
        _ => 2,
    };

    /// <summary>After several things at once: how many are back, and what became of the others.</summary>
    public static (string Heading, string? Detail) ReopenedTogether(int back, int all) =>
        (back == 0 ? $"Couldn't reopen these {all}" : $"Reopened {back} {(back == 1 ? "window" : "windows")}",
         back == all ? null : back == 0 ? "They are still on the list" : $"{all - back} of {all} couldn't be reopened");

    public static string Ago(TimeSpan t) => t switch
    {
        { TotalSeconds: < 60 } => "just now",
        { TotalMinutes: < 60 } => $"{(int)t.TotalMinutes} min ago",
        { TotalHours: < 24 } => $"{(int)t.TotalHours} h ago",
        { TotalDays: < 2 } => "yesterday",
        _ => $"{(int)t.TotalDays} days ago",
    };

    /// <summary>The same on the counter of a tape: how far back it is. "-0:05" is five minutes, "-1 d" is a day.</summary>
    public static string Counter(TimeSpan t) => t.TotalDays >= 1 ? $"-{(int)t.TotalDays} d" : t.TotalMinutes < 1 ? "0:00" : $"-{(int)t.TotalHours}:{t.Minutes:00}";

    private static string FileName(string document)
    {
        string name = document.Contains("://") ? Uri.UnescapeDataString(document[(document.LastIndexOf('/') + 1)..]) : Path.GetFileName(document);
        return name.Length > 0 ? name : document;
    }
}
