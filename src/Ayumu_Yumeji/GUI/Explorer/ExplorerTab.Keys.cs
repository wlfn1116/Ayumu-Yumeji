using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class ExplorerTab
{
    private void Keys(MapGraph graph)
    {
        var io = ImGui.GetIO();
        if (UI.AnyPopup) return;
        if (CtrlNotAltGr && ImGui.IsKeyPressed(ImGuiKey.F, false)) (_findFocus, work.Settings.ExplorerPane.Minimized) = (true, false);
        if (BackOrForward() is not 0 and int step) Step(graph, step);
        var context = ImGui.GetCurrentContext();
        bool reading = context.ActiveId != 0 && context.ActiveId == context.InputTextState.ID;
        if (io.WantTextInput || reading) return;
        if (io.KeyAlt)
        {
            if (ImGui.IsKeyPressed(ImGuiKey.C, false)) ShowConnections(outward: false, inward: true);
            return;
        }
        if (io.KeyCtrl)
        {
            if (ImGui.IsKeyPressed(ImGuiKey.R, false)) TickAll(!work.Settings.ExplorerTickAll);
            if (ImGui.IsKeyPressed(ImGuiKey.C, false)) ShowConnections(outward: true, inward: false);
            return;
        }
        if (ImGui.IsKeyPressed(ImGuiKey.F, false)) (_fit, _fitGlides) = (true, true);
        if (!_paneKeys)
        {
            ImGuiP.SetKeyOwner(ImGuiKey.Home, ImGui.GetID("##home"));
            if (ImGui.IsKeyPressed(ImGuiKey.Home, false) && CenterShown(graph)) Reveal(graph.Center, always: true);
        }
        if (ImGui.IsKeyPressed(ImGuiKey.R, false) && (_shownRoutes.Count > 0 || _onlyRoutes)) (_onlyRoutes, _onlyConnections) = (!_onlyRoutes, false);
        if (ImGui.IsKeyPressed(ImGuiKey.C, false)) ShowConnections(outward: true, inward: true);
        if (ImGui.IsKeyPressed(ImGuiKey.S, false) && graph.NodeOf(_selected) is >= 0 and int start) Data.SetCenter(_selected, start != graph.Center);
        if (ImGui.IsKeyPressed(ImGuiKey.D, false) && graph.NodeOf(_selected) >= 0 && !Data.SharedLocked) Marks.SetDebugRoom(_selected, !Marks.IsDebugRoom(_selected));
        if (ImGui.IsKeyPressed(ImGuiKey.B, false) && graph.NodeOf(_selected) >= 0) Marks.SetBookmark(_selected, !Marks.IsBookmarked(_selected));
    }

    private void ShowConnections(bool outward, bool inward)
    {
        if (_onlyConnections && _connectionsOut == outward && _connectionsIn == inward) _onlyConnections = false;
        else if (_selected != 0 || _onlyConnections) (_onlyConnections, _onlyRoutes, _connectionsOut, _connectionsIn) = (true, false, outward, inward);
    }

    private void GraphKeys(MapGraph graph)
    {
        var io = ImGui.GetIO();
        var step = GridCursor.Arrows();
        if (step != (0, 0) && !io.KeyCtrl && !io.KeyAlt)
        {
            ImGuiP.SetNavCursorVisibleAfterMove();
            if (Nearest(graph, _selectedNode, step) is >= 0 and int next)
            {
                _selected = graph.Ids[next];
                KeepInSight(next);
            }
        }
        else if (_selectedNode >= 0 && EnterKey()) OpenMap(_selected);
        else if (_selectedNode >= 0 && MenuKey())
        {
            (_menuMap, _menuAt) = (_selected, GridCursor.Beside(At(_selectedNode), At(_selectedNode)));
            ImGui.OpenPopup("##explorer_map_menu");
        }
    }

    private int Nearest(MapGraph graph, int from, (int X, int Y) step)
    {
        Vector2 at = from >= 0 ? PlaceOf(from) : _center;
        Vector2 way = Vector2.Normalize(new Vector2(step.X, step.Y)), side = new(-way.Y, way.X);
        int best = -1;
        float least = float.MaxValue;
        for (int node = 0; node < graph.Count; node++)
        {
            if (node == from || !_shown[node]) continue;
            Vector2 away = PlaceOf(node) - at;
            float along = Vector2.Dot(away, way);
            if (from >= 0 && along <= 0f) continue;
            float score = from >= 0 ? along + MathF.Abs(Vector2.Dot(away, side)) * 2f : away.LengthSquared();
            if (score < least) (best, least) = (node, score);
        }
        return best;
    }

    private void KeepInSight(int node)
    {
        Vector2 at = PlaceOf(node), reach = Vector2.Max(Vector2.Zero, _canvasSize * 0.5f / _zoom - NodeSize), to = Vector2.Clamp(_center, at - reach, at + reach);
        if (to == _center) return;
        _follow = false;
        MoveTo(to, _zoom, glides: true);
    }
}
