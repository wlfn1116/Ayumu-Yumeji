using System.Numerics;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed record ChunkTextures(Texture? Below, Texture? Above, int Width, int Height);

internal readonly record struct Sprite(Texture Texture, Vector2 Uv0, Vector2 Uv1, int Width, int Height, uint Backing = 0);

internal sealed partial class MapScene : IDisposable
{
    public const int ChunkTiles = 32;
    public const int FrameBudget = 8 * ChunkTiles * ChunkTiles * (TileSet.Size * TileSet.Size + 1);
    public const int SeeThroughAlpha = 128;
    public static long MostBytes { get; set; } = 512L << 20;

    private readonly Game _game;
    private readonly Game? _beside;
    private readonly TileArt _art;
    private readonly List<(string Folder, string Name, SeenFile File)> _files = [];
    private (int Database, int Files) _checked;
    public Map Map { get; }
    public TileSet? Tiles { get; }
    public string? Problem { get; }

    private readonly int _chunksX, _chunksY;
    private readonly int[][] _waterCells, _animatedCells;
    private readonly Block?[]?[] _blocks = new Block?[2 * Details][];
    private long _bytes;
    private bool _card, _cardFailed;
    private CardAtlas? _atlas;
    private int[] _cells = [];
    private readonly Dictionary<string, (Texture Texture, Picture Picture, uint Key)?> _charSets = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(Picture Picture, int Num, int Den), Texture> _scaledSets = [];
    private (int Tile, Texture Texture)? _gridDashes;
    private readonly Dictionary<(string Name, int X, int Y, int Width, int Height), bool> _empty = [];
    private Texture? _chipsetTexture, _parallax;
    private bool _parallaxTried;
    private long _frame;
    private readonly List<int> _scanWater = [], _scanAnimated = [];
    private readonly Dictionary<long, int> _squares = [];
    private uint[] _squarePixels = new uint[256 * 2 * SquarePixels];
    private bool[] _squareAbove = new bool[256];
    private readonly uint[] _belowSquare = new uint[SquarePixels], _aboveSquare = new uint[SquarePixels], _upperSquare = new uint[SquarePixels];
    private Texture? _lowerPalette, _upperPalette;

    public MapScene(Game game, Map map, TileArt? art = null, Game? beside = null)
    {
        (_game, _beside) = (game, beside);
        Map = map;
        _chunksX = (map.Width + ChunkTiles - 1) / ChunkTiles;
        _chunksY = (map.Height + ChunkTiles - 1) / ChunkTiles;
        _waterCells = new int[_chunksX * _chunksY][];
        _animatedCells = new int[_chunksX * _chunksY][];
        Array.Fill(_waterCells, []);
        Array.Fill(_animatedCells, []);

        _art = art ?? TileArt.Load(game, map);
        (Tiles, Problem) = (_art.Tiles, _art.Problem);
        if (Tiles != null) ScanAnimation();
    }

    private string? Find(string folder, string name) => _game.Asset(folder, name) ?? _beside?.Asset(folder, name);

    private SeenFile? Asset(string folder, string name)
    {
        string? path = Find(folder, name);
        var file = new SeenFile(_game, path);
        _files.Add((folder, name, file));
        return path == null ? null : file;
    }

    public bool UpToDate()
    {
        var now = (_game.Database.Version, _game.FilesVersion);
        if (now == _checked) return true;
        if (!_art.Still(_game, Map) || !_files.TrueForAll(seen => seen.File.Still(_game, Find(seen.Folder, seen.Name)))) return false;
        _checked = now;
        return true;
    }

    private void ScanAnimation()
    {
        for (int cy = 0; cy < _chunksY; cy++)
            for (int cx = 0; cx < _chunksX; cx++) ScanBlock(cx, cy);
    }

    private (int Across, int Down) TilesIn(int cx, int cy) => (Math.Min(ChunkTiles, Map.Width - cx * ChunkTiles), Math.Min(ChunkTiles, Map.Height - cy * ChunkTiles));

