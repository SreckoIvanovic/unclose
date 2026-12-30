namespace Unclose.Core;

/// <summary>What is known at the moment a window goes away.</summary>
public sealed record CloseFacts
{
    public required TimeSpan Lifetime { get; init; }

    /// <summary>The window still exists, it is just not on the screen any more.</summary>
    public bool OnlyHidden { get; init; }

    /// <summary>The window was in use at that moment or just before it.</summary>
    public bool JustUsed { get; init; }
    public bool MovedToOtherDesktop { get; init; }

    /// <summary>A short-lived window went away just as the same program showed another one: a splash or sign-in window.</summary>
    public bool GaveWayToAnother { get; init; }

    /// <summary>There was no X on the window, as on a splash screen.</summary>
    public bool NoCloseButton { get; init; }
    public bool WindowsIsShuttingDown { get; init; }
    public bool Paused { get; init; }
    public bool Excluded { get; init; }
}

/// <summary>Decides whether a window that went away counts as closed by the person.</summary>
public static class CloseRules
{
    public static readonly TimeSpan ShortestLife = TimeSpan.FromSeconds(1.5);

    /// <summary>
    /// A splash or sign-in window lives at most this long; after that, two windows are just two windows.
    /// One without an X can take as long as it wants, nobody closed it: GIMP needs half a minute on a slow computer.
    /// </summary>
    public static readonly TimeSpan LongestSplash = TimeSpan.FromSeconds(20);

    /// <summary>Null when it goes on the list, otherwise the reason it does not.</summary>
    public static string? WhyNot(CloseFacts f)
    {
        if (f.WindowsIsShuttingDown) return "Windows is shutting down";
        if (f.Paused) return "paused";
        if (f.Excluded) return "excluded program";
        if (f.MovedToOtherDesktop) return "on another desktop";
        if (f.Lifetime < ShortestLife) return "was open for less than 1.5 s";
        if (f.GaveWayToAnother && (f.NoCloseButton || f.Lifetime < LongestSplash)) return "gave way to another window of the same program";
        if (f.OnlyHidden && !f.JustUsed) return "hidden by the program itself";
        return null;
    }
}
