using System.Collections.Concurrent;
using System.Text.RegularExpressions;

namespace Ayumu_Yumeji.Lcf;

public static partial class OnDisk
{
    private const char Stored = '\\';
    private static readonly long Settled = TimeSpan.FromSeconds(2).Ticks;
    private static readonly ConcurrentDictionary<string, (DateTime Changed, Dictionary<string, string> Names)> Folders = [];

    public static readonly StringComparison PathCase = OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

    public static readonly EnumerationOptions AnyCase = new()
    {
        MatchCasing = MatchCasing.CaseInsensitive, MatchType = MatchType.Win32, AttributesToSkip = 0, IgnoreInaccessible = false,
    };

    public static string Place(string root, string relative)
    {
        if (Path.DirectorySeparatorChar == Stored) return Path.Combine(root, relative);
        string own = relative.Replace(Stored, Path.DirectorySeparatorChar), direct = Path.Combine(root, own);
        return Path.Exists(direct) ? direct : own.Split(Path.DirectorySeparatorChar).Aggregate(root, Spelled);
    }

    public static string Shared(string relative) => relative.Replace(Path.DirectorySeparatorChar, Stored).Replace('/', Stored);

    public static string NameOf(string path)
    {
        string name = Path.GetFileNameWithoutExtension(path);
        return OperatingSystem.IsWindows() ? name : Composed(name);
    }

    public static string Composed(string name) => Composable().Replace(name, part => part.Value.Normalize());

    internal static string Named(IEnumerable<string> folders, string relative)
    {
        string composed = Composed(relative);
        return composed != relative && folders.Any(folder => File.Exists(Path.Combine(folder, relative))) ? relative : composed;
    }

    public static string Typed(string path) => path.Trim().Trim('"');

    public static string Typed(string path, string beside)
    {
        string typed = Typed(path);
        return typed.Length == 0 || Path.IsPathFullyQualified(typed) ? typed : Path.GetFullPath(Path.Combine(beside, typed));
    }

    public static bool Within(string path, string folder)
    {
        string inside = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)), outer = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        return inside.StartsWith(outer, PathCase) &&
               (inside.Length == outer.Length || Path.EndsInDirectorySeparator(outer) || inside[outer.Length] == Path.DirectorySeparatorChar);
    }

    internal static void CopyWritable(string from, string to)
    {
        File.Copy(from, to);
        new FileInfo(to).IsReadOnly = false;
    }

    internal static void FillFolder(string folder, Action fill)
    {
        bool made = !Directory.Exists(folder);
        Directory.CreateDirectory(folder);
        if (Directory.EnumerateFileSystemEntries(folder).Any()) throw new IOException("The folder is not empty.");
        try { fill(); }
        catch
        {
            TakeBack(folder, made);
            throw;
        }
    }

    public static void DeleteFolder(string folder)
    {
        foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)) File.SetAttributes(file, FileAttributes.Normal);
        Directory.Delete(folder, true);
    }

    private static void TakeBack(string folder, bool made)
    {
        try
        {
            DeleteFolder(folder);
            if (!made) Directory.CreateDirectory(folder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private static string Spelled(string folder, string name)
    {
        string direct = Path.Combine(folder, name);
        if (name.Length == 0 || Path.Exists(direct)) return direct;
        try { return Names(folder).TryGetValue(Composed(name), out string? found) ? Path.Combine(folder, found) : direct; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return direct; }
    }

    private static Dictionary<string, string> Names(string folder)
    {
        DateTime changed = Directory.GetLastWriteTimeUtc(folder);
        if (Folders.TryGetValue(folder, out var known) && known.Changed == changed) return known.Names;
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!Directory.Exists(folder)) return names;
        foreach (string entry in Directory.EnumerateFileSystemEntries(folder)) names.TryAdd(Composed(Path.GetFileName(entry)), Path.GetFileName(entry));
        if (DateTime.UtcNow.Ticks - changed.Ticks > Settled) Folders[folder] = (changed, names);
        return names;
    }

    [GeneratedRegex(@"[^\u2000-\u2FFF\uD800-\uDFFF\uF900-\uFAFF\uFFFE]+")]
    private static partial Regex Composable();
}
