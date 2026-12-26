using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class TonedPicture
{
    private SeenFile? _file;
    private bool _keyed;
    private Task<Picture?>? _reading;
    private Picture? _plain;
    private Tone _tone;
    private Texture? _toned;

    public bool Reading => _reading != null;

    public Texture? Get(Game game, string? path, bool keyed, Tone tone)
    {
        if (_keyed != keyed || _file?.Still(game, path) != true)
        {
            Release();
            var file = new SeenFile(game, path);
            (_file, _keyed) = (file, keyed);
            if (path != null) _reading = Task.Run(() => file.Load(keyed));
        }
        if (_reading is { } read && UI.Ready(read)) (_reading, _plain) = (null, read.Result);
        if (_plain != null && (_toned == null || tone != _tone))
        {
            _toned?.Release();
            (_toned, _tone) = (new Texture(tone.On(_plain)), tone);
        }
        return _toned;
    }

    public void Release()
    {
        _toned?.Release();
        (_file, _reading, _plain, _toned) = (null, null, null, null);
    }
}
