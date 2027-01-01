using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MapsTab
{
    private readonly TreeCursor _treeCursor = new();
    private readonly UndoList<TreeMove> _moves = new();
    private readonly Dictionary<int, int> _moved = [];
    private int _treeReveal, _cut, _treeKeysAt;
    private MapClip? _cutClip;

    private readonly record struct TreePlace(MapInfo Parent, int[] After)
    {
        public static TreePlace Of(MapTree tree, int id)
        {
            var parent = tree.ParentOf(id)!;
            return new TreePlace(parent, [.. parent.Children.SkipWhile(child => child != id).Skip(1)]);
        }

        public bool IsIn(MapTree tree) => ReferenceEquals(tree.Maps.GetValueOrDefault(Parent.Id), Parent);
    }

    private sealed class TreeMove(MapInfo map, TreePlace from, TreePlace to)
    {
        public readonly MapInfo Map = map;
        public int Turn;

        public TreePlace Place(bool again) => again ? to : from;

        public bool IsIn(MapTree tree) => ReferenceEquals(tree.Maps.GetValueOrDefault(Map.Id), Map) && from.IsIn(tree) && to.IsIn(tree);
    }

    private bool ChangedInTree(int id) => Changed(id) || _moved.ContainsKey(id);

    private static void Dim() => ImGui.PushStyleVar(ImGuiStyleVar.Alpha, ImGui.GetStyle().Alpha * 0.5f);

    private void MoveMap(Game game, int id, int parent, int before = 0)
    {
        var tree = game.Tree;
        if (Locked || !tree.CanMove(id, parent)) return;
        var from = TreePlace.Of(tree, id);
        ForgetSaved(tree);
        if (!tree.Move(id, parent, before)) return;
        _moves.Add(new TreeMove(tree.Maps[id], from, TreePlace.Of(tree, id)) { Turn = ++_turn }, work.Settings.UndoSteps);
        Moved(game, id, 1);
    }

    private bool StepInTree(bool again)
    {
        while (work.Game is { } game && _moves.Next(again) is { } move)
        {
            if ((again ? _doc?.Redo : _doc?.Undo) is [.., var edit] && edit.Turn > move.Turn) return false;
            _moves.Move(again);
            move.Turn = ++_turn;
            ForgetSaved(game.Tree);
            var (map, place) = (move.Map, move.Place(again));
            if (!game.Tree.Move(map.Id, place.Parent.Id, place.After.FirstOrDefault(place.Parent.Children.Contains))) continue;
            Moved(game, map.Id, again ? 1 : -1);
            work.Log.Log($"{(again ? "Redid" : "Undid")} moving {(map.IsArea ? "area" : "map")} {Words.Numbered(map.Id, map.Name)}.");
            return true;
        }
        return false;
    }

    private void Moved(Game game, int id, int times)
    {
        int moved = _moved.GetValueOrDefault(id) + times;
        if (moved == 0) _moved.Remove(id);
        else _moved[id] = moved;
        _treeReveal = id;
        work.TreeMoved(game);
    }

    private void ForgetSaved(MapTree tree)
    {
        if (!tree.Dirty) _moved.Clear();
    }

    private void DropLostMoves()
    {
        if (work.Game is { } game) _moves.RemoveAll(move => !move.IsIn(game.Tree));
    }

    private void ForgetMoves()
    {
        _moves.Clear();
        _moved.Clear();
        (_cut, _cutClip, _treeReveal, _pressed) = (0, null, 0, 0);
    }

    private void CutMap(Game game, MapInfo map)
    {
        if (Locked) return;
        if (game.HasMap(map.Id)) CopyMap(game, map);
        (_cut, _cutClip) = (map.Id, CopiedMap);
    }

    private void FollowCut(Game game)
    {
        if (_cut == 0) return;
        if (!game.Tree.Maps.ContainsKey(_cut)) (_cut, _cutClip) = (0, null);
        else if (!ReferenceEquals(CopiedMap, _cutClip)) _cut = 0;
    }

    private void EndCut(Game game)
    {
        if (!game.HasMap(_cut)) _cutClip = null;
        _cut = 0;
    }

    private bool CanPasteUnder(Game game, int parent) =>
        !Locked && (_cut != 0 ? game.Tree.CanMove(_cut, parent) : CopiedMap is { } clip && !ReferenceEquals(clip, _cutClip));

    private void PasteUnder(Game game, int parent)
    {
        if (!CanPasteUnder(game, parent)) return;
        if (_cut == 0)
        {
            PasteMap(game, parent);
            return;
        }
        MoveMap(game, _cut, parent);
        EndCut(game);
    }

    private void TreeKeys(Game game)
    {
        int frame = ImGui.GetFrameCount();
        bool closedPopup = _treeKeysAt != frame - 1, has = _treeCursor.HasKeys;
        _treeKeysAt = frame;
        FollowCut(game);
        if (Dragged != 0) return;
        if (_cut != 0 && !closedPopup && (has || _chosen.Count == 0 && _bending == null) && ImGui.IsKeyPressed(ImGuiKey.Escape, false)) EndCut(game);
        if (!has || !CtrlNotAltGr) return;
        var tree = game.Tree;
        int row = tree.Maps.ContainsKey(_treeCursor.Row) ? _treeCursor.Row : Marked;
        if (ImGui.IsKeyPressed(ImGuiKey.V, false)) PasteUnder(game, tree.MapOf(row));
        else if (tree.Maps.GetValueOrDefault(row) is not { IsMap: true } map) return;
        else if (ImGui.IsKeyPressed(ImGuiKey.C, false)) CopyMap(game, map);
        else if (ImGui.IsKeyPressed(ImGuiKey.X, false)) CutMap(game, map);
    }
}