    private IEnumerable<(int At, int Square)> SquaresIn(int cx, int cy)
    {
        var (across, down) = TilesIn(cx, cy);
        for (int ty = 0; ty < down; ty++)
            for (int tx = 0; tx < across; tx++) yield return (tx + ty * ChunkTiles, cx * ChunkTiles + tx + (cy * ChunkTiles + ty) * Map.Width);
    }

    private void ScanBlock(int cx, int cy)
    {
        _scanWater.Clear();
        _scanAnimated.Clear();
        foreach (var (at, square) in SquaresIn(cx, cy))
        {
            int id = Map.Lower[square];
            if (TileId.IsWater(id)) _scanWater.Add(at);
            else if (TileId.IsAnimated(id)) _scanAnimated.Add(at);
        }
        int index = cx + cy * _chunksX;
        _waterCells[index] = [.. _scanWater];
        _animatedCells[index] = [.. _scanAnimated];
    }

    // The game's 20x15 screen keeps the party on the 10th square across and the 8th down, and stops at the edges of a map that doesn't loop.
    // A square below 0 means unknown, and the middle of the map is used.
    public static (int Left, int Top, int Wide, int High) Screen(Map map, int x, int y)
    {
        bool known = x >= 0 && y >= 0;
        int left = (known ? x : map.Width / 2) - 9, top = (known ? y : map.Height / 2) - 7;
        int wide = Math.Min(20, map.Width), high = Math.Min(15, map.Height);
        return (known && map.LoopsHorizontally ? left : Math.Clamp(left, 0, map.Width - wide), known && map.LoopsVertically ? top : Math.Clamp(top, 0, map.Height - high), wide, high);
    }

    public void Prepare(int left, int top, int wide, int high, CancellationToken cancel)
    {
        static IEnumerable<int> Along(int from, int count, int side) => Enumerable.Range(from, count).Select(at => Map.Wrapped(at, side) / ChunkTiles).Distinct();

        if (Tiles == null) return;
        foreach (int cy in Along(top, high, Map.Height))
            foreach (int cx in Along(left, wide, Map.Width))
            {
                cancel.ThrowIfCancellationRequested();
                foreach (var (_, square) in SquaresIn(cx, cy)) Square(Map.Lower[square], Map.Upper[square], 0, 0);
            }
    }

    public int ChunksX => _chunksX;
    public int ChunksY => _chunksY;

    public bool SeeThrough { get; set; }

    private const int Details = 4;

    private static int DetailFor(float zoom) => zoom switch { 0.25f => 2, 0.125f => 3, _ => 0 };

    private static int Side(int detail) => detail == 0 ? TileSet.Size : 2 * TileSet.Size >> detail;

    private static int Taken(int detail, int n) => detail == 0 ? n : (n >> 1 << detail) + (1 << detail - 1) - 1 + (n & 1);

    private sealed class Block
    {
        public Texture? Below, Above;
        public ChunkTextures? Drawn;
        public int Water, Animated;
        public bool Stale;
        public long Used;
    }

    public void NextFrame()
    {
        _frame++;
        if (MostBytes > 0 && _bytes > MostBytes) Trim();
    }

