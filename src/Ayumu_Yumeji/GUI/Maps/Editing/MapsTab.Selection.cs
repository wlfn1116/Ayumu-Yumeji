using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MapsTab
{
    private Selection? _selection;
    private bool _selecting, _selMoving;
    private ImGuiMouseButton _selectsWith;
    private (int X, int Y) _selFrom;
    private readonly Dictionary<int, (int X, int Y)?> _chosen = [];
    private int _eventAnchor;

    private sealed class Selection(int x, int y, TileBlock tiles)
    {
        public int X = x, Y = y;
        public readonly TileBlock Tiles = tiles;
        public (int X, int Y, int Width, int Height) Area => (X, Y, Tiles.Width, Tiles.Height);
        public ushort[]? UnderLower, UnderUpper;
        public ushort[] WasLower = [], WasUpper = [];
        public (int X0, int Y0, int X1, int Y1) Written;
        public TileEdit? Edit;
    }

    private static TileBlock? CopiedTiles => Clips.Held(TileBlock.Kind, TileBlock.Of);

    private void Deselect()
    {
        (_selection, _bending) = (null, null);
        _selecting = _selMoving = false;
    }

    private void Choose(int id, (int X, int Y)? at = null)
    {
        _chosen.Clear();
        if (id != 0) _chosen[id] = at;
        SetSelected(id);
        _eventAnchor = id;
    }

    private bool Toggle(int id, (int X, int Y)? at = null)
    {
        _eventAnchor = id;
        if (_chosen.Remove(id))
        {
            KeepSelected();
            return false;
        }
        _chosen[id] = at;
        SetSelected(id);
        return true;
    }

    private void SetSelected(int id)
    {
        if (_selected != id) (_selected, _selectedPage) = (id, 0);
    }

    private void KeepSelected()
    {
        if (!_chosen.ContainsKey(_selected)) SetSelected(_chosen.Count > 0 ? _chosen.Keys.Min() : 0);
    }

    private List<MapEvent> Chosen(Map map) => [.. map.Events.Values.Where(e => _chosen.ContainsKey(e.Id))];

    private (int X, int Y) ChosenAt(Map map, MapEvent ev) =>
        _chosen.GetValueOrDefault(ev.Id) is { } seen ? Nearest(map, (ev.X, ev.Y), seen) : (ev.X, ev.Y);

    private void ChooseIn(Map map, (int X, int Y, int Width, int Height) area)
    {
        foreach (var ev in map.Events.Values)
            if (map.Holds(ev.X, ev.Y) && Inside(map, area, (ev.X, ev.Y)) is { } at) _chosen[ev.Id] = at;
        KeepSelected();
    }

    private bool Takes(EditLayer layer) => !work.Settings.OneLayer || _layer == layer;

    private void SelectArea(Map map, (int X, int Y, int Width, int Height) area)
    {
        var (x, y) = Own(map, (area.X, area.Y));
        _selection = new Selection(x, y, new TileBlock(area.Width, area.Height, Takes(EditLayer.Lower) ? TilesIn(map, map.Lower, area) : null,
                                                       Takes(EditLayer.Upper) ? TilesIn(map, map.Upper, area) : null));
    }

    private void Reselect()
    {
        if (_selection is not { } area || Map is not { } map) return;
        Deselect();
        if (map.Part(area.Area, Around) is { } seen) SelectArea(map, seen);
    }

    private IEnumerable<(int X, int Y, int Tile)> Squares(Map map, Selection area)
    {
        if (map.Part(area.Area, Around) is not var (left, top, width, height)) yield break;
        for (int j = top; j < top + height; j++)
            for (int i = left; i < left + width; i++)
            {
                var (x, y) = Own(map, (i, j));
                yield return (x, y, i - area.X + (j - area.Y) * area.Tiles.Width);
            }
    }

    private void SelectAll(Map map)
    {
        if (_layer == EditLayer.Events)
        {
            foreach (int id in map.Events.Keys) _chosen[id] = null;
            KeepSelected();
            return;
        }
        SetTool(Tool.Select);
        Deselect();
        SelectArea(map, (0, 0, map.Width, map.Height));
    }

    private ushort LeftBehind()
    {
        ushort tile = _lowerBrush.Tiles[0];
        return tile < TileId.Lower ? (ushort)(tile - tile % 50) : tile;
    }

    private void Put(Map map, Selection area, bool under)
    {
        var tiles = area.Tiles;
        foreach (var (x, y, tile) in Squares(map, area))
        {
            int at = x + y * map.Width;
            ushort lower = tiles.Lower == null ? map.Lower[at] : under ? area.UnderLower![at] : tiles.Lower[tile];
            ushort upper = tiles.Upper == null ? map.Upper[at] : under ? area.UnderUpper![at] : tiles.Upper[tile];
            if (map.Lower[at] == lower && map.Upper[at] == upper) continue;
            map.SetLower(x, y, lower);
            map.SetUpper(x, y, upper);
            _rebake.Add((x / MapScene.ChunkTiles, y / MapScene.ChunkTiles));
            var written = area.Written;
            area.Written = (Math.Min(written.X0, x), Math.Min(written.Y0, y), Math.Max(written.X1, x), Math.Max(written.Y1, y));
        }
    }

    private void MoveSelection(Map map, Selection area, int x, int y, bool keep = true)
    {
        if (Locked) return;
        if (_doc is not { } doc) return;
        if (area.UnderLower == null || area.UnderUpper == null)
        {
            (area.UnderLower, area.UnderUpper) = ([.. map.Lower], [.. map.Upper]);
            ushort behind = LeftBehind();
            foreach (var (i, j, _) in Squares(map, area)) (area.UnderLower[i + j * map.Width], area.UnderUpper[i + j * map.Width]) = (behind, (ushort)TileId.Upper);
        }
        if (area.Edit == null || doc.Undo.Count == 0 || !ReferenceEquals(doc.Undo[^1], area.Edit) || ReferenceEquals(area.Edit, doc.SavedAt))
        {
            area.Edit = null;
            (area.WasLower, area.WasUpper) = ([.. map.Lower], [.. map.Upper]);
            area.Written = (int.MaxValue, int.MaxValue, -1, -1);
        }
        Put(map, area, under: true);
        if (keep)
        {
            (area.X, area.Y) = (x, y);
            Put(map, area, under: false);
        }

        var edit = area.Edit ?? new TileEdit();
        edit.Cells.Clear();
        for (int j = area.Written.Y0; j <= area.Written.Y1; j++)
            for (int i = area.Written.X0; i <= area.Written.X1; i++)
            {
                int at = i + j * map.Width;
                if (map.Lower[at] != area.WasLower[at]) edit.Cells.Add((at, false, area.WasLower[at], map.Lower[at]));
                if (map.Upper[at] != area.WasUpper[at]) edit.Cells.Add((at, true, area.WasUpper[at], map.Upper[at]));
            }
        if (edit.Cells.Count > 0)
        {
            if (area.Edit == null) Push(area.Edit = edit);
        }
        else
        {
            if (area.Edit != null) doc.Undo.RemoveAt(doc.Undo.Count - 1);
            area.Edit = null;
            Settle(doc);
        }
        Rebake();
    }

    private void CopyTiles()
    {
        if (_selection is not { } area || work.Game is not { } game) return;
        Clips.Put(area.Tiles.ToClip(game));
        Deselect();
    }

    private void ClearTiles(Map map)
    {
        if (Locked) return;
        if (_selection is not { } area) return;
        MoveSelection(map, area, area.X, area.Y, keep: false);
        Deselect();
    }

    private void CutTiles(Map map)
    {
        if (Locked) return;
        if (_selection is not { } area || work.Game is not { } game) return;
        Clips.Put(area.Tiles.ToClip(game));
        ClearTiles(map);
    }

    private void PasteTiles(Map map, (int X, int Y)? at = null)
    {
        if (Locked) return;
        if (CopiedTiles is not { } tiles || _layer == EditLayer.Events) return;
        SetTool(Tool.Select);
        Deselect();
        if (tiles.Upper == null) SetLayer(EditLayer.Lower);
        else if (tiles.Lower == null) SetLayer(EditLayer.Upper);
        else tiles = tiles with { Lower = Takes(EditLayer.Lower) ? tiles.Lower : null, Upper = Takes(EditLayer.Upper) ? tiles.Upper : null };
        var (across, down) = LoopCopies(map);
        tiles = tiles.Cut(across > 0 ? map.Width : tiles.Width, down > 0 ? map.Height : tiles.Height);
        var (x, y) = Own(map, PasteAt(map, at, tiles.Width, tiles.Height));
        var area = new Selection(x, y, tiles) { UnderLower = [.. map.Lower], UnderUpper = [.. map.Upper] };
        _selection = area;
        MoveSelection(map, area, x, y);
    }

    private void DrawWithSelection(Map map)
    {
        if (Locked || _selection is not { } area || map.Part(area.Area, Around) is not { } seen) return;
        PickTiles(map, seen);
        SetTool(Tool.Pencil);
    }

    private (int X, int Y) PasteAt(Map map, (int X, int Y)? at, int width, int height)
    {
        var (x, y) = Reach(map).Nearest(Middle.X, Middle.Y);
        return at ?? (x - width / 2, y - height / 2);
    }

    private void StartArea(in MapOnScreen view, ImGuiMouseButton button = ImGuiMouseButton.Left) =>
        (_selecting, _selectsWith, _selFrom) = (true, button, view.Under(ImGui.GetIO().MousePos));

    private (int X, int Y, int Width, int Height)? DragArea(ImDrawListPtr dl, Map map, in MapOnScreen view)
    {
        if (!_selecting) return null;
        var area = ImGuiP.IsMouseDragPastThreshold(_selectsWith) ? Spanned(map, _selFrom, view.Under(ImGui.GetIO().MousePos)) : null;
        if (ImGui.IsMouseDown(_selectsWith))
        {
            if (area is { } dragged) DrawArea(dl, view, dragged);
            return null;
        }
        _selecting = false;
        return area;
    }

    private (int X, int Y, int Width, int Height)? Spanned(Map map, (int X, int Y) from, (int X, int Y) to)
    {
        static (int From, int Length) Along(int from, int to, int least, int most, int side)
        {
            int first = Math.Max(least, Math.Min(from, to)), last = Math.Min(most, Math.Max(from, to)), length = Math.Min(side, last - first + 1);
            return (from <= to ? first : last - length + 1, length);
        }
        var reach = Reach(map);
        var (x, width) = Along(from.X, to.X, reach.X0, reach.X1, map.Width);
        var (y, height) = Along(from.Y, to.Y, reach.Y0, reach.Y1, map.Height);
        return width > 0 && height > 0 ? (x, y, width, height) : null;
    }

    private static void DrawArea(ImDrawListPtr dl, in MapOnScreen view, (int X, int Y, int Width, int Height) area) =>
        DrawDashes(dl, view.At(area.X, area.Y), view.At(area.X + area.Width, area.Y + area.Height), view);

    private void SelectWithMouse(ImDrawListPtr dl, Map map, in MapOnScreen view, bool hovered)
    {
        var square = view.Under(ImGui.GetIO().MousePos);
        if (hovered && ImGui.IsMouseClicked(ImGuiMouseButton.Left))
        {
            if (InSelection(map, square) && !Locked) (_selMoving, _selFrom) = (true, (square.X - _selection!.X, square.Y - _selection.Y));
            else
            {
                Deselect();
                StartArea(view);
            }
        }
        bool held = ImGui.IsMouseDown(ImGuiMouseButton.Left);
        if (_selMoving)
        {
            if (!held || _selection is not { } moved) _selMoving = false;
            else
            {
                var (x, y) = Own(map, (square.X - _selFrom.X, square.Y - _selFrom.Y));
                (x, y) = (Math.Clamp(x, 1 - moved.Tiles.Width, map.Width - 1), Math.Clamp(y, 1 - moved.Tiles.Height, map.Height - 1));
                if ((x, y) != (moved.X, moved.Y)) MoveSelection(map, moved, x, y);
            }
        }
        if (DragArea(dl, map, view) is { } dragged) SelectArea(map, dragged);
        if (hovered && ImGui.IsMouseReleased(ImGuiMouseButton.Right) && !_panned)
        {
            if (!InSelection(map, square)) Deselect();
            ImGui.OpenPopup("##tile_menu");
        }
        if (_selection is not { } area) return;
        if (hovered && InSelection(map, square) && !Locked) ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeAll);
        ClipToCopies(dl, map, view);
        foreach (var copy in _repeats) DrawArea(dl, copy, area.Area);
        dl.PopClipRect();
    }

    private static void DrawDashes(ImDrawListPtr dl, Vector2 min, Vector2 max, in MapOnScreen view)
    {
        const float dash = 4f, step = dash * 2f;
        uint dark = Rgba(0, 0, 0, 220), light = Rgba(255, 255, 255, 240);
        dl.AddOutline(min - Vector2.One, max + Vector2.One, dark);
        dl.AddOutline(min, max, dark);
        foreach (var (x, end) in Dashes(min.X, max.X, view.Origin.X, view.End.X))
        {
            dl.AddRectFilled(new Vector2(x, min.Y), new Vector2(end, min.Y + 1f), light);
            dl.AddRectFilled(new Vector2(x, max.Y - 1f), new Vector2(end, max.Y), light);
        }
        foreach (var (y, end) in Dashes(min.Y, max.Y, view.Origin.Y, view.End.Y))
        {
            dl.AddRectFilled(new Vector2(min.X, y), new Vector2(min.X + 1f, end), light);
            dl.AddRectFilled(new Vector2(max.X - 1f, y), new Vector2(max.X, end), light);
        }

        static IEnumerable<(float At, float End)> Dashes(float from, float to, float seenFrom, float seenTo)
        {
            for (float at = from + MathF.Max(0f, MathF.Floor((seenFrom - from) / step)) * step; at < MathF.Min(to, seenTo); at += step) yield return (at, MathF.Min(at + dash, to));
        }
    }
}
