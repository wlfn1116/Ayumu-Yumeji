using System.Globalization;
using System.Text.RegularExpressions;

namespace Ayumu_Yumeji.Lcf;

public static partial class SafeWrite
{
    private const int AbsentAfterMs = 2000;
    private static readonly Dictionary<string, Task<bool>> Drives = new(StringComparer.OrdinalIgnoreCase);
    private static (Task Task, CancellationTokenSource Stop) _gathering = (Task.CompletedTask, new());

    public static bool BackupsApart { get; set; }
    public static string BackupFolder { get; set; } = "";

    private static (string? Backup, List<string> Older) Backup(string path, string? game) => Kept(path, game, (beside, folder) =>
    {
        if (folder != beside && (game == null ? Game.IsRpgMakerGame(beside) : !OnDisk.Within(beside, BackupsOf(game)))) Gather(beside, folder);
        var made = Dated(path, game);
        string time = TimeOf(DateTime.Now), named = Path.Combine(folder, Path.GetFileName(path));
        for (int n = made.Find(backup => backup.Time == time).N + 1; ; n++)
        {
            string backup = n == 1 ? $"{named}.{time}.bak" : $"{named}.{time}-{n}.bak";
            if (File.Exists(backup)) continue;
            try
            {
                Copy(path, backup);
                return (backup, made.ConvertAll(older => older.File));
            }
            catch (IOException) when (File.Exists(backup) && n < 1000) { }
        }
    });