    public ChunkTextures? Chunk(int cx, int cy, int waterFrame, int animatedFrame, float zoom, ref int budget)
    {
        if (Tiles == null || cx < 0 || cy < 0 || cx >= _chunksX || cy >= _chunksY) return null;
        if ((CardTiles.On && !_cardFailed) != _card)
        {
            Drop(null);
            _card = !_card;
            if (!_card) ReleaseAtlas();
        }
        int index = cx + cy * _chunksX, detail = DetailFor(zoom);
        var blocks = _blocks[SeeThrough ? Details + detail : detail] ??= new Block?[_chunksX * _chunksY];
        var block = blocks[index];
        if (block == null || block.Stale)
        {
            if (budget <= 0)
            {
                block?.Used = _frame;
                return block?.Drawn ?? StandIn(index);
            }
            block ??= blocks[index] = new Block();
            budget -= Paint(block, cx, cy, detail, null, waterFrame, animatedFrame);
            (block.Water, block.Animated, block.Stale) = (waterFrame, animatedFrame, false);
        }
        else
        {
            if (block.Water != waterFrame && budget > 0)
            {
                if (_waterCells[index].Length > 0) budget -= Paint(block, cx, cy, detail, _waterCells[index], waterFrame, animatedFrame);
                block.Water = waterFrame;
            }
            if (block.Animated != animatedFrame && budget > 0)
            {
                if (_animatedCells[index].Length > 0) budget -= Paint(block, cx, cy, detail, _animatedCells[index], waterFrame, animatedFrame);
                block.Animated = animatedFrame;
            }
        }
        block.Used = _frame;
        return block.Drawn;
    }

    private ChunkTextures? StandIn(int index)
    {
        for (int n = 0; n < _blocks.Length; n++)
            if (_blocks[(n + (SeeThrough ? Details : 0)) % _blocks.Length]?[index] is { Drawn: { } drawn } other)
            {
                other.Used = _frame;
                return drawn;
            }
        return null;
    }

    private int Paint(Block block, int cx, int cy, int detail, int[]? only, int waterFrame, int animatedFrame)
    {
        if (_card) return PaintOnCard(block, cx, cy, detail, only, waterFrame, animatedFrame);
        var (tilesX, tilesY) = TilesIn(cx, cy);
        int side = Side(detail), width = tilesX * side, height = tilesY * side;
        var below = (block.Below ?? Add(block, new Texture(width, height), above: false, tilesX, tilesY)).Pixels;
        var above = block.Above != null ? block.Above.Pixels : default;
        int count = only?.Length ?? tilesX * tilesY, left = int.MaxValue, top = int.MaxValue, right = -1, bottom = -1;
        for (int n = 0; n < count; n++)
        {
            var (tx, ty, slot) = SquareOf(cx, cy, only, n, waterFrame, animatedFrame);
            Put(_squarePixels.AsSpan(slot * 2 * SquarePixels, SquarePixels), below, width, tx * side, ty * side, detail);
            if (block.Above == null && _squareAbove[slot]) above = Add(block, new Texture(width, height), above: true, tilesX, tilesY).Pixels;
            if (block.Above != null) Put(_squarePixels.AsSpan(slot * 2 * SquarePixels + SquarePixels, SquarePixels), above, width, tx * side, ty * side, detail);
            (left, top, right, bottom) = (Math.Min(left, tx), Math.Min(top, ty), Math.Max(right, tx), Math.Max(bottom, ty));
        }
        if (count > 0)
        {
            block.Below!.Changed(left * side, top * side, (right - left + 1) * side, (bottom - top + 1) * side);
            block.Above?.Changed(left * side, top * side, (right - left + 1) * side, (bottom - top + 1) * side);
        }
        return count * (side * side + 1);
    }

    private Texture Add(Block block, Texture texture, bool above, int tilesX, int tilesY)
    {
        if (above) block.Above = texture;
        else block.Below = texture;
        _bytes += (long)texture.Width * texture.Height * 4;
        block.Drawn = new ChunkTextures(block.Below!, block.Above, tilesX * TileSet.Size, tilesY * TileSet.Size);
        return texture;
    }

    private (int X, int Y, int Slot) SquareOf(int cx, int cy, int[]? only, int n, int waterFrame, int animatedFrame)
    {
        int tilesX = TilesIn(cx, cy).Across, at = only?[n] ?? n % tilesX + n / tilesX * ChunkTiles;
        int tx = at % ChunkTiles, ty = at / ChunkTiles, square = cx * ChunkTiles + tx + (cy * ChunkTiles + ty) * Map.Width, lower = Map.Lower[square];
        return (tx, ty, Square(lower, Map.Upper[square], TileId.IsWater(lower) ? waterFrame : 0, TileId.IsAnimated(lower) ? animatedFrame : 0));
    }

