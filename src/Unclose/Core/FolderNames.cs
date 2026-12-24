using System.IO;

namespace Unclose.Core;

public static class FolderNames
{
    /// <summary>A folder's name for people: "Documents" for "C:\Users\me\Documents", "C:" for a drive.</summary>
    public static string Short(string folder)
    {
        if (folder.StartsWith("::{", StringComparison.Ordinal))
            return Known.FirstOrDefault(k => folder.StartsWith(k.Key, StringComparison.OrdinalIgnoreCase)).Value ?? "File Explorer";
        string trimmed = folder.TrimEnd('\\');
        string name = Path.GetFileName(trimmed);
        return name.Length > 0 ? name : trimmed;
    }

    private static readonly Dictionary<string, string> Known = new()
    {
        ["::{F874310E-B6B7-47DC-BC84-B9E6B38F5903}"] = "Home",
        ["::{20D04FE0-3AEA-1069-A2D8-08002B30309D}"] = "This PC",
        ["::{645FF040-5081-101B-9F08-00AA002F954E}"] = "Recycle Bin",
        ["::{F02C1A0D-BE21-4350-88B0-7367FC96EF3C}"] = "Network",
        ["::{E88865EA-0E1C-4E20-9AA6-EDCD0212C87C}"] = "Gallery",
        ["::{26EE0668-A00A-44D7-9371-BEB064C98683}"] = "Control Panel",
    };
}
