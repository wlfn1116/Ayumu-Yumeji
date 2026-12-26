namespace Ayumu_Yumeji.Lcf;

public sealed class StoredFile(string path, string? under, FileStamp stamp)
{
    public string Path { get; } = path;
    public string? Under { get; } = under;
    public FileStamp Stamp { get; private set; } = stamp;

    public string Name => System.IO.Path.GetFileName(Path);
    public FileStamp Now
    {
        get
        {
            var now = FileStamp.Of(Path, Under);
            return now == Stamp || Under == null || SafeWrite.MissingLayer(Path, Under) == null ? now : Stamp;
        }
    }
    internal string ReadPath => FileStamp.ReadFrom(Path, Under);

    internal void CheckUnchanged() => FileChangedException.ThrowIfChanged(Path, Stamp, Now);

    internal string? Write(byte[] bytes, int keep, bool force, Func<string, bool>? same = null)
    {
        var written = SafeWrite.Over(Path, Under, bytes, keep, force ? null : Stamp, same);
        Stamp = written.Stamp;
        return written.Backup;
    }
}