    private const int CardSquare = 64, CardBlock = 128;

    private int PaintOnCard(Block block, int cx, int cy, int detail, int[]? only, int waterFrame, int animatedFrame)
    {
        var (tilesX, tilesY) = TilesIn(cx, cy);
        int side = Side(detail), width = tilesX * side, height = tilesY * side;
        int count = only?.Length ?? tilesX * tilesY;
        if (_cells.Length < count * 3) _cells = new int[count * 3];
        bool above = false;
        for (int n = 0; n < count; n++)
        {
            var (tx, ty, slot) = SquareOf(cx, cy, only, n, waterFrame, animatedFrame);
            (_cells[n * 3], _cells[n * 3 + 1], _cells[n * 3 + 2]) = (tx, ty, slot);
            above |= _squareAbove[slot];
        }
        if (!(_atlas ??= new CardAtlas()).Sync(_squarePixels, _squares.Count))
        {
            _cardFailed = true;
            _card = false;
            Drop(block);
            Release(block);
            ReleaseAtlas();
            return Paint(block, cx, cy, detail, null, waterFrame, animatedFrame);
        }
        var below = block.Below ?? Add(block, Texture.OnCard(width, height), above: false, tilesX, tilesY);
        if (block.Above == null && above)
        {
            var added = Add(block, Texture.OnCard(width, height), above: true, tilesX, tilesY);
            if (only != null) CardTiles.Clear(added.Name);
        }
        CardTiles.Draw(_atlas, below.Name, block.Above?.Name ?? 0, width, height, side, detail, _cells, count);
        return (count + CardBlock) * CardSquare;
    }

    private static void Put(ReadOnlySpan<uint> square, Span<uint> picture, int width, int x, int y, int detail)
    {
        if (detail == 0)
        {
            for (int row = 0; row < TileSet.Size; row++)
                square.Slice(row * TileSet.Size, TileSet.Size).CopyTo(picture.Slice((y + row) * width + x, TileSet.Size));
            return;
        }
        int side = Side(detail);
        for (int row = 0; row < side; row++)
        {
            var from = square.Slice(Taken(detail, row) * TileSet.Size, TileSet.Size);
            var to = picture.Slice((y + row) * width + x, side);
            for (int col = 0; col < side; col++) to[col] = from[Taken(detail, col)];
        }
    }

    private const int SquarePixels = TileSet.Size * TileSet.Size;

    private int Square(int lower, int upper, int waterFrame, int animatedFrame)
    {
        (lower, upper) = (TileId.InLower(lower), TileId.InUpper(upper));
        long key = (long)lower << 32 | (long)(ushort)upper << 8 | (long)(waterFrame << 4 | animatedFrame) | (SeeThrough ? 1L << 24 : 0L);
        if (_squares.TryGetValue(key, out int slot)) return slot;
        slot = _squares.Count;
        if ((slot + 1) * 2 * SquarePixels > _squarePixels.Length)
        {
            Array.Resize(ref _squarePixels, _squarePixels.Length * 2);
            Array.Resize(ref _squareAbove, _squareAbove.Length * 2);
        }
        Array.Clear(_belowSquare);
        Array.Clear(_aboveSquare);
        bool lowerAbove = Tiles!.LowerAbove(lower), upperAbove = Tiles.UpperAbove(upper);
        Tiles.Draw(lowerAbove ? _aboveSquare : _belowSquare, TileSet.Size, 0, 0, lower, waterFrame, animatedFrame);
        var upperPart = upperAbove ? _aboveSquare : _belowSquare;
        if (SeeThrough)
        {
            Array.Clear(_upperSquare);
            Tiles.Draw(_upperSquare, TileSet.Size, 0, 0, upper, waterFrame, animatedFrame);
            for (int i = 0; i < SquarePixels; i++)
                if (_upperSquare[i] >> 24 is not 0 and var alpha) upperPart[i] = Picture.Over(_upperSquare[i], upperPart[i], alpha * SeeThroughAlpha / 255);
        }
        else Tiles.Draw(upperPart, TileSet.Size, 0, 0, upper, waterFrame, animatedFrame);
        _belowSquare.CopyTo(_squarePixels, slot * 2 * SquarePixels);
        _aboveSquare.CopyTo(_squarePixels, slot * 2 * SquarePixels + SquarePixels);
        _squareAbove[slot] = (lowerAbove || upperAbove) && _aboveSquare.AsSpan().ContainsAnyExcept(0u);
        _squares[key] = slot;
        return slot;
    }

