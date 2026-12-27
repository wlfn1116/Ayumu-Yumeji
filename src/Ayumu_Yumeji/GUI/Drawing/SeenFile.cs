using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class SeenFile(Game game, string? path)
{
    private int _files = game.FilesVersion;
    private readonly FileStamp _stamp = StampOf(path);
    private volatile bool _unread;

    public Picture? Load(bool keyed, bool ownAlpha = false) => Load(keyed, picture => picture, ownAlpha);

    public T? Load<T>(bool keyed, Func<Picture, T> made, bool ownAlpha = false) where T : class
    {
        if (path == null) return null;
        try { return PictureFile.Load(path, keyed, ownAlpha) is { } picture ? made(picture) : null; }
        catch (Exception ex) when (LcfIO.Failed(ex))
        {
            _unread = true;
            return null;
        }
    }

    public bool Still(Game game, string? now)
    {
        if (now != path) return false;
        if (_files == game.FilesVersion) return true;
        if (_unread || StampOf(path) != _stamp) return false;
        _files = game.FilesVersion;
        return true;
    }

    private static FileStamp StampOf(string? path) => path == null ? FileStamp.None : FileStamp.Of(path);
}
