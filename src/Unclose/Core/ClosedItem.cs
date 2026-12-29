using System.Text.Json.Serialization;

namespace Unclose.Core;

[JsonConverter(typeof(JsonStringEnumConverter<ClosedKind>))]
public enum ClosedKind { Program, StoreApp, Document, FolderTab, FolderWindow, Browser }

/// <summary>A rectangle in physical pixels.</summary>
public readonly record struct PixelRect(int Left, int Top, int Right, int Bottom)
{
    [JsonIgnore] public int Width => Right - Left;
    [JsonIgnore] public int Height => Bottom - Top;
    [JsonIgnore] public bool IsEmpty => Width <= 0 || Height <= 0;

    public long OverlapWith(PixelRect o)
    {
        long w = Math.Min(Right, o.Right) - Math.Max(Left, o.Left), h = Math.Min(Bottom, o.Bottom) - Math.Max(Top, o.Top);
        return w > 0 && h > 0 ? w * h : 0;
    }
}

/// <summary>Where a window was. Bounds are those of the normal, not maximized window.</summary>
public sealed record WindowPlace(PixelRect Bounds, bool Maximized);

/// <summary>
/// Everything needed to bring a closed window back. It is put together while the window is alive,
/// because once it is gone there is nobody left to ask. Window titles are never part of it.
/// </summary>
public sealed record ClosedItem
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public ClosedKind Kind { get; init; }

    /// <summary>The program's name for people, e.g. "Word".</summary>
    public string AppName { get; init; } = "";
    public string? ExePath { get; init; }

    /// <summary>The app's identity in the Start menu. Store apps are started by it.</summary>
    public string? AppId { get; init; }

    /// <summary>Only arguments known to be harmless, such as a browser profile. Never the program's whole command line.</summary>
    public string? Arguments { get; init; }

    /// <summary>Full path (or OneDrive address) of the document that was open.</summary>
    public string? Document { get; init; }

    /// <summary>True when the program had been started with a file, but it is not certain which one was open at the end.</summary>
    public bool DocumentUnknown { get; init; }

    /// <summary>It ran with administrator rights. It gets them again, but only after Windows has asked the person.</summary>
    public bool AsAdministrator { get; init; }

    /// <summary>Folders open in the File Explorer window; one for a single tab.</summary>
    public IReadOnlyList<string> Folders { get; init; } = [];
    public int ActiveFolder { get; init; }

    public WindowPlace? Place { get; init; }
    public DateTime OpenedAt { get; init; }
    public DateTime ClosedAt { get; init; }

    /// <summary>The File Explorer window a tab was closed in. Means nothing after a restart, so it is not saved.</summary>
    [JsonIgnore] public long HostWindow { get; init; }

    /// <summary>True when both would bring back the same thing.</summary>
    public bool SameThingAs(ClosedItem o) =>
        Kind == o.Kind && AsAdministrator == o.AsAdministrator && Same(ExePath, o.ExePath) && Same(AppId, o.AppId) && Same(Arguments, o.Arguments) && Same(Document, o.Document) &&
        Folders.Count == o.Folders.Count && Folders.Zip(o.Folders).All(p => Same(p.First, p.Second));

    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