    private void Trim()
    {
        var idle = new List<(long Used, int Slot, int Index)>();
        for (int slot = 0; slot < _blocks.Length; slot++)
            if (_blocks[slot] is { } blocks)
                for (int i = 0; i < blocks.Length; i++)
                    if (blocks[i] is { } block && block.Used < _frame - 1) idle.Add((block.Used, slot, i));
        idle.Sort();
        foreach (var (_, slot, index) in idle)
        {
            if (_bytes <= MostBytes * 3 / 4) break;
            Release(_blocks[slot]![index]!);
            _blocks[slot]![index] = null;
        }
    }

    private void Drop(Block? keep)
    {
        foreach (var blocks in _blocks)
            if (blocks != null)
                for (int i = 0; i < blocks.Length; i++)
                    if (blocks[i] is { } block && block != keep)
                    {
                        Release(block);
                        blocks[i] = null;
                    }
    }

    private void ReleaseAtlas()
    {
        _atlas?.Dispose();
        _atlas = null;
    }

    private void Release(Block block)
    {
        Release(block.Below);
        Release(block.Above);
        (block.Below, block.Above, block.Drawn) = (null, null, null);
    }

    private void Release(Texture? texture)
    {
        if (texture == null) return;
        _bytes -= (long)texture.Width * texture.Height * 4;
        texture.Release();
    }

    public void InvalidateChunk(int cx, int cy)
    {
        if (cx < 0 || cy < 0 || cx >= _chunksX || cy >= _chunksY) return;
        int index = cx + cy * _chunksX;
        foreach (var blocks in _blocks)
            if (blocks?[index] is { } block) block.Stale = true;
        ScanBlock(cx, cy);
    }

    public Texture? Palette(bool upper)
    {
        if (Tiles == null) return null;
        ref Texture? kept = ref (upper ? ref _upperPalette : ref _lowerPalette);
        return kept ??= new Texture(Tiles.Palette(upper));
    }

    public Texture GridDashes(int tile)
    {
        if (_gridDashes is { } made && made.Tile == tile) return made.Texture;
        _gridDashes?.Texture.Release();
        int width = 1024 / tile * tile;
        var texture = new Texture(new Picture(width, 1, [.. Enumerable.Range(0, width).Select(x => x % tile < 2 ? 0u : 0xFFFFFFFFu)]));
        _gridDashes = (tile, texture);
        return texture;
    }

    public void Dispose()
    {
        Drop(null);
        ReleaseAtlas();
        foreach (var sheet in _charSets.Values) sheet?.Texture.Release();
        _charSets.Clear();
        foreach (var scaled in _scaledSets.Values) scaled.Release();
        _scaledSets.Clear();
        _chipsetTexture?.Release();
        _parallax?.Release();
        _lowerPalette?.Release();
        _upperPalette?.Release();
        _gridDashes?.Texture.Release();
        _gridDashes = null;
        _chipsetTexture = _parallax = _lowerPalette = _upperPalette = null;
    }
}
