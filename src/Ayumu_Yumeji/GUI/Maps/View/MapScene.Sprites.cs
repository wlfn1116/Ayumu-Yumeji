using System.Numerics;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MapScene
{
    private const int UsualSide = 24, UsualHeight = 32, LeastParallax = 32;
    private readonly Dictionary<string, Task<Picture?>> _reading = new(StringComparer.OrdinalIgnoreCase);
    private Task<Picture?>? _parallaxReading;

    public int LargestSprite { get; private set; } = UsualHeight;

    public (Texture Texture, Picture Picture, uint Key)? CharSet(string name)
    {
        if (_charSets.TryGetValue(name, out var sheet)) return sheet;
        if (!_reading.TryGetValue(name, out var task))
        {
            if (Asset("CharSet", name) is not { } file) return _charSets[name] = null;
            _reading[name] = task = Task.Run(() => file.Load(keyed: true, read => CharSetGrid.Whole(name, read)));
        }
        if (!UI.Ready(task)) return null;
        _reading.Remove(name);
        sheet = null;
        if (task.Result is { } picture)
        {
            int clear = Array.FindIndex(picture.Pixels, pixel => pixel >> 24 == 0);
            sheet = (new Texture(picture), picture, clear < 0 ? 0u : picture.Pixels[clear] | 0xFF000000u);
            var grid = CharSetGrid.Of(name, picture.Width, picture.Height);
            LargestSprite = Math.Max(LargestSprite, Math.Max(grid.Width, grid.Height));
        }
        _charSets[name] = sheet;
        return sheet;
    }

    public bool ReadsCharSet(string name) => _reading.ContainsKey(name);

    private bool Empty(string name, Picture picture, int x, int y, int width, int height)
    {
        var key = (name, x, y, width, height);
        return _empty.TryGetValue(key, out bool empty) ? empty : _empty[key] = picture.Empty(x, y, width, height);
    }

    private Sprite TileSprite(TileSet tiles, int x, int y, int side) => Cut(_chipsetTexture ??= new Texture(tiles.Picture), x, y, side, side);

    public Texture? Parallax
    {
        get
        {
            if (_parallaxTried) return _parallax;
            if (_parallaxReading == null)
            {
                if (!Map.HasParallax || Asset("Panorama", Map.ParallaxName) is not { } file)
                {
                    _parallaxTried = true;
                    return null;
                }
                _parallaxReading = Task.Run(() => file.Load(keyed: false, read => read.Repeated(LeastParallax)));
            }
            if (!UI.Ready(_parallaxReading)) return null;
            _parallaxTried = true;
            if (_parallaxReading.Result is { } picture) _parallax = new Texture(picture);
            return _parallax;
        }
    }

    private (Texture Sheet, Picture Picture, uint Key, int X, int Y, int Width, int Height)? Frame(EventPage page, int step, int direction)
    {
        if (page.CharIndex is < 0 or > 7 || CharSet(page.CharSet) is not { } found) return null;
        var grid = CharSetGrid.Of(page.CharSet, found.Texture.Width, found.Texture.Height);
        int width = grid.Width, height = grid.Height;
        var (x, y) = grid.Frame(page.CharIndex, step, direction);
        return x + width > found.Texture.Width || y + height > found.Texture.Height ? null : (found.Texture, found.Picture, found.Key, x, y, width, height);
    }

    private static Sprite Cut(Texture texture, int x, int y, int width, int height) =>
        new(texture, new Vector2((float)x / texture.Width, (float)y / texture.Height),
            new Vector2((float)(x + width) / texture.Width, (float)(y + height) / texture.Height), width, height);

    public Sprite? GameSprite(EventPage page, long ticks)
    {
        if (page.UsesTile) return Tiles?.EventTile(page) is { } tile ? TileSprite(Tiles, tile.X, tile.Y, TileSet.Size) : null;
        var (step, direction) = page.Shown(ticks);
        if (Frame(page, step, direction) is not { } frame || Empty(page.CharSet, frame.Picture, frame.X, frame.Y, frame.Width, frame.Height)) return null;
        return Cut(frame.Sheet, frame.X, frame.Y, frame.Width, frame.Height);
    }

    public bool DrawsNothing(EventPage page)
    {
        if (page.UsesTile) return Tiles?.EventTile(page) == null;
        if (CharSet(page.CharSet) == null) return !ReadsCharSet(page.CharSet);
        for (int i = 0; i < page.ShownFrames; i++)
        {
            var (step, direction) = page.ShownFrame(i);
            if (Frame(page, step, direction) is { } frame && !Empty(page.CharSet, frame.Picture, frame.X, frame.Y, frame.Width, frame.Height)) return false;
        }
        return true;
    }

    public Sprite? EditorSprite(EventPage page, int num, int den)
    {
        if (page.UsesTile)
            return Tiles?.EventTile(page) is { } tile && !Empty("", Tiles.Picture, tile.X + 2, tile.Y + 2, 12, 12) ? TileSprite(Tiles, tile.X + 2, tile.Y + 2, 12) : null;
        if (Frame(page, Math.Clamp(page.Pattern, 0, 2), Math.Clamp(page.Direction, 0, 3)) is not { } frame) return null;
        int side = Math.Min(frame.Width, frame.Height), x = frame.X + (frame.Width - side) / 2, y = frame.Y + (frame.Height - side) / 2;
        if (Empty(page.CharSet, frame.Picture, x, y, side, side)) return null;
        (num, den) = MapCanvas.Reduced(UsualSide * num, side * den);
        if (den == 1) return Cut(frame.Sheet, x, y, side, side) with { Backing = frame.Key };
        if (!_scaledSets.TryGetValue((frame.Picture, num, den), out var scaled))
            _scaledSets[(frame.Picture, num, den)] = scaled = new Texture(frame.Picture.Scaled(num, den));
        return Cut(scaled, x * num / den, y * num / den, side * num / den, side * num / den) with { Backing = frame.Key };
    }
}
