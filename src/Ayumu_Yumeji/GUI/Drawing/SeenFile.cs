using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class SeenFile(Game game, string? path)
{
    private int _files = game.FilesVersion;
    private readonly FileStamp _stamp = StampOf(path);

    public bool Still(Game game, string? now)
    {
        if (now != path) return false;
        if (_files == game.FilesVersion) return true;
        if (StampOf(path) != _stamp) return false;
        _files = game.FilesVersion;
        return true;
    }

    private static FileStamp StampOf(string? path) => path == null ? FileStamp.None : FileStamp.Of(path);
}
