using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MapsTab
{
    private const double OpensAfter = 0.6;

    private int _pressed, _over, _heldOver;
    private bool _overItself;
    private double _heldSince;
    private float _scrollRest;
    private TreeDrop? _drop;

    private readonly record struct TreeDrop(int Parent, int Before, Vector2 Min, Vector2 Max)
    {
        public bool Under => Max.Y > Min.Y;
    }

    private static unsafe int Dragged => ImGui.GetDragDropPayload() is { IsNull: false } held && held.IsDataType("map") ? *(int*)held.Data : 0;

    private bool OpensHeld(int id) => _heldOver == id && Dragged != 0 && ImGui.GetTime() - _heldSince >= OpensAfter;

    private unsafe void DragNode(Game game, MapInfo info, bool open, (Vector2 Min, Vector2 Max) at)
    {
        if (!Locked && ImGui.BeginDragDropSource(ImGuiDragDropFlags.SourceNoHoldToOpenOthers | ImGuiDragDropFlags.SourceNoPreviewTooltip))
        {
            int id = info.Id;
            ImGui.SetDragDropPayload("map", &id, sizeof(int));
            ImGui.EndDragDropSource();
            WrappedTooltip(Label(info));
            _pressed = 0;
        }
        int dragged = Dragged;
        if (dragged == 0 || !OverTree()) return;
        var style = ImGui.GetStyle();
        float gap = style.ItemSpacing.Y * 0.5f, along = (ImGui.GetMousePos().Y - at.Min.Y + gap) / (at.Max.Y - at.Min.Y + gap * 2f);
        if (along is < 0f or >= 1f) return;
        if (dragged == info.Id)
        {
            _overItself = true;
            return;
        }
        var tree = game.Tree;
        var parent = tree.ParentOf(info.Id)!;
        if (along is >= 0.25f and < 0.75f && tree.CanMove(dragged, info.Id))
        {
            _drop = new TreeDrop(info.Id, 0, at.Min, at.Max);
            if (!open && info.Children.Count > 0) _over = info.Id;
        }
        else if (along < 0.5f) DropBetween(tree, parent.Id, info.Id, at.Min.X, at.Max.X, at.Min.Y - gap);
        else if (open) DropBetween(tree, info.Id, info.Children[0], at.Min.X + style.IndentSpacing, at.Max.X, at.Max.Y + gap);
        else DropBetween(tree, parent.Id, parent.Children.ElementAtOrDefault(parent.Children.IndexOf(info.Id) + 1), at.Min.X, at.Max.X, at.Max.Y + gap);
    }

    private static bool OverTree() => ImGui.IsWindowHovered(ImGuiHoveredFlags.AllowWhenBlockedByActiveItem);

    private void DropBetween(MapTree tree, int parent, int before, float left, float right, float y)
    {
        if (tree.CanMove(Dragged, parent)) _drop = new TreeDrop(parent, before, new Vector2(left, y), new Vector2(right, y));
    }

    private void EndTreeDrag(Game game)
    {
        if (!ImGui.IsMouseDown(ImGuiMouseButton.Left)) _pressed = 0;
        int dragged = Dragged;
        if (dragged == 0) return;
        Vector2 end = ImGui.GetCursorScreenPos();
        float y = end.Y - ImGui.GetStyle().ItemSpacing.Y * 0.5f, width = ImGui.GetContentRegionAvail().X;
        if (ImGui.GetScrollMaxY() > 0f) ImGui.Dummy(new Vector2(0f, Em(2f)));
        bool over = OverTree();
        if (over && ImGui.GetMousePos().Y >= y) DropBetween(game.Tree, 0, 0, end.X, end.X + width, y);
        if (_over != _heldOver) (_heldOver, _heldSince) = (_over, ImGui.GetTime());
        bool stops = ImGui.IsKeyPressed(ImGuiKey.Escape, false);
        if (stops || !ImGui.IsMouseDown(ImGuiMouseButton.Left))
        {
            if (stops) ImGuiP.ClearActiveID();
            else if (_drop is { } to) MoveMap(game, dragged, to.Parent, to.Before);
            ImGuiP.ClearDragDrop();
        }
        else
        {
            if (_drop is { } shown) DrawDrop(shown);
            else if (over && !_overItself) ImGui.SetMouseCursor(ImGuiMouseCursor.NotAllowed);
            ScrollAtEdges();
        }
        (_drop, _over, _overItself) = (null, 0, false);
    }

    private static void DrawDrop(in TreeDrop drop)
    {
        var dl = ImGui.GetWindowDrawList();
        uint color = ImGui.GetColorU32(ImGuiCol.DragDropTarget);
        float width = MathF.Round(Em(0.12f));
        if (drop.Under)
        {
            dl.AddOutline(drop.Min, drop.Max, color, width);
            return;
        }
        Vector2 from = Snap(drop.Min - new Vector2(0f, width * 0.5f));
        dl.AddRectFilled(from, new Vector2(Whole(drop.Max.X), from.Y + width), color);
    }

    private void ScrollAtEdges()
    {
        Vector2 mouse = ImGui.GetMousePos(), min = ImGui.GetWindowPos(), max = min + ImGui.GetWindowSize();
        float edge = Em(1.5f), push = mouse.Y < min.Y + edge ? mouse.Y - min.Y - edge : mouse.Y > max.Y - edge ? mouse.Y - max.Y + edge : 0f;
        if (push == 0f || mouse.X < min.X || mouse.X >= max.X)
        {
            _scrollRest = 0f;
            return;
        }
        _scrollRest += Math.Clamp(push / edge, -1f, 1f) * Em(30f) * ImGui.GetIO().DeltaTime;
        float whole = MathF.Truncate(_scrollRest);
        if (whole == 0f) return;
        _scrollRest -= whole;
        ImGui.SetScrollY(MathF.Max(0f, ImGui.GetScrollY() + whole));
    }
}