    internal static string TimeOf(DateTime time) => time.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);

    internal static void KeepOriginal(string path, string game)
    {
        if (!File.Exists(path)) return;
        string name = Path.GetFileName(path) + ".bak";
        Kept(path, game, (beside, folder) =>
        {
            string kept = Path.Combine(folder, name), before = Path.Combine(beside, name);
            if (File.Exists(kept) || InBackupFolder(beside, game, name).Length > 0) return kept;
            if (File.Exists(before)) File.Move(before, kept);
            else Copy(path, kept);
            return kept;
        });
    }

    internal static T Kept<T>(string path, string? game, Func<string, string, T> keep)
    {
        string beside = Path.GetDirectoryName(Path.GetFullPath(path))!;
        if (BackupsApart)
            try
            {
                string apart = Apart(beside, game);
                if (Reaches(apart, beside))
                {
                    Directory.CreateDirectory(apart);
                    return keep(beside, apart);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return keep(beside, beside);
    }

    public static string BackupsOf(string game) => Apart(Path.GetFullPath(game), null);

    public static bool CanHoldBackups(string folder)
    {
        string[] names = folder[Path.GetPathRoot(folder)!.Length..].Split(Path.DirectorySeparatorChar);
        if (names.Any(name => name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)) return false;
        string? there = folder;
        while (there != null && !Path.Exists(there)) there = Path.GetDirectoryName(there);
        return Directory.Exists(there);
    }

    public static bool StayedBeside(string path, string backup) =>
        BackupsApart && Path.GetDirectoryName(Path.GetFullPath(path))! is var beside && Path.GetDirectoryName(backup) == beside && BackupsOf(beside) != beside;

    private static string Apart(string beside, string? game)
    {
        string home = Path.GetFullPath(game ?? beside);
        string folder = Path.GetFullPath(Path.IsPathFullyQualified(BackupFolder) ? BackupFolder : OnDisk.Place(home, BackupFolder), home);
        if (!OnDisk.Within(folder, home)) folder = Path.Combine(folder, NameOfGame(home));
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.Combine(folder, Path.GetRelativePath(home, beside))));
    }

    private static string NameOfGame(string home)
    {
        string[] names = home.Split([Path.DirectorySeparatorChar, Path.VolumeSeparatorChar], StringSplitOptions.RemoveEmptyEntries);
        return names.Length > 1 ? $"{names[^1]} ({string.Join(" - ", names[..^1])})" : string.Concat(names);
    }

    public static bool Reaches(string folder, string? beside = null)
    {
        if (beside != null && PlayFolder.SameDrive(folder, beside)) return true;
        string drive = Path.GetPathRoot(Path.GetFullPath(folder))!;
        lock (Drives)
        {
            if (Drives.TryGetValue(drive, out var asking) && !asking.IsCompleted) return false;
            Drives[drive] = asking = Task.Run(() => Directory.Exists(drive));
            return asking.Wait(AbsentAfterMs) && asking.Result;
        }
    }

    private static void Gather(string beside, string apart)
    {
        string[] files = [.. Directory.GetFiles(beside, "*.bak").Where(file => BackedUp(file) != null)];
        if (PlayFolder.SameDrive(beside, apart))
            foreach (string file in files)
                try { File.Move(file, Path.Combine(apart, Path.GetFileName(file))); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        else if (files.Length > 0)
            lock (Drives)
            {
                if (!_gathering.Task.IsCompleted) return;
                var stop = new CancellationTokenSource();
                _gathering = (Task.Run(() => Gather(files, apart, stop.Token)), stop);
            }
    }

    private static void Gather(string[] files, string apart, CancellationToken stop)
    {
        foreach (string file in files)
        {
            if (stop.IsCancellationRequested) return;
            string to = Path.Combine(apart, Path.GetFileName(file));
            try
            {
                if (!File.Exists(to)) Copy(file, to);
                if (Same(to, File.ReadAllBytes(file))) TryDelete(file);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (!Reaches(apart, file)) return;
            }
        }
    }

    public static void StopGathering()
    {
        lock (Drives) _gathering.Stop.Cancel();
        _gathering.Task.Wait(AbsentAfterMs);
    }

    public static void GameMoved(string from, string to)
    {
        var (was, now) = (BackupsOf(from), BackupsOf(to));
        if (BackupsApart && Reaches(was, to) && Directory.Exists(was) && !Directory.Exists(now)) TryMove(() => Directory.Move(was, now));
    }

    internal static void Restore(string backup, string path)
    {
        if (PlayFolder.SameDrive(backup, path)) Move(() => File.Move(backup, path, overwrite: true));
        else
        {
            Copy(backup, path, overwrite: true);
            TryDelete(backup);
        }
    }

    internal static string[] InBackupFolder(string beside, string? game, string pattern = "*")
    {
        string apart = BackupFolder.Length > 0 ? Apart(beside, game) : beside;
        if (apart == beside || !(BackupsApart ? Reaches(apart, beside) : OnDisk.Within(apart, game ?? beside))) return [];
        try { return Directory.Exists(apart) ? Directory.GetFiles(apart, pattern) : []; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; }
    }

    internal static List<string> Backups(string path, string? game = null) => Dated(path, game).ConvertAll(backup => backup.File);

    internal static void DeleteOldest(IEnumerable<string> paths, int keep, string game)
    {
        foreach (string stale in paths.SelectMany(path => Backups(path, game).Skip(keep))) TryDelete(stale);
    }

    private static List<(string Time, int N, string File)> Dated(string path, string? game)
    {
        string full = Path.GetFullPath(path), name = Path.GetFileName(full), beside = Path.GetDirectoryName(full)!, pattern = name + ".*.bak";
        var backups = new List<(string Time, int N, string File)>();
        foreach (string file in Directory.EnumerateFiles(beside, pattern).Concat(InBackupFolder(beside, game, pattern)).DistinctBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase))
            if (BackupName().Match(Path.GetFileName(file)) is { Success: true } parts && parts.Groups["of"].ValueSpan.Equals(name, StringComparison.OrdinalIgnoreCase))
                backups.Add((parts.Groups["time"].Value, parts.Groups["n"].Success ? int.Parse(parts.Groups["n"].ValueSpan, CultureInfo.InvariantCulture) : 1, file));
        string now = TimeOf(DateTime.Now);
        return [.. backups.OrderBy(backup => string.CompareOrdinal(backup.Time, now) > 0).ThenByDescending(backup => backup.Time, StringComparer.Ordinal).ThenByDescending(backup => backup.N)];
    }

    [GeneratedRegex(@"^(?<of>.+)\.(?<time>[0-9]{8}-[0-9]{6})(-(?<n>[0-9]{1,9}))?\.bak$", RegexOptions.IgnoreCase | RegexOptions.ExplicitCapture)]
    private static partial Regex BackupName();

    internal static string? BackedUp(string backup) => BackupName().Match(Path.GetFileName(backup)) is { Success: true } parts ? parts.Groups["of"].Value : null;
}
