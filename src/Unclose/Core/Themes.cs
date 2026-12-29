namespace Unclose.Core;

/// <summary>What the card and the list are made of. Each look is drawn in its own way and comes in two themes.</summary>
public enum Look { Sign, Drawer, Tape, Simple }

/// <summary>One of the themes in the settings: a look and its colors.</summary>
public sealed record Theme(string Name, Look Look, string Description)
{
    // The windows: settings, first start, menu
    public required Rgb Back { get; init; }
    public required Rgb Panel { get; init; }
    /// <summary>Buttons and choices that are not chosen.</summary>
    public required Rgb Raised { get; init; }
    public required Rgb Edge { get; init; }
    public required Rgb Text { get; init; }
    public required Rgb Quiet { get; init; }
    /// <summary>What is chosen or switched on, and what is written on it.</summary>
    public required Rgb Fill { get; init; }
    public required Rgb OnFill { get; init; }
    /// <summary>Links, marks and the frame around what has the focus.</summary>
    public required Rgb Accent { get; init; }

    // The card and the list
    public required Rgb Board { get; init; }
    public required Rgb Rim { get; init; }
    public required Rgb Ink { get; init; }
    public required Rgb InkQuiet { get; init; }
    public required Rgb Pick { get; init; }
    public required Rgb OnPick { get; init; }
    public required Rgb OnPickQuiet { get; init; }

    /// <summary>The side of the sign that says Closed.</summary>
    public Rgb Shut { get; init; }
    public Rgb OnShut { get; init; }
    /// <summary>The cards in the drawer: folders, documents, programs, browsers. All have the same ink.</summary>
    public IReadOnlyList<Rgb> Cards { get; init; } = [];
    public Rgb OnCard { get; init; }
    /// <summary>The front of the drawer, or the ribbon of the tape.</summary>
    public Rgb Material { get; init; }

    /// <summary>Whether the title bar of Windows should be a dark one.</summary>
    public bool IsDark => Back.Contrast("#FFFFFF") > Back.Contrast("#000000");
}

public static class Themes
{
    public static readonly Theme Enamel = new("Enamel", Look.Sign, "The sign on a shop door. It turns from Closed to Open.")
    {
        Back = "#14593F", Panel = "#0F4A34", Raised = "#256B50", Edge = "#4F8A73", Text = "#FFFFFF", Quiet = "#C9E0D6",
        Fill = "#FFFFFF", OnFill = "#14593F", Accent = "#FFFFFF",
        Board = "#14593F", Rim = "#FFFFFF", Ink = "#FFFFFF", InkQuiet = "#C9E0D6", Pick = "#FFFFFF", OnPick = "#14593F", OnPickQuiet = "#3E6B58",
        Shut = "#B3261E", OnShut = "#FFFFFF",
    };

    public static readonly Theme Neon = new("Neon", Look.Sign, "The same sign at night. The tubes go from red to green.")
    {
        Back = "#150F1E", Panel = "#211A2D", Raised = "#362B47", Edge = "#4A3D5E", Text = "#F6F1FB", Quiet = "#BDB1CC",
        Fill = "#5CF2B8", OnFill = "#0A2A1E", Accent = "#5CF2B8",
        Board = "#150F1E", Rim = "#5CF2B8", Ink = "#E9FFF6", InkQuiet = "#A9C9BC", Pick = "#23503F", OnPick = "#F2FFFA", OnPickQuiet = "#B9DCCD",
        Shut = "#150F1E", OnShut = "#FF6B81",
    };

    public static readonly Theme Paper = new("Paper", Look.Drawer, "Index cards in a wooden drawer. The one you closed last comes up.")
    {
        Back = "#7A4E2D", Panel = "#69411F", Raised = "#8F6442", Edge = "#A27E60", Text = "#FFF8EC", Quiet = "#EBD9C3",
        Fill = "#F3E2B3", OnFill = "#4A2E12", Accent = "#F3E2B3",
        Board = "#5A3719", Rim = "#4A2C12", Ink = "#FFF8EC", InkQuiet = "#E3CFB6", Pick = "#FFF7E0", OnPick = "#33260F", OnPickQuiet = "#66542F",
        Cards = ["#EFD794", "#B4C8E2", "#A9CDB5", "#E9B8A4"], OnCard = "#33260F", Material = "#8C5A33",
    };

