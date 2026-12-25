using Hexa.NET.ImGui;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class ExplorerTab
{
    private const double TipDelay = 0.3;
    private int _hover = -1, _selectedNode = -1, _menuMap, _tipNode = -1;
    private double _tipSince, _stepsSince;
    private (int, int) _stepsTip = (-1, -1);

    private void DrawGraph(MapGraph graph, ImDrawListPtr dl, bool hovered, bool active, bool released, bool keys)
    {
        var routes = ShownRoutes(graph);
        bool only = RoutesAlone, links = ConnectionsAlone, alone = only || links, rings = !alone && work.Settings.ExplorerArrangement == "distance";
        if (links) routes = NoRoutes;
        _selectedNode = graph.NodeOf(_selected);
        Style(graph, only, links);
        MakeChanges(graph);
        MakeBookmarked(graph);

        var places = Place(graph, only, links);
        if (_progress < 0f && !_fit) _follow = false;
        if (_fit || _follow) FitView(places, alone, rings);
        MoveView();
        bool dragging = DragView(hovered, active);
        _view = new GraphView(_canvasMin, _canvasSize, _center, _zoom, _thumbnails != null);
        int over = FindInView(hovered);
        _hover = dragging ? -1 : over;
        if (_thumbnails is { } thumbnails) FindPictures(graph, thumbnails);
        Outline(graph, routes, only);

        rings &= _glide == null;
        if (rings) DrawRings(dl, numbers: false);
        if (!alone)
        {
            DrawLinks(graph, dl);
            DrawChanges(dl);
        }
        LayRouteLines(routes, alone);
        if (links) LayConnectionLines();
        DrawRouteLines(dl);
        DrawMaps(dl);
        if (_anyBookmark && work.Settings.ExplorerShowMarks) DrawBookmarks(dl);
        DrawOutlines(dl);
        if (rings) DrawRings(dl, numbers: true);
        DrawNames(graph, dl, alone);

        ShowTips(graph, hovered && !dragging && UI.MouseUsedLast);
        TakeClicks(graph, over, hovered, released);
        if (keys) GraphKeys(graph);
        DrawMapMenu(graph);
        DrawLinkMenu(graph);
    }

    private void ShowTips(MapGraph graph, bool pointing)
    {
        double time = ImGui.GetTime();
        bool small = _view.Pictures && _view.NodeWide < 100f;
        if (pointing && _hover >= 0 && (small || NoteShown(graph, _hover).Length > 0))
        {
            if (_hover != _tipNode) (_tipNode, _tipSince) = (_hover, time);
            else if (time - _tipSince > TipDelay) MapTip(graph, _hover, small);
        }
        else _tipNode = -1;
        if (pointing && _hover < 0 && StepsUnder(ImGui.GetIO().MousePos) is { } under)
        {
            if (under != _stepsTip) (_stepsTip, _stepsSince) = (under, time);
            else if (time - _stepsSince > TipDelay) StepsTip(graph);
        }
        else _stepsTip = (-1, -1);
    }

    private void TakeClicks(MapGraph graph, int over, bool hovered, bool released)
    {
        var io = ImGui.GetIO();
        int map = over >= 0 ? graph.Ids[over] : 0;
        if (released && hovered && !_dragged)
        {
            if (ImGui.IsMouseReleased(ImGuiMouseButton.Left))
            {
                if (io.KeyCtrl && map != 0 && map != _selected && _selected != 0) _routeFrom = _selectedNode == graph.Center ? 0 : _selected;
                if (map != 0 || !io.KeyCtrl) _selected = map;
            }
            if (ImGui.IsMouseReleased(ImGuiMouseButton.Right))
            {
                if (over >= 0)
                {
                    _menuMap = map;
                    ImGui.OpenPopup("##explorer_map_menu");
                }
                else if (LinesAt(io.MousePos)) ImGui.OpenPopup("##explorer_link_menu");
            }
        }
        if (released) _dragged = false;
        if (hovered && over >= 0 && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left)) OpenMap(map);
    }
}
