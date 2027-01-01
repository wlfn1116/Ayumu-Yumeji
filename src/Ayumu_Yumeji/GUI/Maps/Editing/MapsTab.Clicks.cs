using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MapsTab
{
    private int _dragEvent, _collapse;
    private (int X, int Y) _dragFrom;

    private void UseTileTool(ImDrawListPtr dl, Map map, in MapOnScreen view, (int X, int Y)? hover, (int X, int Y)? cursor, bool pointer)
    {
        if (_tool == Tool.Select)
        {
            SelectWithMouse(dl, map, view, pointer);
            return;
        }
        PickWithMouse(dl, map, view, hover, pointer);
        BendTo(cursor ?? hover);
        PaintWithMouse(map, hover, pointer);
        if (!_selecting) DrawBrushOutline(dl, map, view, cursor ?? hover, cursor != null && _cursor.Stretched ? (_cursor.FromX, _cursor.FromY) : null);
    }

    private void TileKeys(Map map, (int X, int Y)? cursor)
    {
        if (_cursor.Escape)
        {
            if (_bending != null) FinishStroke();
            Deselect();
        }
        else if (ImGui.IsKeyPressed(ImGuiKey.Delete, false)) ClearTiles(map);
        else if (!ImGui.GetIO().KeyCtrl) return;
        else if (ImGui.IsKeyPressed(ImGuiKey.X, false)) CutTiles(map);
        else if (ImGui.IsKeyPressed(ImGuiKey.C, false)) CopyTiles();
        else if (ImGui.IsKeyPressed(ImGuiKey.V, false)) PasteTiles(map, cursor);
        else if (ImGui.IsKeyPressed(ImGuiKey.A, false)) SelectAll(map);
    }

    private void DrawTileMenu(Map map)
    {
        if (_menuAt is { } at) ImGui.SetNextWindowPos(at.At, ImGuiCond.Appearing, at.Pivot);
        if (!ImGui.BeginPopup("##tile_menu")) return;
        bool selected = _selection != null;
        if (MenuItem("Cut", "Ctrl+X", false, selected && !Locked)) CutTiles(map);
        if (MenuItem("Copy", "Ctrl+C", false, selected)) CopyTiles();
        if (MenuItem("Paste", "Ctrl+V", false, CopiedTiles != null && !Locked)) PasteTiles(map, _tileMenuAt);
        if (MenuItem("Clear", "Del", false, selected && !Locked)) ClearTiles(map);
        if (MenuItem("Draw with these tiles", "I", false, selected && !Locked)) DrawWithSelection(map);
        if (MenuItem("Select all", "Ctrl+A")) SelectAll(map);
        ImGui.EndPopup();
    }

    private void DragOnEvents(ImDrawListPtr dl, Map map, in MapOnScreen view, (int X, int Y)? hover)
    {
        if (hover is { } over && !_selecting && !EventsAt(map, over).Any(e => _chosen.ContainsKey(e.Id)))
        {
            var (min, max) = view.Box(over.X, over.Y);
            dl.AddOutline(min, max, Rgba(255, 255, 255, 110));
        }
        if (_dragEvent != 0) DragEvents(dl, map, view, hover);
        if (DragArea(dl, map, view) is { } area) ChooseIn(map, area);
    }

    private bool ShowsArrivals(in MapOnScreen view) => work.Settings.ShowLinks && work.Settings.DestinationDots && view.Tile >= 6f;

    private void ClickOnEvents(Map map, in MapOnScreen view, (int X, int Y)? hover, bool pointer)
    {
        if (hover is { } square)
        {
            bool ends = ShowsArrivals(view);
            if (ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left)) DoubleClickSquare(map, square, ends);
            else if (ImGui.IsMouseClicked(ImGuiMouseButton.Left) && ClickSquare(map, square, ends, drags: true)) StartArea(view);
            if (ImGui.IsMouseReleased(ImGuiMouseButton.Right) && !_panned) OpenSquareMenu(map, square, null);
            if (!MouseBusy && MouseUsedLast && !ImGui.IsPopupOpen("##square_menu") && ImGui.IsItemHovered(ImGuiHoveredFlags.ForTooltip)) HoverTip(map, square);
        }
        else if (pointer && ImGui.IsMouseClicked(ImGuiMouseButton.Left))
        {
            if (!ImGui.GetIO().KeyCtrl) Choose(0);
            if (_selectsEvents) StartArea(view);
        }
    }

    private void DragEvents(ImDrawListPtr dl, Map map, in MapOnScreen view, (int X, int Y)? hover)
    {
        bool held = ImGui.IsMouseDown(ImGuiMouseButton.Left);
        if (hover != _dragFrom) _collapse = 0;
        if (hover is { } to && to != _dragFrom && !Locked && _chosen.ContainsKey(_dragEvent))
        {
            var moving = Chosen(map);
            int dx = to.X - _dragFrom.X, dy = to.Y - _dragFrom.Y;
            bool fits = MapEdits.Fits(map, moving, dx, dy, Around);
            if (held)
                DrawFrames(dl, map, view, FrameOf(map, moving.Select(e => Own(map, (e.X + dx, e.Y + dy)))), fits ? ImGui.GetColorU32(Theme.Mark.OnCanvas) : Rgba(230, 70, 70));
            else if (fits) MoveEvents(map, moving, dx, dy);
        }
        if (held) return;
        if (_collapse != 0) Select(_collapse, _dragFrom);
        (_dragEvent, _collapse) = (0, 0);
    }

    private void EventKeys(Map map, (int X, int Y)? at)
    {
        if (_cursor.Escape) Choose(0);
        else if (ImGui.IsKeyPressed(ImGuiKey.Delete, false)) DeleteEvents(map, Chosen(map));
        else if (!ImGui.GetIO().KeyCtrl) return;
        else if (ImGui.IsKeyPressed(ImGuiKey.A, false)) SelectAll(map);
        else ClipKeys(map, at);
    }

    private void ClipKeys(Map map, (int X, int Y)? at)
    {
        if (ImGui.IsKeyPressed(ImGuiKey.C, false)) CopyEvents(map);
        else if (ImGui.IsKeyPressed(ImGuiKey.X, false)) CutEvents(map);
        else if (ImGui.IsKeyPressed(ImGuiKey.V, false)) PasteEvents(map, at);
    }

    private IEnumerable<MapEvent> EventsAt(Map map, (int X, int Y) square)
    {
        var own = Own(map, square);
        return map.Events.Values.Where(e => (e.X, e.Y) == own);
    }

    private bool ClickSquare(Map map, (int X, int Y) square, bool ends, bool drags)
    {
        var here = EventsAt(map, square).ToList();
        bool adding = ImGui.GetIO().KeyCtrl, boxes = drags && _selectsEvents, grabbed = here.Exists(e => _chosen.ContainsKey(e.Id));
        if (here.Count == 0)
        {
            if (adding) return boxes;
            if (ends && !boxes && _arrivals.TryGetValue(Own(map, square), out var arriving) && Array.Find(arriving, l => l.At.Map == map.Id) is { At.Map: > 0 } from)
            {
                Select(from.At.Event);
                return false;
            }
            Choose(0);
            return boxes;
        }
        MapEvent picked;
        if (adding)
        {
            picked = here.Find(e => !_chosen.ContainsKey(e.Id)) ?? here.Find(e => e.Id == _selected) ?? here[0];
            if (!Toggle(picked.Id, square)) return boxes;
        }
        else if (_chosen.Count > 1 && here.Find(e => _chosen.ContainsKey(e.Id)) is { } grouped)
        {
            picked = here.Find(e => e.Id == _selected) ?? grouped;
            if (!drags) Select(picked.Id, square);
            else
            {
                SetSelected(picked.Id);
                _collapse = picked.Id;
            }
        }
        else
        {
            int index = here.FindIndex(e => e.Id == _selected);
            picked = index >= 0 && here.Count == 1 ? here[0] : here[(index + 1) % here.Count];
            if (picked.Id != _selected) Select(picked.Id, square);
            else _chosen[picked.Id] = square;
        }
        if (boxes && (adding || !grabbed || Locked)) return true;
        if (drags) (_dragEvent, _dragFrom) = (picked.Id, square);
        return false;
    }

    private void DoubleClickSquare(Map map, (int X, int Y) square, bool ends)
    {
        _dragEvent = 0;
        square = Own(map, square);
        bool free = Free(map, square.X, square.Y);
        Lead? arriving = (free ? ends : work.Settings.ShowLinks) && _arrivals.TryGetValue(square, out var list) ? Sources(list)[0].Way.Lead : null;
        if (free && arriving == null)
        {
            if (!Locked) NewEvent(map, square.X, square.Y);
            return;
        }
        if (!free)
        {
            if (!map.Events.TryGetValue(_selected, out var ev) || (ev.X, ev.Y) != square) return;
            if (Judged(ev) is [var (to, _), ..])
            {
                work.Asks.Put(new MapTarget(to.Map, to.Lead.ToX, to.Lead.ToY));
                return;
            }
        }
        if (arriving is { } from) work.Asks.Put(new MapTarget(from.At.Map, from.FromX, from.FromY, from.At.Event, from.At.Page, from.At.Line));
    }
}
