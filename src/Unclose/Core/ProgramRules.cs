using System.IO;

namespace Unclose.Core;

/// <summary>What is known in advance about particular programs. Names are without ".exe" and in any case.</summary>
public static class ProgramRules
{
    private static HashSet<string> Names(params string[] names) => new(names, StringComparer.OrdinalIgnoreCase);

    private static readonly HashSet<string> Chromium = Names("chrome", "msedge", "brave", "vivaldi", "chromium", "thorium");
    private static readonly HashSet<string> Browsers = Names("firefox", "opera", "zen", "librewolf", "waterfox", "floorp", "arc");

    // Installers, prompts and pieces of Windows: opening them again would do something, not show something.
    private static readonly HashSet<string> NeverReopen = Names(
        "msiexec", "consent", "LockApp", "LogonUI", "ShellExperienceHost", "SearchHost", "SearchApp", "StartMenuExperienceHost", "TextInputHost",
        "ShellHost", "PickerHost", "CredentialUIBroker", "WerFault", "OpenWith", "rundll32", "dllhost", "RuntimeBroker", "ScreenClippingHost");

    // A window of these belongs to a script or a tool. Without its command line it would come back as something else,
    // and running that command line again could repeat whatever the script did.
    private static readonly HashSet<string> ScriptHosts = Names(
        "java", "javaw", "python", "pythonw", "py", "pyw", "node", "deno", "bun", "dotnet", "wscript", "cscript", "mshta", "ruby", "perl", "php",
        "electron", "AutoHotkey", "AutoHotkey32", "AutoHotkey64", "nw");

    // The windows of these belong to a helper that does nothing on its own. The program that starts it is in one of the folders above.
    private static readonly Dictionary<string, string> StartedBy = new(StringComparer.OrdinalIgnoreCase) { ["steamwebhelper"] = "steam.exe" };

    /// <summary>Programs with their own Ctrl+Shift+T.</summary>
    public static readonly IReadOnlyList<string> OwnShortcut =
    [
        "chrome", "msedge", "brave", "vivaldi", "chromium", "thorium", "firefox", "opera", "zen", "librewolf", "waterfox", "floorp", "arc",
        "Code", "Code - Insiders", "VSCodium", "Cursor", "Windsurf", "zed", "devenv", "sublime_text", "notepad++",
        "idea64", "rider64", "pycharm64", "webstorm64", "clion64", "goland64", "phpstorm64", "rubymine64", "datagrip64", "rustrover64", "studio64",
        "WindowsTerminal", "Photoshop",
    ];

    public static string NameOf(string? exePath)
    {
        try { return Path.GetFileNameWithoutExtension(exePath) ?? ""; }
        catch (ArgumentException) { return ""; }
    }

    /// <summary>
    /// The file that opens a program again. Usually the one its window belongs to, but the windows of LibreOffice belong to soffice.bin,
    /// and Windows would only ask what to open such a file with. The program to start is soffice.exe, right next to it.
    /// </summary>
    public static string? StarterOf(string? exePath, Func<string, bool> exists)
    {
        string name = NameOf(exePath);
        if (name.Length == 0) return exePath;
        if (StartedBy.TryGetValue(name, out var starter))
        {
            for (var folder = Path.GetDirectoryName(exePath); folder != null; folder = Path.GetDirectoryName(folder))
                if (Path.Combine(folder, starter) is var file && exists(file)) return file;
        }
        else if (!CanStart(exePath!) && Path.ChangeExtension(exePath, ".exe") is { } sibling && exists(sibling)) return sibling;
        return exePath;
    }

    private static bool CanStart(string exePath) => Path.GetExtension(exePath).ToLowerInvariant() is ".exe" or ".com" or ".scr";

    public static bool IsChromium(string? exePath) => Chromium.Contains(NameOf(exePath));
    public static bool IsBrowser(string? exePath) => IsChromium(exePath) || Browsers.Contains(NameOf(exePath));

    /// <summary>Null when the program can be opened again, otherwise the reason it can't.</summary>
    public static string? WhyNotReopen(string? exePath, string? tempFolder = null)
    {
        string name = NameOf(exePath);
        if (name.Length == 0) return "unknown program";
        if (!CanStart(exePath!)) return "not a file that starts a program";
        if (NeverReopen.Contains(name)) return "part of Windows";
        if (ScriptHosts.Contains(name)) return "belongs to a script";
        if (IsInstaller(name)) return "installer";
        if (tempFolder is { Length: > 3 } && exePath!.StartsWith(tempFolder.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) return "temporary program";
        return null;
    }

    private static bool IsInstaller(string name)
    {
        foreach (var word in new[] { "setup", "unins", "uninstall", "installer" })
        {
            int i = name.IndexOf(word, StringComparison.OrdinalIgnoreCase);
            if (i == 0 || (i > 0 && !char.IsLetter(name[i - 1])) || (i > 0 && i + word.Length == name.Length)) return true;
        }
        return false;
    }

    /// <summary>
    /// The part of a browser's command lines that says which profile it was. Everything else is dropped.
    /// What the window itself says goes before what the program was started with: one program can show several profiles.
    /// </summary>
    public static string? ProfileArguments(params string?[] commandLines)
    {
        string[] keep = ["--user-data-dir=", "--profile-directory=", "--app-id="];
        var args = commandLines.Select(CommandLine.Split).ToList();
        var found = keep.Select(k => args.SelectMany(a => a.Skip(1)).FirstOrDefault(a => a.StartsWith(k, StringComparison.OrdinalIgnoreCase)))
            .OfType<string>().Select(CommandLine.Quote).ToList();
        return found.Count == 0 ? null : string.Join(' ', found);
    }

    /// <summary>The folder with all of a browser's data. Browsers with different folders have nothing to do with each other.</summary>
    public static string DataFolder(params string?[] commandLines)
    {
        const string name = "--user-data-dir=";
        return commandLines.SelectMany(CommandLine.Split).FirstOrDefault(a => a.StartsWith(name, StringComparison.OrdinalIgnoreCase))?[name.Length..].TrimEnd('\\') ?? "";
    }

    public static bool Matches(IEnumerable<string> names, string? exePath)
    {
        string name = NameOf(exePath);
        return name.Length > 0 && names.Any(n => string.Equals(NameOf(n.Trim()), name, StringComparison.OrdinalIgnoreCase)
            || string.Equals(n.Trim(), name, StringComparison.OrdinalIgnoreCase));
    }
}
