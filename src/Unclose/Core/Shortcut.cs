namespace Unclose.Core;

/// <summary>A keyboard shortcut such as "Ctrl+Shift+T". Key is a Windows virtual key code.</summary>
public sealed record Shortcut(bool Ctrl, bool Alt, bool Shift, bool Win, int Key)
{
    public const string Default = "Ctrl+Shift+T";

    private static readonly Dictionary<string, int> Named = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Backspace"] = 0x08, ["Tab"] = 0x09, ["Space"] = 0x20, ["PageUp"] = 0x21, ["PageDown"] = 0x22, ["End"] = 0x23, ["Home"] = 0x24,
        ["Left"] = 0x25, ["Up"] = 0x26, ["Right"] = 0x27, ["Down"] = 0x28, ["Insert"] = 0x2D, ["Delete"] = 0x2E,
    };

    /// <summary>Null when the text is not a usable shortcut. A key on its own is not: it would be taken from every program.</summary>
    public static Shortcut? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        bool ctrl = false, alt = false, shift = false, win = false;
        int key = 0;
        foreach (var part in text.Split('+', StringSplitOptions.TrimEntries))
        {
            switch (part.ToLowerInvariant())
            {
                case "ctrl": ctrl = true; continue;
                case "alt": alt = true; continue;
                case "shift": shift = true; continue;
                case "win": win = true; continue;
            }
            if (key != 0 || KeyOf(part) is not { } k) return null;
            key = k;
        }
        return key != 0 && (ctrl || alt || win) ? new Shortcut(ctrl, alt, shift, win, key) : null;
    }

    private static int? KeyOf(string name)
    {
        if (name.Length == 1 && char.ToUpperInvariant(name[0]) is var c and (>= 'A' and <= 'Z' or >= '0' and <= '9')) return c;
        if (name.Length is 2 or 3 && name[0] is 'F' or 'f' && int.TryParse(name.AsSpan(1), out int n) && n is >= 1 and <= 24) return 0x6F + n;
        return Named.TryGetValue(name, out int k) ? k : null;
    }

    /// <summary>The name of a key as it is written in a shortcut, or null for keys that can't be part of one.</summary>
    public static string? KeyName(int key) => key switch
    {
        >= 'A' and <= 'Z' or >= '0' and <= '9' => ((char)key).ToString(),
        >= 0x70 and <= 0x87 => "F" + (key - 0x6F),
        _ => Named.FirstOrDefault(x => x.Value == key).Key,
    };

    public override string ToString() =>
        string.Join('+', new[] { Ctrl ? "Ctrl" : null, Alt ? "Alt" : null, Shift ? "Shift" : null, Win ? "Win" : null, KeyName(Key) }.OfType<string>());
}
