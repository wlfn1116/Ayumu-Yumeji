using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class TilePalettes
{
    public const int Columns = 6;

    private string _file = "\0";
    private Task<(Picture Lower, Picture Upper, Picture Water)?>? _reading;
    private (Picture Lower, Picture Upper, Picture Water)? _made;
    private Texture? _lower, _upper, _water;

    public Texture? Tiles(Game game, string file, bool upper) =>
        Made(game, file) is not { } made ? null : upper ? _upper ??= new Texture(made.Upper) : _lower ??= new Texture(made.Lower);

    public Texture? Water(Game game, string file) => Made(game, file) is { } made ? _water ??= new Texture(made.Water) : null;

    private (Picture Lower, Picture Upper, Picture Water)? Made(Game game, string file)
    {
        if (_file != file)
        {
            Release();
            _file = file;
            string? path = game.Asset("ChipSet", file);
            _reading = path == null ? null : Task.Run(() =>
            {
                if (PictureFile.Load(path, keyed: true) is not { } picture) return ((Picture, Picture, Picture)?)null;
                var set = new TileSet(picture, new Chipset());
                return (set.Palette(false, Columns), set.Palette(true, Columns), set.WaterFrames());
            });
        }
        if (_reading is { IsCompleted: true } done)
        {
            _made = done.Result;
            _reading = null;
        }
        return _made;
    }

    public void Release()
    {
        _lower?.Release();
        _upper?.Release();
        _water?.Release();
        (_file, _reading, _made, _lower, _upper, _water) = ("\0", null, null, null, null, null);
    }
}
