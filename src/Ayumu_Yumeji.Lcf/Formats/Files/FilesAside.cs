namespace Ayumu_Yumeji.Lcf;

internal sealed class FilesAside
{
    private readonly List<(string From, string To)> _files = [];

    public void Take(string path)
    {
        try { _files.Add((path, SafeWrite.SetAside(path))); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { throw new IOException($"{Path.GetFileName(path)} could not be deleted. {ex.Message}", ex); }
    }

    public void Delete() => _files.ForEach(file => SafeWrite.TryMove(() =>
    {
        new FileInfo(file.To).IsReadOnly = false;
        File.Delete(file.To);
    }));

    public void PutBack(Exception failed, IEnumerable<string>? made = null)
    {
        string left = "";
        if (Failing(_files, file => File.Move(file.To, file.From, overwrite: false), file => OnDisk.CopyWritable(file.To, file.From)) is { Count: > 0 } aside)
            left += $" {Named(aside.Select(file => file.From))} could not be put back and {(aside.Count == 1 ? "stays" : "stay")} in the game folder with \".deleted\" added to {(aside.Count == 1 ? "its name" : "their names")}.";
        if (Failing(made ?? [], File.Delete) is { Count: > 0 } undeleted) left += $" {Named(undeleted)} could not be deleted again.";
        if (left.Length > 0) throw new IOException($"{failed.Message.TrimEnd('.')}.{left}", failed);

        static List<T> Failing<T>(IEnumerable<T> files, params Action<T>[] ways) => [.. files.Where(file => !ways.Any(way => SafeWrite.TryMove(() => way(file))))];
        static string Named(IEnumerable<string> paths) => Words.Listed(paths.Select(path => Path.GetFileName(path)), 3);
    }
}
