using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class TilePalettes
{
    private SeenFile? _source;
    private Task<(Picture Lower, Picture Upper, Picture Water)?>? _reading;
    private (Picture Lower, Picture Upper, Picture Water)? _made;
    private Texture? _lower, _upper, _water;

    public Texture? Tiles(Game game, string file, bool upper) =>
        Made(game, file) is not { } made ? null : upper ? _upper ??= new Texture(made.Upper) : _lower ??= new Texture(made.Lower);

    public Texture? Water(Game game, string file) => Made(game, file) is { } made ? _water ??= new Texture(made.Water) : null;

    private (Picture Lower, Picture Upper, Picture Water)? Made(Game game, string file)
    {
        string? path = game.Asset("ChipSet", file);
        if (_source?.Still(game, path) != true)
        {
            Release();
            _source = new SeenFile(game, path);
            _reading = path == null ? null : Read(_source);
        }
        if (_reading is { } read && UI.Ready(read))
        {
            _made = read.Result;
            _reading = null;
        }
        return _made;
    }

    private static Task<(Picture Lower, Picture Upper, Picture Water)?> Read(SeenFile file) => Task.Run(() =>
    {
        if (file.Load(keyed: true) is not { } picture) return ((Picture, Picture, Picture)?)null;
        var set = new TileSet(picture, new Chipset());
        return (set.Palette(false), set.Palette(true), set.WaterFrames());
    });

    public void Release()
    {
        _lower?.Release();
        _upper?.Release();
        _water?.Release();
        (_source, _reading, _made, _lower, _upper, _water) = (null, null, null, null, null, null);
    }
}
