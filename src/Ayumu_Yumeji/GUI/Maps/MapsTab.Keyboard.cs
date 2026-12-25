using System.Numerics;
using Hexa.NET.ImGui;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MapsTab
{
    private readonly GridCursor _cursor = new();
    private int _cursorMap = -1;
    private double _cursorFlash = -1.0, _cursorMovedAt;
    private (Vector2 At, Vector2 Pivot)? _menuAt;
    private (int X, int Y)? _tileMenuAt;

    private bool CursorKeys(Map map, in SquareRange reach, bool jumped)
    {
        bool toFlash = _flash is { } flash && flash.At != _cursorFlash;
        if (map.Id != _cursorMap || jumped || toFlash) PlaceCursor(map, toFlash);
        bool onTiles = _layer != EditLayer.Events;
        var shift = !onTiles ? GridCursor.Shift.Leaves
            : _tool == Tool.Select || Spans ? GridCursor.Shift.Stretches : GridCursor.Shift.Moves;
        bool keys = _cursor.Update(reach, shift, escape: onTiles ? _bending != null : _chosen.Count > 0);
        var io = ImGui.GetIO();
        if (!keys || MouseBusy || _cursor.Step == (0, 0) || !io.KeyShift || io.KeyCtrl || io.KeyAlt) return keys;
        if (!onTiles) MoveSelected(map, _cursor.Step);
        else if (_tool == Tool.Select && _cursor.Stretched)
        {
            Deselect();
            if (Spanned(map, (_cursor.FromX, _cursor.FromY), (_cursor.X, _cursor.Y)) is { } area) SelectArea(map, area);
        }
        return keys;
    }

    private bool MouseBusy => _stroking || _selecting || _selMoving || _dragEvent != 0;

    private void PlaceCursor(Map map, bool toFlash)
    {
        _cursorMap = map.Id;
        if (_flash is { } flash)
        {
            _cursorFlash = flash.At;
            if (toFlash)
            {
                _cursor.Place(flash.X, flash.Y);
                return;
            }
        }
        var (x, y) = map.Events.TryGetValue(_selected, out var ev) ? CopyNear(map, (ev.X, ev.Y), Middle) : Middle;
        _cursor.Place(x, y);
    }

    private void MoveSelected(Map map, (int X, int Y) step)
    {
        if (Locked || _chosen.Count == 0)
        {
            _cursor.MoveBy(step.X, step.Y);
            return;
        }
        if (!MoveEvents(map, Chosen(map), step.X, step.Y, merge: true) || !map.Events.TryGetValue(_selected, out var ev)) return;
        var (x, y) = CopyNear(map, (ev.X, ev.Y), (_cursor.X, _cursor.Y));
        _cursor.Place(x, y, moved: true);
    }

    private void CursorActions(Map map, in MapOnScreen view, (int X, int Y)? hover)
    {
        if (MouseBusy || UI.AnyPopup) return;
        var square = (_cursor.X, _cursor.Y);
        var (min, max) = view.Box(square.X, square.Y);
        var beside = GridCursor.Beside(min, max);
        if (_layer == EditLayer.Events)
        {
            bool ends = ShowsArrivals(view);
            if (_cursor.Space) ClickSquare(map, square, ends, drags: false);
            else if (_cursor.Enter)
            {
                if (EventsAt(map, square).FirstOrDefault(e => e.Id == _selected) == null && EventsAt(map, square).FirstOrDefault() is { } first)
                    Select(first.Id, square);
                DoubleClickSquare(map, square, ends);
            }
            else if (_cursor.Menu) OpenSquareMenu(map, square, beside);
            else if (_cursor.Shown && !UI.MouseUsedLast && ImGui.GetTime() - _cursorMovedAt >= ImGui.GetStyle().HoverDelayNormal)
                HoverTip(map, square, (min, max));
            return;
        }
        var io = ImGui.GetIO();
        bool picks = ImGui.IsKeyPressed(ImGuiKey.I, false) && !io.KeyCtrl && !io.KeyAlt;
        if (_tool == Tool.Select)
        {
            if ((_cursor.Space || _cursor.Enter) && !InSelection(map, square)) Deselect();
            else if (_cursor.Menu)
            {
                if (!InSelection(map, square)) Deselect();
                (_menuAt, _tileMenuAt) = (beside, square);
                ImGui.OpenPopup("##tile_menu");
            }
            else if (picks) DrawWithSelection(map);
            return;
        }
        if (picks)
        {
            if ((_cursor.Shown ? square : hover) is var (x, y)) PickTiles(map, (x, y, 1, 1));
            else _cursor.Show();
        }
        if (!_cursor.Space && !_cursor.Enter) return;
        bool exact = io.KeyShift;
        var from = _bending?.From ?? (_cursor.Stretched && Spans ? (_cursor.FromX, _cursor.FromY) : square);
        BeginStroke(from, square);
        if (_tool == Tool.Pencil) Stamp(map, square.X, square.Y, exact);
        else if (_tool == Tool.Fill) FloodFill(map, square.X, square.Y, exact);
        else UseShape(map, from, square, exact);
        EndStroke(map);
        Rebake();
        _cursor.Stretched = false;
    }

    private bool InSelection(Map map, (int X, int Y) square) =>
        _selection is { } on && CopyRange(map).Holds(square.X, square.Y) && Inside(map, on.Area, square) != null;
}
