using System.IO;
using System.Text;

namespace Unclose.Core;

public static class CommandLine
{
    /// <summary>Splits a command line the way Windows programs do: quotes group words, \" is a literal quote.</summary>
    public static List<string> Split(string? line)
    {
        var parts = new List<string>();
        if (string.IsNullOrWhiteSpace(line)) return parts;

        int i = 0;
        // The program name follows simpler rules: a quote only starts and ends it.
        var sb = new StringBuilder();
        line = line.TrimStart();
        if (line[0] == '"')
        {
            int end = line.IndexOf('"', 1);
            if (end < 0) end = line.Length;
            parts.Add(line[1..end]);
            i = Math.Min(end + 1, line.Length);
        }
        else
        {
            while (i < line.Length && !char.IsWhiteSpace(line[i])) i++;
            parts.Add(line[..i]);
        }

        while (true)
        {
            while (i < line.Length && char.IsWhiteSpace(line[i])) i++;
            if (i >= line.Length) return parts;

            sb.Clear();
            bool quoted = false;
            while (i < line.Length && (quoted || !char.IsWhiteSpace(line[i])))
            {
                int slashes = 0;
                while (i < line.Length && line[i] == '\\') { slashes++; i++; }
                if (i < line.Length && line[i] == '"')
                {
                    sb.Append('\\', slashes / 2);
                    if (slashes % 2 == 1) sb.Append('"');
                    else if (quoted && i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; }
                    else quoted = !quoted;
                    i++;
                }
                else
                {
                    sb.Append('\\', slashes);
                    if (i < line.Length && (quoted || !char.IsWhiteSpace(line[i]))) sb.Append(line[i++]);
                }
            }
            parts.Add(sb.ToString());
        }
    }

    /// <summary>Quotes one argument so that <see cref="Split"/> gives it back unchanged.</summary>
    public static string Quote(string arg)
    {
        if (arg.Length > 0 && !arg.Any(c => char.IsWhiteSpace(c) || c == '"')) return arg;
        var sb = new StringBuilder("\"");
        int slashes = 0;
        foreach (char c in arg)
        {
            if (c == '\\') { slashes++; continue; }
            sb.Append('\\', c == '"' ? slashes * 2 + 1 : slashes).Append(c);
            slashes = 0;
        }
        return sb.Append('\\', slashes * 2).Append('"').ToString();
    }

    /// <summary>
    /// The document a window shows, if that is certain: a full path on the command line whose name is also in the window's
    /// last title. The command line alone only tells what was opened first. Better no document than the wrong one.
    /// </summary>
    public static string? FindDocument(string? commandLine, string? title) =>
        FilesIn(commandLine).Where(f => TitleNames(title, f)).MaxBy(f => f.Length);

    /// <summary>True when the program was started with a file at all.</summary>
    public static bool StartedWithFile(string? commandLine) => FilesIn(commandLine).Any();

    private static IEnumerable<string> FilesIn(string? commandLine) =>
        Split(commandLine).Skip(1).Where(a => a.Length > 3 && a[0] is not ('-' or '/') && Path.IsPathFullyQualified(a)
            && a.IndexOfAny(Path.GetInvalidPathChars()) < 0 && !a.Contains('*') && !a.Contains('?') && Path.GetFileName(a).Length > 0);

    /// <summary>Is the file's name in the title as a whole word? Many programs leave the extension out.</summary>
    internal static bool TitleNames(string? title, string file)
    {
        if (string.IsNullOrEmpty(title)) return false;
        return HasWord(title, Path.GetFileName(file)) || HasWord(title, Path.GetFileNameWithoutExtension(file));
    }

    private static bool HasWord(string title, string name)
    {
        if (name.Length == 0) return false;
        for (int i = title.IndexOf(name, StringComparison.OrdinalIgnoreCase); i >= 0; i = title.IndexOf(name, i + 1, StringComparison.OrdinalIgnoreCase))
        {
            int end = i + name.Length;
            bool startOk = i == 0 || !IsNameChar(title[i - 1]);
            // "report.docx" must not match "report" + ".txt", but "report.docx - Word" and "report (1.2 MB)" are fine.
            bool endOk = end == title.Length || (!IsNameChar(title[end]) && !(title[end] == '.' && end + 1 < title.Length && char.IsLetterOrDigit(title[end + 1])));
            if (startOk && endOk) return true;
        }
        return false;
    }

    private static bool IsNameChar(char c) => char.IsLetterOrDigit(c) || c == '_';
}
