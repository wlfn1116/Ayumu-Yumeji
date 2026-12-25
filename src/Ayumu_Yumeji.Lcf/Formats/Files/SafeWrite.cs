namespace Ayumu_Yumeji.Lcf;

public sealed class FileChangedException(string path, bool deleted)
    : IOException($"{Path.GetFileName(path)} was {(deleted ? "deleted" : "changed")} by another program after it was opened here.")
{
    public string FilePath { get; } = path;
    public bool Deleted { get; } = deleted;

    internal static void ThrowIfChanged(string path, FileStamp was, FileStamp now)
    {
        if (now != was) throw new FileChangedException(path, deleted: was.Exists && !now.Exists);
    }
}

public sealed class ReadOnlyGameException() : IOException("The game is open read-only.");

public static partial class SafeWrite
{
    public readonly record struct Written(string? Backup, FileStamp Stamp);

    public static Written Write(string path, byte[] bytes, int keep, FileStamp? expected = null, string? game = null)
    {
        if (expected is { } was) FileChangedException.ThrowIfChanged(path, was, FileStamp.Of(path));
        var (backup, older) = keep > 0 && File.Exists(path) ? Backup(path, game) : (null, []);
        string tmp = TempName(path);
        try
        {
            WriteNew(tmp, bytes);
            Move(() => File.Move(tmp, path, overwrite: true));
        }
        catch
        {
            TryDelete(tmp);
            if (backup != null) TryDelete(backup);
            throw;
        }
        foreach (string stale in older.Skip(keep - 1)) TryDelete(stale);
        return new Written(backup, FileStamp.Of(path));
    }

    private const int MoveTries = 5, MoveWaitMs = 30;

    public static void Move(Action move, int most = MoveTries)
    {
        for (int tries = 1; ; tries++)
            try
            {
                move();
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && tries < most) { Thread.Sleep(MoveWaitMs); }
    }

    internal static bool TryMove(Action move)
    {
        try
        {
            Move(move);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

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
            Move(() =>
            {
                if (File.Exists(path)) File.Replace(tmp, path, path + ".bak", ignoreMetadataErrors: true);
                else File.Move(tmp, path);
            });
        }
        catch
        {
            TryDelete(tmp);
            throw;
        }
    }

    public static void WriteNew(string path, byte[] bytes)
    {
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1);
        stream.Write(bytes);
        stream.Flush(flushToDisk: true);
    }

    private static bool Holds(string path, byte[] bytes)
    {
        try { return Same(path, bytes); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    public static Written Over(string path, string? under, byte[] bytes, int keep, FileStamp? expected, Func<string, bool>? same = null, string? game = null)
    {
        if (under == null) return Write(path, bytes, keep, expected, game);
        if (expected is { } was) FileChangedException.ThrowIfChanged(path, was, FileStamp.Of(path, under));
        if (same?.Invoke(under) ?? Holds(under, bytes))
        {
            if (File.Exists(path)) Move(() => File.Delete(path));
            return new Written(null, FileStamp.Of(under));
        }
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return Write(path, bytes, keep: 0);
    }

    internal static bool Same(string path, byte[] bytes)
    {
        var info = new FileInfo(path);
        return info.Exists && info.Length == bytes.Length && File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes);
    }

    public static string TempName(string path) => $"{Path.GetFullPath(path)}.{Path.GetFileNameWithoutExtension(Path.GetRandomFileName())}.tmp";

    // On Linux and macOS File.Copy leaves half a file behind when the disk is full.
    public static void Copy(string from, string to, bool overwrite = false)
    {
        string tmp = TempName(to);
        try
        {
            OnDisk.CopyWritable(from, tmp);
            Move(() => File.Move(tmp, to, overwrite));
        }
        catch
        {
            TryDelete(tmp);
            throw;
        }
    }

    public static string SetAside(string path)
    {
        for (int n = 1; ; n++)
        {
            string aside = n == 1 ? path + ".deleted" : $"{path}.{n}.deleted";
            if (File.Exists(aside)) continue;
            try
            {
                Move(() => File.Move(path, aside, overwrite: false));
                return aside;
            }
            catch (IOException) when (File.Exists(aside) && n < 1000) { }
        }
    }

    internal static IEnumerable<string> Deleted(string path) => Directory.EnumerateFiles(Path.GetDirectoryName(Path.GetFullPath(path))!, Path.GetFileName(path) + "*.deleted");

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
