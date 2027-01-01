namespace Ayumu_Yumeji.Lcf;

public static class MapPicture
{
    public static Picture Render(Game game, Map map, IPageState pages)
    {
        int width = map.Width * TileSet.Size, height = map.Height * TileSet.Size;
        PictureFile.CheckPixels(width, height, FileLimits.MapPicturePixels);
        var read = new Dictionary<string, Picture?>(StringComparer.OrdinalIgnoreCase);
        Picture? Load(string folder, string name, bool keyed)
        {
            if (game.Asset(folder, name) is not { } path) return null;
            if (!read.TryGetValue(path, out var picture)) read[path] = picture = PictureFile.Load(path, keyed);
            return picture;
        }
        var canvas = new uint[width * height];
        new Scene(game, map, pages, Load).Region(canvas, 0, 0, width, height);
        return new Picture(width, height, canvas);
    }

    public static (int Layer, int Y, int X) Depth(EventPage? page, int x, int y) => (page?.Layer ?? 0, y, x);

    private readonly record struct Graphic(Picture Sheet, int X, int Y, int Width, int Height);

    private static Graphic? GraphicOf(EventPage page, TileSet? tiles, Func<string, string, bool, Picture?> load)
    {
        if (page.UsesTile) return tiles?.EventTile(page) is { } tile ? new(tiles.Picture, tile.X, tile.Y, TileSet.Size, TileSet.Size) : null;
        if (load("CharSet", page.CharSet, true) is not { } sheet) return null;
        var grid = CharSetGrid.Of(page.CharSet, sheet.Width, sheet.Height);
        var (pattern, direction) = page.Shown(0);
        var (x, y) = grid.Frame(page.CharIndex, pattern, direction);
        return new(sheet, x, y, grid.Width, grid.Height);
    }

    private static void Sprite(uint[] canvas, int wide, int tall, int footX, int footY, Graphic graphic, bool translucent)
    {
        var (sheet, sx, sy, width, height) = graphic;
        int dx = footX - width / 2, dy = footY - height;
        if (dx >= wide || dy >= tall || dx + width <= 0 || footY <= 0) return;
        for (int y = 0; y < height; y++)
        {
            int ty = dy + y, fy = sy + y;
            if (ty < 0 || ty >= tall || fy < 0 || fy >= sheet.Height) continue;
            for (int x = 0; x < width; x++)
            {
                int tx = dx + x, fx = sx + x;
                if (tx < 0 || tx >= wide || fx < 0 || fx >= sheet.Width) continue;
                uint pixel = sheet.Pixels[fy * sheet.Width + fx], alpha = pixel >> 24;
                if (alpha == 0) continue;
                if (translucent) alpha = alpha * EventPage.TranslucentAlpha / 255;
                canvas[ty * wide + tx] = alpha == 255 ? pixel : Picture.Over(pixel, canvas[ty * wide + tx], alpha);
            }
        }
    }

    internal sealed class Scene
    {
        private readonly Map _map;
        private readonly TileSet? _tiles;
        private readonly Picture? _back;
        private readonly (int X, int Y, EventPage Page, Graphic Graphic)[] _sprites;

        public Scene(Game game, Map map, IPageState pages, Func<string, string, bool, Picture?> load)
        {
            _map = map;
            if (game.Database.Chipsets.TryGetValue(map.ChipsetId, out var chipset) && load("ChipSet", chipset.File, true) is { } chips)
                _tiles = new TileSet(chips, chipset);
            _back = map.HasParallax ? load("Panorama", map.ParallaxName, false) : null;
            int across = map.LoopsHorizontally ? 1 : 0, down = map.LoopsVertically ? 1 : 0;
            var sprites = new List<(int X, int Y, EventPage Page, Graphic Graphic)>();
            foreach (var ev in map.Events.Values)
            {
                if (PageRules.Active(ev, pages, game.Database.Is2003) is not { } page || GraphicOf(page, _tiles, load) is not { } graphic) continue;
                var (x, y) = map.Square(ev.X, ev.Y);
                for (int turnY = -down; turnY <= down; turnY++)
                    for (int turnX = -across; turnX <= across; turnX++) sprites.Add((x + turnX * map.Width, y + turnY * map.Height, page, graphic));
            }
            _sprites = [.. sprites.OrderBy(sprite => Depth(sprite.Page, sprite.X, sprite.Y))];
        }

        public void Region(uint[] canvas, int left, int top, int wide, int tall)
        {
            const int size = TileSet.Size;
            if (_back is { } back)
                for (int y = 0; y < tall; y++)
                {
                    int from = Map.Wrapped(top + y, back.Height) * back.Width;
                    for (int x = 0; x < wide; x++) canvas[y * wide + x] = back.Pixels[from + Map.Wrapped(left + x, back.Width)];
                }
            else Array.Fill(canvas, 0xFF000000, 0, wide * tall);

            int across = wide / size, down = tall / size, firstX = left / size, firstY = top / size;
            if (left < 0 && left % size != 0) firstX--;
            if (top < 0 && top % size != 0) firstY--;
            int Column(int x) => _map.LoopsHorizontally ? Map.Wrapped(firstX + x, _map.Width) : firstX + x >= 0 && firstX + x < _map.Width ? firstX + x : -1;
            int Row(int y) => _map.LoopsVertically ? Map.Wrapped(firstY + y, _map.Height) : firstY + y >= 0 && firstY + y < _map.Height ? firstY + y : -1;
            var tiles = _tiles;

            void Layer(bool above)
            {
                if (tiles == null) return;
                for (int y = 0; y < down; y++)
                {
                    int row = Row(y);
                    if (row < 0) continue;
                    for (int x = 0; x < across; x++)
                    {
                        int column = Column(x);
                        if (column < 0) continue;
                        int lower = TileId.InLower(_map.LowerAt(column, row)), upper = TileId.InUpper(_map.UpperAt(column, row));
                        if (tiles.LowerAbove(lower) == above) tiles.Draw(canvas, wide, x * size, y * size, lower, 0, 0);
                        if (tiles.UpperAbove(upper) == above) tiles.Draw(canvas, wide, x * size, y * size, upper, 0, 0);
                    }
                }
            }

            void Events(bool above)
            {
                foreach (var (x, y, page, graphic) in _sprites)
                    if (page.Layer >= 2 == above) Sprite(canvas, wide, tall, x * size + size / 2 - left, (y + 1) * size - top, graphic, page.Translucent);
            }

            Layer(above: false);
            Events(above: false);
            Layer(above: true);
            Events(above: true);
        }
    }
}