    public static readonly Theme Steel = new("Steel", Look.Drawer, "The filing cabinet of an office, with enamelled plates.")
    {
        Back = "#39434D", Panel = "#2E373F", Raised = "#4D5964", Edge = "#66737F", Text = "#F3F6F8", Quiet = "#C6D0D8",
        Fill = "#F4C142", OnFill = "#2A1F00", Accent = "#F4C142",
        Board = "#262D34", Rim = "#1C2227", Ink = "#F3F6F8", InkQuiet = "#BBC6CF", Pick = "#FFFFFF", OnPick = "#1B2126", OnPickQuiet = "#4C5862",
        Cards = ["#E5B63C", "#7FB2DD", "#7DC4A0", "#E39884"], OnCard = "#1B2126", Material = "#596672",
    };

    public static readonly Theme Reel = new("Reel", Look.Tape, "A tape recorder. Everything you closed is on the tape.")
    {
        Back = "#1E1C1A", Panel = "#2B2825", Raised = "#403B36", Edge = "#544D46", Text = "#F1EBE1", Quiet = "#B9AFA1",
        Fill = "#F08A3C", OnFill = "#261303", Accent = "#F08A3C",
        Board = "#262320", Rim = "#4A443D", Ink = "#F1EBE1", InkQuiet = "#B9AFA1", Pick = "#F08A3C", OnPick = "#261303", OnPickQuiet = "#48270C",
        Cards = ["#3B3631"], OnCard = "#F1EBE1", Material = "#8E6B4B",
    };

    public static readonly Theme Cassette = new("Cassette", Look.Tape, "The same tape in a bright shell.")
    {
        Back = "#CFDDE6", Panel = "#E4EDF3", Raised = "#B9CCD8", Edge = "#9DB3C1", Text = "#14222C", Quiet = "#415563",
        Fill = "#B8341F", OnFill = "#FFFFFF", Accent = "#A12B18",
        Board = "#E4EDF3", Rim = "#8FA7B6", Ink = "#14222C", InkQuiet = "#415563", Pick = "#B8341F", OnPick = "#FFFFFF", OnPickQuiet = "#FFE3DC",
        Cards = ["#C6D6E0"], OnCard = "#14222C", Material = "#5C463A",
    };

    public static readonly Theme Midnight = new("Midnight", Look.Simple, "A dark card in the corner, nothing else.")
    {
        Back = "#0C0D12", Panel = "#17181E", Raised = "#2C2D34", Edge = "#33343B", Text = "#F5F5F7", Quiet = "#A1A1A6",
        Fill = "#0A6CDB", OnFill = "#FFFFFF", Accent = "#4DA3FF",
        Board = "#0C0D12", Rim = "#33343B", Ink = "#F5F5F7", InkQuiet = "#A1A1A6", Pick = "#12315A", OnPick = "#FFFFFF", OnPickQuiet = "#C3D3E8",
    };

    public static readonly Theme Snow = new("Snow", Look.Simple, "The same card in white.")
    {
        Back = "#FFFFFF", Panel = "#F1F2F5", Raised = "#DEE1E7", Edge = "#CBD0D8", Text = "#16181D", Quiet = "#565B66",
        Fill = "#0A5FC2", OnFill = "#FFFFFF", Accent = "#0A5FC2",
        Board = "#FFFFFF", Rim = "#CBD0D8", Ink = "#16181D", InkQuiet = "#565B66", Pick = "#DCE9FA", OnPick = "#0E1B2C", OnPickQuiet = "#43546B",
    };

    public static readonly IReadOnlyList<Theme> All = [Enamel, Neon, Paper, Steel, Reel, Cassette, Midnight, Snow];

    /// <summary>The theme with this name, or the usual one when there is none.</summary>
    public static Theme Find(string? name) => All.FirstOrDefault(t => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? Enamel;
}
