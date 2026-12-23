using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MapsTab
{
    private readonly Dictionary<int, ushort> _strokeOld = [];
    private bool _stroking, _strokeUpper;
    private (int X, int Y) _strokeStart, _strokeLast;
    private int _strokeSeed;
    private (int Width, int Height, (int First, int Last)[]? Rows) _oval;
    private (int X, int Y) _paletteFrom, _paletteTo;
    private bool _palettePicking;
    private readonly GridCursor _paletteCursor = new();

    private void SetTile(Map map, int x, int y, ushort tile)
    {
        if (Locked) return;
        (x, y) = Own(map, (x, y));
        if (!map.Holds(x, y)) return;
        int index = x + y * map.Width;
        ushort old = _strokeUpper ? map.Upper[index] : map.Lower[index];
        if (old == tile) return;
        _strokeOld.TryAdd(index, old);
        if (_strokeUpper) map.SetUpper(x, y, tile);
        else map.SetLower(x, y, tile);
        _rebake.Add((x / MapScene.ChunkTiles, y / MapScene.ChunkTiles));
    }

    private void Join(Map map, int x0, int y0, int x1, int y1)
    {
        if (_strokeUpper || map.Part((x0, y0, x1 - x0 + 1, y1 - y0 + 1), Around) is not var (left, top, width, height)) return;
        for (int j = top - 1; j <= top + height; j++)
            for (int i = left - 1; i <= left + width; i++)
            {
                var (x, y) = map.Square(i, j);
                if (map.Holds(x, y)) SetTile(map, x, y, Autotile.Bound(map, x, y));
            }
    }

    private void Stamp(Map map, int x, int y, bool exact)
    {
        var brush = Current;
        if (Scattered)
        {
            SetTile(map, x, y, BrushAt(map, x, y));
            if (!exact) Join(map, x, y, x, y);
            return;
        }
        int gx = x - Map.Wrapped(x - _strokeStart.X, brush.Width), gy = y - Map.Wrapped(y - _strokeStart.Y, brush.Height);
        for (int j = 0; j < brush.Height; j++)
            for (int i = 0; i < brush.Width; i++) SetTile(map, gx + i, gy + j, brush.Tiles[i + j * brush.Width]);
        if (!exact) Join(map, gx, gy, gx + brush.Width - 1, gy + brush.Height - 1);
    }

    private bool Scattered => work.Settings.RandomTiles && Current.Tiles.Length > 1;

    private ushort BrushAt(Map map, int x, int y)
    {
        var brush = Current;
        if (!Scattered) return brush.Tiles[Map.Wrapped(x - _strokeStart.X, brush.Width) + Map.Wrapped(y - _strokeStart.Y, brush.Height) * brush.Width];
        (x, y) = Own(map, (x, y));
        return brush.Tiles[(int)((uint)HashCode.Combine(x, y, _strokeSeed) % (uint)brush.Tiles.Length)];
    }

    private static void DrawPalette(ImDrawListPtr dl, Texture palette, Vector2 origin, Vector2 size)
    {
        dl.AddRectFilled(origin, origin + size, GameArt.Back);
        Sampling.Pixel(dl);
        dl.AddImage(palette.Ref, origin, origin + size);
        Sampling.Smooth(dl);
    }

    private static (int Left, int Top, int Right, int Bottom) Between((int X, int Y) from, (int X, int Y) to) =>
        (Math.Min(from.X, to.X), Math.Min(from.Y, to.Y), Math.Max(from.X, to.X), Math.Max(from.Y, to.Y));

    private void FillShape(Map map, (int X, int Y) from, (int X, int Y) to, bool exact)
    {
        if (Spanned(map, from, to) is not var (left, top, width, height)) return;
        bool oval = _tool == Tool.Oval;
        var rows = oval ? Oval(width, height) : FullRows(width, height);
        for (int j = 0; j < rows.Length; j++)
            for (int x = left + rows[j].First; x <= left + rows[j].Last; x++) SetTile(map, x, top + j, BrushAt(map, x, top + j));
        if (exact) return;
        if (!oval) Join(map, left, top, left + width - 1, top + height - 1);
        else
            for (int j = 0; j < rows.Length; j++)
                if (rows[j].First <= rows[j].Last) Join(map, left + rows[j].First, top + j, left + rows[j].Last, top + j);
    }

    private static (int First, int Last)[] FullRows(int width, int height) => [.. Enumerable.Repeat((0, width - 1), height)];

    private (int First, int Last)[] Oval(int width, int height)
    {
        if (_oval.Rows == null || (_oval.Width, _oval.Height) != (width, height))
            _oval = (width, height, width <= 2 || height <= 2 ? FullRows(width, height) : OvalRows(width, height));
        return _oval.Rows!;
    }

    private static partial (int First, int Last)[] OvalRows(int width, int height);

    private int Kind(Map map, int index) => _strokeUpper ? map.Upper[index] : TileId.LowerKind(map.Lower[index]);

    private void FloodFill(Map map, int x, int y, bool exact)
    {
        (x, y) = Own(map, (x, y));
        int start = x + y * map.Width, kind = Kind(map, start);
        var brush = Current;
        if (brush.Width == 1 && brush.Height == 1 && (_strokeUpper ? brush.Tiles[0] : TileId.LowerKind(brush.Tiles[0])) == kind) return;
        var seen = new bool[map.Width * map.Height];
        var open = new Stack<int>();
        open.Push(start);
        seen[start] = true;
        var filled = new List<int>();
        while (open.Count > 0)
        {
            int at = open.Pop();
            filled.Add(at);
            int ax = at % map.Width, ay = at / map.Width;
            void Try(int nx, int ny)
            {
                (nx, ny) = Own(map, (nx, ny));
                if (!map.Holds(nx, ny)) return;
                int next = nx + ny * map.Width;
                if (seen[next] || Kind(map, next) != kind) return;
                seen[next] = true;
                open.Push(next);
            }
            Try(ax - 1, ay);
            Try(ax + 1, ay);
            Try(ax, ay - 1);
            Try(ax, ay + 1);
        }
        foreach (int at in filled)
        {
            var (ax, ay) = Nearest(map, (at % map.Width, at / map.Width), _strokeStart);
            SetTile(map, ax, ay, BrushAt(map, ax, ay));
        }
        if (exact || _strokeUpper) return;
        Array.Clear(seen);
        foreach (int at in filled)
        {
            int ax = at % map.Width, ay = at / map.Width;
            for (int j = ay - 1; j <= ay + 1; j++)
                for (int i = ax - 1; i <= ax + 1; i++)
                {
                    var (nx, ny) = map.Square(i, j);
                    if (!map.Holds(nx, ny) || seen[nx + ny * map.Width]) continue;
                    seen[nx + ny * map.Width] = true;
                    SetTile(map, nx, ny, Autotile.Bound(map, nx, ny));
                }
        }
    }

    private void FinishStroke()
    {
        if (_stroking && Map is { } map) EndStroke(map);
    }

    private void EndStroke(Map map)
    {
        _stroking = false;
        var edit = new TileEdit();
        foreach (var (index, old) in _strokeOld)
        {
            ushort now = _strokeUpper ? map.Upper[index] : map.Lower[index];
            if (now != old) edit.Cells.Add((index, _strokeUpper, old, now));
        }
        _strokeOld.Clear();
        if (edit.Cells.Count > 0) Push(edit);
        else if (_doc is { } doc) Settle(doc);
    }

    private ushort[] TilesIn(Map map, ushort[] layer, (int X, int Y, int Width, int Height) area)
    {
        var tiles = new ushort[area.Width * area.Height];
        for (int i = 0; i < tiles.Length; i++)
        {
            var (x, y) = Own(map, (area.X + i % area.Width, area.Y + i / area.Width));
            tiles[i] = layer[x + y * map.Width];
        }
        return tiles;
    }

    private void PickTiles(Map map, (int X, int Y, int Width, int Height) area)
    {
        bool upper = _layer == EditLayer.Upper;
        ushort[] tiles = TilesIn(map, upper ? map.Upper : map.Lower, area);
        var cells = new (int X, int Y)[tiles.Length];
        for (int i = 0; i < tiles.Length; i++)
        {
            int n = upper ? TileId.UpperIndex(tiles[i]) : TileId.LowerKind(tiles[i]);
            cells[i] = (n % TileSet.PaletteColumns, n / TileSet.PaletteColumns);
        }
        var (column, row) = cells[0];
        bool block = cells.Index().All(cell => cell.Item == (column + cell.Index % area.Width, row + cell.Index / area.Width));
        Pick(upper, new Brush(area.Width, area.Height, tiles, column, row, block ? null : [.. cells.Distinct()]));
    }

    private void PickWithMouse(ImDrawListPtr dl, Map map, in MapOnScreen view, (int X, int Y)? hover, bool hovered)
    {
        if (Locked) return;
        if (hovered && !_stroking && ImGui.GetIO().KeyShift && ImGui.IsMouseClicked(ImGuiMouseButton.Right)) StartArea(view, ImGuiMouseButton.Right);
        if (DragArea(dl, map, view) is { } area) PickTiles(map, area);
        else if (hover is var (x, y) && ImGui.IsMouseReleased(ImGuiMouseButton.Right) && !_panned && hovered && !_stroking) PickTiles(map, (x, y, 1, 1));
    }

    private void BeginStroke((int X, int Y) from, (int X, int Y) to)
    {
        (_stroking, _strokeUpper, _strokeStart, _strokeLast, _strokeSeed) = (true, _layer == EditLayer.Upper, from, to, Random.Shared.Next());
        _strokeOld.Clear();
    }

    private void PaintWithMouse(Map map, (int X, int Y)? hover, bool hovered)
    {
        if (Locked) return;
        bool exact = ImGui.GetIO().KeyShift;
        if (hover is { } at)
        {
            if (ImGui.IsMouseClicked(ImGuiMouseButton.Left) && hovered && !_selecting)
            {
                BeginStroke(at, at);
                if (_tool == Tool.Pencil) Stamp(map, at.X, at.Y, exact);
                else if (_tool == Tool.Fill)
                {
                    FloodFill(map, at.X, at.Y, exact);
                    EndStroke(map);
                }
            }
            else if (_stroking && at != _strokeLast)
            {
                if (_tool == Tool.Pencil)
                {
                    int steps = Math.Max(Math.Abs(at.X - _strokeLast.X), Math.Abs(at.Y - _strokeLast.Y));
                    for (int i = 1; i <= steps; i++)
                        Stamp(map, _strokeLast.X + (at.X - _strokeLast.X) * i / steps, _strokeLast.Y + (at.Y - _strokeLast.Y) * i / steps, exact);
                }
                _strokeLast = at;
            }
        }
        if (_stroking && !ImGui.IsMouseDown(ImGuiMouseButton.Left))
        {
            if (_tool is Tool.Rectangle or Tool.Oval) FillShape(map, _strokeStart, _strokeLast, exact);
            EndStroke(map);
        }
        Rebake();
    }

    private void DrawBrushOutline(ImDrawListPtr dl, Map map, in MapOnScreen view, (int X, int Y)? hover, (int X, int Y)? stretchedFrom = null)
    {
        if (hover is not { } at) return;
        var brush = Current;
        (int X, int Y)? from = _stroking ? _strokeStart : stretchedFrom;
        var (left, top, width, height) = (from is { } start && _tool is Tool.Rectangle or Tool.Oval ? Spanned(map, start, at) : null)
            ?? (_tool == Tool.Pencil && !Scattered ? (at.X, at.Y, brush.Width, brush.Height) : (at.X, at.Y, 1, 1));
        Vector2 min = view.At(left, top), max = view.At(left + width, top + height);
        if (from != null && _tool == Tool.Oval)
        {
            var rows = Oval(width, height);
            for (int j = 0, first = 0; j < rows.Length; j++)
            {
                if (j + 1 < rows.Length && rows[j + 1] == rows[first]) continue;
                if (rows[first].First <= rows[first].Last)
                    dl.AddRectFilled(view.At(left + rows[first].First, top + first), view.At(left + rows[first].Last + 1, top + j + 1), Rgba(255, 255, 255, 70));
                first = j + 1;
            }
        }
        dl.AddOutline(min - Vector2.One, max + Vector2.One, Rgba(0, 0, 0, 170));
        dl.AddOutline(min, max, Rgba(255, 255, 255, 230));
    }

    private void DrawPalette(MapScene scene)
    {
        bool upper = _layer == EditLayer.Events ? _paletteUpper : _layer == EditLayer.Upper;
        if (scene.Palette(upper) is not { } palette)
        {
            ColoredText(Gray, scene.Problem ?? "The map's tileset has no picture.");
            return;
        }
        ImGui.BeginChild("##palette_scroll", new Vector2(0, 0), ImGuiChildFlags.None, ImGuiWindowFlags.AlwaysVerticalScrollbar);
        int scale = Math.Clamp((int)(ImGui.GetContentRegionAvail().X / palette.Width), 1, (int)PixelZoom(3f));
        float cell = TileSet.Size * scale;
        Vector2 origin = ImGui.GetCursorScreenPos(), size = new Vector2(palette.Width, palette.Height) * scale;
        ImGui.InvisibleButton("##palette", size, ImGuiButtonFlags.EnableNav);
        bool keys = _paletteCursor.Update(TileSet.PaletteColumns, palette.Height / TileSet.Size, GridCursor.Shift.Stretches);
        var dl = ImGui.GetWindowDrawList();
        DrawPalette(dl, palette, origin, size);

        int count = upper ? TileId.UpperCount : TileId.LowerKinds, rows = palette.Height / TileSet.Size;
        var mouse = ImGui.GetIO().MousePos;
        (int X, int Y) under = (Math.Clamp((int)((mouse.X - origin.X) / cell), 0, TileSet.PaletteColumns - 1),
                                Math.Clamp((int)((mouse.Y - origin.Y) / cell), 0, rows - 1));
        bool ctrl = ImGui.GetIO().KeyCtrl;
        if (MouseActivated())
        {
            if (ctrl) TogglePicked(upper, count, under);
            else (_palettePicking, _paletteFrom, _paletteTo) = (true, under, under);
        }
        if (_palettePicking && ImGui.IsItemActive()) _paletteTo = under;
        if (_palettePicking && ImGui.IsItemDeactivated())
        {
            _palettePicking = false;
            PickBlock(upper, count, _paletteFrom, _paletteTo);
        }
        var cursor = _paletteCursor;
        if (cursor.Space || cursor.Enter)
        {
            if (ctrl && !cursor.Stretched) TogglePicked(upper, count, (cursor.X, cursor.Y));
            else PickBlock(upper, count, cursor.Stretched ? (cursor.FromX, cursor.FromY) : (cursor.X, cursor.Y), (cursor.X, cursor.Y));
            cursor.Stretched = false;
        }

        var brush = upper ? _upperBrush : _lowerBrush;
        var (left, top, right, bottom) = cursor.Area;
        (int bx, int by, int bw, int bh) = _palettePicking
            ? (Math.Min(_paletteFrom.X, _paletteTo.X), Math.Min(_paletteFrom.Y, _paletteTo.Y),
               Math.Abs(_paletteFrom.X - _paletteTo.X) + 1, Math.Abs(_paletteFrom.Y - _paletteTo.Y) + 1)
            : keys && cursor.Stretched ? (left, top, right - left + 1, bottom - top + 1)
            : (brush.Column, brush.Row, brush.Width, brush.Height);
        void Frame(int x, int y, int wide, int high)
        {
            Vector2 min = origin + new Vector2(x, y) * cell;
            dl.AddPicked(min, min + new Vector2(wide, high) * cell);
        }
        if (!_palettePicking && !(keys && cursor.Stretched) && brush.Cells is { } picked)
            foreach (var (px, py) in picked) Frame(px, py, 1, 1);
        else Frame(bx, by, bw, bh);
        if (keys) cursor.Mark(dl, origin, new Vector2(cell));
        else cursor.Place(brush.Column, brush.Row);
        ImGui.EndChild();
    }

    private void PickBlock(bool upper, int count, (int X, int Y) from, (int X, int Y) to)
    {
        bool block = upper || (Math.Min(from.Y, to.Y) * TileSet.PaletteColumns + Math.Min(from.X, to.X)) >= 18;
        if (!block) to = from;
        var (x0, y0, x1, y1) = Between(from, to);
        var tiles = new ushort[(x1 - x0 + 1) * (y1 - y0 + 1)];
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++) tiles[x - x0 + (y - y0) * (x1 - x0 + 1)] = TileAt(upper, count, (x, y));
        Pick(upper, new Brush(x1 - x0 + 1, y1 - y0 + 1, tiles, x0, y0));
    }

    private void TogglePicked(bool upper, int count, (int X, int Y) at)
    {
        if (at.X + at.Y * TileSet.PaletteColumns >= count) return;
        var brush = upper ? _upperBrush : _lowerBrush;
        List<(int X, int Y)> cells = brush.Cells is { } picked ? [.. picked] : [];
        if (brush.Cells == null)
            for (int y = brush.Row; y < brush.Row + brush.Height; y++)
                for (int x = brush.Column; x < brush.Column + brush.Width; x++)
                    if (x + y * TileSet.PaletteColumns < count) cells.Add((x, y));
        int index = cells.IndexOf(at);
        if (index < 0) cells.Add(at);
        else if (cells.Count > 1) cells.RemoveAt(index);
        else return;
        var tiles = new ushort[cells.Count];
        for (int i = 0; i < cells.Count; i++) tiles[i] = TileAt(upper, count, cells[i]);
        Pick(upper, new Brush(cells.Count, 1, tiles, cells[0].X, cells[0].Y, [.. cells]));
    }

    private static ushort TileAt(bool upper, int count, (int X, int Y) at)
    {
        int n = Math.Min(count - 1, at.X + at.Y * TileSet.PaletteColumns);
        return upper ? (ushort)(TileId.Upper + n) : Autotile.Plain(n);
    }

    private void Pick(bool upper, Brush picked)
    {
        if (upper) _upperBrush = picked;
        else _lowerBrush = picked;
        if (_layer == EditLayer.Events) SetLayer(upper ? EditLayer.Upper : EditLayer.Lower);
    }
}
