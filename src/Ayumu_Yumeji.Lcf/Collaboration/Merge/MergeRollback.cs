using System.Text;

namespace Ayumu_Yumeji.Lcf;

public sealed class HalfMergedException(string message, Exception inner) : IOException(message, inner);

public sealed class MergeRollback : IDisposable
{
    private const string FileName = "ayumu-yumeji-merge.tmp", Mark = "Ayumu Yumeji merge 1", BeforeName = "before merge ";
    private const int FlushMs = 1000;
    private static readonly TimeSpan Margin = TimeSpan.FromSeconds(10);

    private sealed record Kept(string Path, FileStamp Stamp, long At);

    private readonly string _game;
    private readonly FileStream _file;
    private readonly DateTime _began;
    private readonly List<Kept> _kept = [];
    private readonly HashSet<string> _there = [];
    private readonly long _end;
    private long _flushed;

    internal MergeRollback(string game, string? history, IEnumerable<string> paths)
    {
        _game = game;
        string file = Path.Combine(game, FileName);
        SafeWrite.CheckThere(game);
        try { _file = new FileStream(file, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
        catch (IOException) when (File.Exists(file)) { throw new IOException("Another merge into this game is still running."); }
        if (_file.Length > 0)
        {
            _file.Dispose();
            throw new IOException("The last merge into this game was cut off. Open the game again first.");
        }
        try
        {
            string[] all = [.. paths.Select(Path.GetFullPath).Distinct(StringComparer.FromComparison(OnDisk.PathCase))];
            foreach (string folder in all.Select(path => Path.GetDirectoryName(path)!).Distinct().Where(Directory.Exists))
                _there.UnionWith(Directory.EnumerateFiles(folder).Concat(SafeWrite.InBackupFolder(folder, game)));
            _began = File.GetLastWriteTimeUtc(_file.SafeFileHandle);
            using (var to = new BinaryWriter(_file, Encoding.UTF8, leaveOpen: true))
            {
                to.Write(Mark);
                to.Write(_began.Ticks);
                to.Write(all.Length + (history == null ? 0 : 1));
                foreach (string path in all) Keep(to, path, Path.GetRelativePath(game, path));
                if (history != null) Keep(to, history, history);
                to.Write(Mark);
                to.Write(false);
            }
            _end = _file.Position;
            _file.SetLength(_end + _kept.Max(kept => Math.Max(kept.Stamp.Length, 0)));
            _file.Flush(flushToDisk: true);
            _flushed = Environment.TickCount64;
        }
        catch
        {
            using (_file) Done();
            throw;
        }
    }

    private MergeRollback(string game, string history, FileStream file)
    {
        (_game, _file) = (game, file);
        using var from = new BinaryReader(file, Encoding.UTF8, leaveOpen: true);
        if (from.ReadString() != Mark) throw new InvalidDataException();
        _began = new DateTime(from.ReadInt64(), DateTimeKind.Utc);
        for (int left = from.ReadInt32(); left > 0; left--)
        {
            string path = Path.GetFullPath(from.ReadString(), game);
            var stamp = new FileStamp(from.ReadInt64(), new DateTime(from.ReadInt64(), DateTimeKind.Utc));
            if (OnDisk.Within(path, game) ? Directory.Exists(Path.GetDirectoryName(path)) : path.Equals(history, OnDisk.PathCase))
                _kept.Add(new Kept(path, stamp, file.Position));
            if (stamp.Exists) file.Position += stamp.Length;
        }
        if (from.ReadString() != Mark) throw new InvalidDataException();
        _end = file.Position + 1;
    }

    public static MergeRollback? Left(string game, string history, bool readOnly)
    {
        string path = Path.Combine(game, FileName);
        if (!File.Exists(path)) return null;
        FileStream file;
        try { file = new FileStream(path, FileMode.Open, readOnly ? FileAccess.Read : FileAccess.ReadWrite, FileShare.None); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
        try { return new MergeRollback(game, history, file); }
        catch (Exception ex) when (LcfIO.Failed(ex) || ex is FormatException)
        {
            using (file)
                if (!readOnly && ex is not (UnauthorizedAccessException or IOException and not EndOfStreamException)) Delete(file);
            return null;
        }
    }

    private void Keep(BinaryWriter to, string path, string name)
    {
        var stamp = FileStamp.None;
        byte[] was = File.Exists(path) ? FileStamp.Read(path, out stamp) : [];
        to.Write(name);
        to.Write(stamp.Length);
        to.Write(stamp.WrittenUtc.Ticks);
        to.Flush();
        _kept.Add(new Kept(path, stamp, _file.Position));
        to.Write(was);
    }

    internal void Step()
    {
        long now = Environment.TickCount64;
        RandomAccess.Write(_file.SafeFileHandle, [1], _end - 1);
        if (now - _flushed < FlushMs) return;
        RandomAccess.FlushToDisk(_file.SafeFileHandle);
        _flushed = now;
    }

    private IEnumerable<Kept> Changed() => _kept.Where(kept => FileStamp.Of(kept.Path) != kept.Stamp);

    public List<string> ChangedSince()
    {
        var (first, last) = (_began - Margin, File.GetLastWriteTimeUtc(_file.SafeFileHandle) + Margin);
        return [.. Changed().Where(kept => FileStamp.Of(kept.Path) is { Exists: true } now && (now.WrittenUtc < first || now.WrittenUtc > last))
                            .Select(kept => Path.GetFileName(kept.Path))];
    }

    public string SaveBefore(string? folder)
    {
        var before = Changed().Where(kept => kept.Stamp.Exists && OnDisk.Within(kept.Path, _game)).ToList();
        if (before.Count == 0) return "";
        string name = BeforeName + SafeWrite.TimeOf(_began.ToLocalTime());
        return folder != null ? SaveBefore(before, Path.Combine(folder, name)) : SafeWrite.Kept(_file.Name, _game, (_, backups) => SaveBefore(before, Path.Combine(backups, name)));
    }

    private string SaveBefore(List<Kept> before, string to)
    {
        foreach (var kept in before)
        {
            string file = Path.Combine(to, Path.GetRelativePath(_game, kept.Path));
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            SafeWrite.Update(file, Was(kept));
            File.SetLastWriteTimeUtc(file, kept.Stamp.WrittenUtc);
        }
        return to;
    }

    internal static bool IsBefore(string folder) => folder.StartsWith(BeforeName, StringComparison.OrdinalIgnoreCase);

    public List<string> PutBack()
    {
        SafeWrite.DeleteTemps(_kept.Select(kept => kept.Path), _game);
        return Undo();
    }

    internal List<string> Undo(string? except = null)
    {
        SafeWrite.StopGathering();
        var changed = Changed().Where(kept => !kept.Path.Equals(except, OnDisk.PathCase)).OrderBy(kept => kept.Stamp.Exists).ToList();
        try
        {
            _file.SetLength(_end);
            Step();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return changed.ConvertAll(kept => Path.GetFileName(kept.Path)); }
        var left = new List<string>();
        foreach (var kept in changed)
            try { Undo(kept); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { left.Add(Path.GetFileName(kept.Path)); }
        return left;
    }

    private void Undo(Kept kept)
    {
        if (!kept.Stamp.Exists)
        {
            SafeWrite.Move(() => File.Delete(kept.Path));
            return;
        }
        byte[] was = Was(kept);
        if (SafeWrite.Backups(kept.Path, _game).Concat(SafeWrite.Deleted(kept.Path)).FirstOrDefault(file => !_there.Contains(file) && SafeWrite.Same(file, was)) is { } backup)
            SafeWrite.Restore(backup, kept.Path);
        else SafeWrite.Update(kept.Path, was);
        File.SetLastWriteTimeUtc(kept.Path, kept.Stamp.WrittenUtc);
    }

    private byte[] Was(Kept kept)
    {
        byte[] was = new byte[kept.Stamp.Length];
        _file.Position = kept.At;
        _file.ReadExactly(was);
        return was;
    }

    public void Done() => Delete(_file);

    public void Dispose() => _file.Dispose();

    private static void Delete(FileStream file) => SafeWrite.TryMove(() =>
    {
        file.SetLength(0);
        file.Dispose();
        SafeWrite.TryDelete(file.Name);
    });
}
