using System.Collections.Concurrent;

namespace Ayumu_Yumeji.Lcf;

public static class OnDisk
{
    private const char Stored = '\\';
    private static readonly long Settled = TimeSpan.FromSeconds(2).Ticks;
    private static readonly ConcurrentDictionary<string, (DateTime Changed, Dictionary<string, string> Names)> Folders = [];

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
        return OperatingSystem.IsWindows() ? name : name.Normalize();
    }

    private static string Spelled(string folder, string name)
    {
        string direct = Path.Combine(folder, name);
        if (name.Length == 0 || Path.Exists(direct)) return direct;
        try { return Names(folder).TryGetValue(name.Normalize(), out string? found) ? Path.Combine(folder, found) : direct; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return direct; }
    }

    private static Dictionary<string, string> Names(string folder)
    {
        DateTime changed = Directory.GetLastWriteTimeUtc(folder);
        if (Folders.TryGetValue(folder, out var known) && known.Changed == changed) return known.Names;
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!Directory.Exists(folder)) return names;
        foreach (string entry in Directory.EnumerateFileSystemEntries(folder)) names.TryAdd(Path.GetFileName(entry).Normalize(), Path.GetFileName(entry));
        if (DateTime.UtcNow.Ticks - changed.Ticks > Settled) Folders[folder] = (changed, names);
        return names;
    }
}
