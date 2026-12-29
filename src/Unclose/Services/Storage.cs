using System.IO;
using System.Text.Json;
using Unclose.Core;
using Unclose.Native;

namespace Unclose.Services;

/// <summary>Where the app keeps its three files: settings, the closed list and a small log.</summary>
public static class AppFolder
{
    // The Store (MSIX) build uses the package's own LocalState folder, a real path that people can open.
    private static readonly string Default = Win32.IsPackaged()
        ? Windows.Storage.ApplicationData.Current.LocalFolder.Path
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Unclose");

    /// <summary>Can be set once at startup (--data-dir), so tests never touch the real settings.</summary>
    public static string Dir { get; set; } = Default;

    public static string Settings => Path.Combine(Dir, "settings.json");
    public static string ClosedList => Path.Combine(Dir, "closed.json");
    public static string Log => Path.Combine(Dir, "log.txt");
}

/// <summary>A short log for finding faults. It never holds names of documents, folders or windows.</summary>
public static class Log
{
    private static readonly Lock Gate = new();

    public static void Write(string message)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(AppFolder.Dir);
                if (File.Exists(AppFolder.Log) && new FileInfo(AppFolder.Log).Length > 200_000) File.Delete(AppFolder.Log);
                File.AppendAllText(AppFolder.Log, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}  {message}{Environment.NewLine}");
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    /// <summary>The kind of a fault without its message, which could contain a path.</summary>
    public static void Error(string where, Exception ex) => Write($"{where}: {ex.GetType().Name} 0x{ex.HResult:X8}{Environment.NewLine}{ex.StackTrace}");
}

public static class JsonFile
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>
    /// Null when the file is missing or can't be used. An invalid file is left as it is and kept as a copy too,
    /// because the next change saves over it and a typo must not cost people their settings.
    /// </summary>
    public static T? Read<T>(string path) where T : class
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<T>(File.ReadAllText(path), Options) : null;
        }
        catch (JsonException)
        {
            Log.Write(Path.GetFileName(path) + " is not valid, keeping a copy");
            try { File.Copy(path, InvalidCopyPath(path), overwrite: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Error("Reading " + Path.GetFileName(path), ex); }
        return null;
    }

    public static string InvalidCopyPath(string path) => Path.ChangeExtension(path, ".invalid.json");

    public static bool Write<T>(string path, T value)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            // Written aside first, so that a power cut never leaves half a file
            string temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(value, Options));
            File.Move(temp, path, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error("Writing " + Path.GetFileName(path), ex);
            return false;
        }
    }
}

public sealed class Settings
{
    public static readonly int[] RememberChoices = [10, 25, 50];

    public string Shortcut { get; set; } = Core.Shortcut.Default;
    public int Remember { get; set; } = ClosedList.DefaultCapacity;
    public bool KeepAfterRestart { get; set; } = true;
    public bool ShowCard { get; set; } = true;
    public bool StartWithWindows { get; set; }
    public string Theme { get; set; } = Themes.Enamel.Name;
    public bool Welcomed { get; set; }

    /// <summary>Programs that never go on the list.</summary>
    public List<string> Excluded { get; set; } = [];

    /// <summary>Programs that keep the shortcut for themselves.</summary>
    public List<string> OwnShortcut { get; set; } = [.. ProgramRules.OwnShortcut];

    public static Settings Load(string path)
    {
        var s = JsonFile.Read<Settings>(path) ?? new Settings();
        // A file edited by hand may hold anything
        s.Excluded ??= [];
        s.OwnShortcut ??= [.. ProgramRules.OwnShortcut];
        if (Core.Shortcut.Parse(s.Shortcut) == null) s.Shortcut = Core.Shortcut.Default;
        s.Theme = Themes.Find(s.Theme).Name;
        s.Remember = Math.Clamp(s.Remember, 1, 200);
        return s;
    }
}
