using System.Windows.Media;

namespace Unclose.UI;

public enum CardKind
{
    /// <summary>Something to know, such as that there is nothing to reopen.</summary>
    Note,
    /// <summary>It is being reopened, but that takes a while.</summary>
    Working,
    Done,
    /// <summary>It didn't come back.</summary>
    Problem,
}

/// <summary>What the small card says.</summary>
/// <param name="Heading">The whole message in a few words. A screen reader reads it.</param>
/// <param name="Name">What it is about, for a look that says the rest in its own way.</param>
/// <param name="Drawer">Which color its card has in the drawer.</param>
/// <param name="Link">Text of an optional action under the message.</param>
public sealed record CardMessage(CardKind Kind, string Heading, string? Detail = null, string? Name = null, int Drawer = 0,
    Task<ImageSource?>? Icon = null, string? Link = null, Action? OnLink = null)
{
    public string Spoken => Detail == null ? Heading : $"{Heading}. {Detail}";
}
