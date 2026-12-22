using System.Globalization;
using System.Text.RegularExpressions;

namespace Ayumu_Yumeji.Lcf;

public readonly record struct FileStamp(long Length, DateTime WrittenUtc)
{
    public static readonly FileStamp None = new(-1, default);

    public bool Exists => Length >= 0;

    public static FileStamp Of(string path)
    {
        var info = new FileInfo(path);
        return info.Exists ? new FileStamp(info.Length, info.LastWriteTimeUtc) : None;
    }

    public static FileStamp Of(string path, string? under) => Of(ReadFrom(path, under));

    public static string ReadFrom(string path, string? under) => under == null || File.Exists(path) ? path : under;

    public static byte[] Read(string path, out FileStamp stamp)
    {
        using var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        long length = RandomAccess.GetLength(handle);
        if (length > Array.MaxLength) throw new IOException($"{Path.GetFileName(path)} is too large to read.");
        var bytes = new byte[length];
        int read = 0;
        while (read < bytes.Length && RandomAccess.Read(handle, bytes.AsSpan(read), read) is > 0 and int n) read += n;
        if (read < bytes.Length) Array.Resize(ref bytes, read);
        stamp = new FileStamp(length, File.GetLastWriteTimeUtc(handle));
        return bytes;
    }
}

public sealed class FileChangedException(string path, bool deleted)
    : IOException($"{Path.GetFileName(path)} was {(deleted ? "deleted" : "changed")} by another program after it was opened here.")
{
    public string FilePath { get; } = path;
    public bool Deleted { get; } = deleted;
}

public sealed class ReadOnlyGameException() : IOException("The game is open read-only.");

public static partial class SafeWrite
{
    public readonly record struct Written(string? Backup, FileStamp Stamp);

    public static Written Write(string path, byte[] bytes, int keep, FileStamp? expected = null)
    {
        if (expected is { } was && FileStamp.Of(path) is var now && now != was) throw new FileChangedException(path, deleted: was.Exists && !now.Exists);
        string? backup = keep > 0 && File.Exists(path) ? Backup(path, keep) : null;
        string tmp = TempName(path);
        try
        {
            WriteNew(tmp, bytes);
            for (int tries = 1; ; tries++)
                try
                {
                    File.Move(tmp, path, overwrite: true);
                    break;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && tries < MoveTries) { Thread.Sleep(MoveWaitMs); }
        }
        catch
        {
            TryDelete(tmp);
            throw;
        }
        return new Written(backup, FileStamp.Of(path));
    }

    private const int MoveTries = 5, MoveWaitMs = 30;

    internal static void Update(string path, byte[] bytes)
    {
        if (!Holds(path, bytes)) Write(path, bytes, keep: 0);
    }

    public static void Replace(string path, byte[] bytes)
    {
        if (Holds(path, bytes)) return;
        string tmp = TempName(path);
        try
        {
            WriteNew(tmp, bytes);
            if (File.Exists(path)) File.Replace(tmp, path, path + ".bak", ignoreMetadataErrors: true);
            else File.Move(tmp, path);
        }
        catch
        {
            TryDelete(tmp);
            throw;
        }
    }

    private static void WriteNew(string tmp, byte[] bytes)
    {
        using var stream = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1);
        stream.Write(bytes);
        stream.Flush(flushToDisk: true);
    }

    private static bool Holds(string path, byte[] bytes)
    {
        try { return Same(path, bytes); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    public static Written Over(string path, string? under, byte[] bytes, int keep, FileStamp? expected)
    {
        if (under == null) return Write(path, bytes, keep, expected);
        if (expected is { } was && FileStamp.Of(path, under) is var now && now != was) throw new FileChangedException(path, deleted: was.Exists && !now.Exists);
        if (Same(under, bytes))
        {
            if (File.Exists(path)) File.Delete(path);
            return new Written(null, FileStamp.Of(under));
        }
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return Write(path, bytes, keep: 0);
    }

    private static bool Same(string path, byte[] bytes)
    {
        var info = new FileInfo(path);
        return info.Exists && info.Length == bytes.Length && File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes);
    }

    public static string TempName(string path) => $"{Path.GetFullPath(path)}.{Path.GetFileNameWithoutExtension(Path.GetRandomFileName())}.tmp";

    public static string Backup(string path, int keep)
    {
        string time = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture), backup;
        for (int n = 1; ; n++)
        {
            backup = n == 1 ? $"{path}.{time}.bak" : $"{path}.{time}-{n}.bak";
            if (File.Exists(backup)) continue;
            try
            {
                File.Copy(path, backup, overwrite: false);
                break;
            }
            catch (IOException) when (File.Exists(backup) && n < 1000) { }
        }
        Prune(path, keep);
        return backup;
    }

    private static void Prune(string path, int keep)
    {
        foreach (string stale in Backups(path).Skip(keep)) TryDelete(stale);
    }

    internal static List<string> Backups(string path)
    {
        string full = Path.GetFullPath(path), name = Path.GetFileName(full);
        var backups = new List<(string Time, int N, string File)>();
        foreach (string file in Directory.EnumerateFiles(Path.GetDirectoryName(full)!, name + ".*.bak"))
            if (BackupName().Match(Path.GetFileName(file)) is { Success: true } parts && parts.Groups["of"].ValueSpan.Equals(name, StringComparison.OrdinalIgnoreCase))
                backups.Add((parts.Groups["time"].Value, parts.Groups["n"].Success ? int.Parse(parts.Groups["n"].ValueSpan, CultureInfo.InvariantCulture) : 1, file));
        backups.Sort((a, b) => a.Time != b.Time ? string.CompareOrdinal(b.Time, a.Time) : b.N.CompareTo(a.N));
        return backups.ConvertAll(backup => backup.File);
    }

    [GeneratedRegex(@"^(?<of>.+)\.(?<time>[0-9]{8}-[0-9]{6})(-(?<n>[0-9]{1,9}))?\.bak$", RegexOptions.IgnoreCase | RegexOptions.ExplicitCapture)]
    private static partial Regex BackupName();

    internal static string? BackedUp(string backup) => BackupName().Match(Path.GetFileName(backup)) is { Success: true } parts ? parts.Groups["of"].Value : null;

    public static string SetAside(string path)
    {
        for (int n = 1; ; n++)
        {
            string aside = n == 1 ? path + ".deleted" : $"{path}.{n}.deleted";
            if (File.Exists(aside)) continue;
            try
            {
                File.Move(path, aside, overwrite: false);
                return aside;
            }
            catch (IOException) when (File.Exists(aside) && n < 1000) { }
        }
    }

    public static bool IsKept(string path) =>
        Path.GetExtension(path.AsSpan()) is var ext &&
        (ext.Equals(".bak", StringComparison.OrdinalIgnoreCase) || ext.Equals(".deleted", StringComparison.OrdinalIgnoreCase) ||
         ext.Equals(".tmp", StringComparison.OrdinalIgnoreCase));

    private static void TryDelete(string path)
    {
        try { File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
