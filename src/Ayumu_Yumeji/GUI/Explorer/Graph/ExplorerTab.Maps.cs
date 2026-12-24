using System.Numerics;
using System.Runtime.InteropServices;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class ExplorerTab
{
    private const float LargeNode = 56f;
    private const int MostWanted = 48;

    private readonly record struct Shown(Thumbnail Thumbnail, Vector2 Min, Vector2 Max, uint Tint);
    private readonly List<List<Shown>> _sheets = [];
    private readonly List<int> _inView = [], _wanted = [];
    private readonly Dictionary<int, int> _framed = [];
    private readonly List<(int Node, uint Color, float Outset)> _outlines = [];
    private bool[] _drawn = [], _hasPicture = [];
    private Vector2[] _drawnMin = [], _drawnMax = [];
    private Thumbnail[] _picture = [];
    private (Vector2 At, Vector2 Pivot)? _menuAt;

    private int FindInView(bool hovered)
    {
        _inView.Clear();
        int over = -1;
        float nearest = 7f * 7f;
        Vector2 mouse = ImGui.GetIO().MousePos, box = _view.Box, min = _view.Min - NodeSize, max = _view.Max + NodeSize;
        for (int node = 0; node < _x.Length; node++)
        {
            if (!_shown[node]) continue;
            float x = _x[node], y = _y[node];
            if (x < min.X || x > max.X || y < min.Y || y > max.Y) continue;
            _inView.Add(node);
            if (!hovered) continue;
            Vector2 away = At(node) - mouse;
            if (MathF.Abs(away.X) <= box.X && MathF.Abs(away.Y) <= box.Y) (over, nearest) = (node, 0f);
            else if (away.LengthSquared() < nearest) (over, nearest) = (node, away.LengthSquared());
        }
        return over;
    }

    private void FindPictures(MapGraph graph, ExplorerThumbnails thumbnails)
    {
        int count = graph.Count;
        if (_drawn.Length != count)
            (_drawn, _drawnMin, _drawnMax, _picture, _hasPicture) = (new bool[count], new Vector2[count], new Vector2[count], new Thumbnail[count], new bool[count]);
        else Array.Clear(_drawn);
        _wanted.Clear();
        bool large = _view.NodeWide >= LargeNode;
        foreach (int node in _inView)
        {
            Vector2 at = At(node), half = _view.Box;
            Thumbnail picture = default;
            int map = graph.Ids[node];
            bool hidden = IsHidden(node), has = !hidden && ((large && thumbnails.Large(map, out picture)) || thumbnails.Small(map, out picture));
            if (!hidden && !has && _wanted.Count < MostWanted) _wanted.Add(map);
            has &= _view.Thumbnails;
            if (has) half = new Vector2(picture.Width, picture.Height) * (MathF.Min(half.X * 2f / picture.Width, half.Y * 2f / picture.Height) * 0.5f);
            (_drawn[node], _picture[node], _hasPicture[node]) = (true, picture, has);
            (_drawnMin[node], _drawnMax[node]) = (Snap(at - half) - _view.Edge, Snap(at + half) + _view.Edge);
        }
        if (_wanted.Count > 0) thumbnails.First(CollectionsMarshal.AsSpan(_wanted));
    }

    private void DrawMaps(ImDrawListPtr dl)
    {
        if (!_view.Pictures)
        {
            foreach (int node in _inView) dl.AddCircleFilled(At(node), _view.Dot, Dimmed(node, _tint[node]));
            return;
        }
        foreach (var sheet in _sheets) sheet.Clear();
        foreach (int node in _inView)
        {
            dl.AddRectFilled(_drawnMin[node], _drawnMax[node], Dimmed(node, _tint[node]));
            Vector2 min = _drawnMin[node] + _view.Edge, max = _drawnMax[node] - _view.Edge;
            if (_hasPicture[node])
            {
                var picture = _picture[node];
                while (_sheets.Count <= picture.Sheet) _sheets.Add([]);
                _sheets[picture.Sheet].Add(new Shown(picture, min, max, Dimmed(node, Lit)));
            }
            else if (_view.Thumbnails) dl.AddRectFilled(min, max, Empty);
        }
        foreach (var sheet in _sheets)
            foreach (var shown in sheet)
            {
                if (shown.Tint != Lit) dl.AddRectFilled(shown.Min, shown.Max, GameArt.Back);
                dl.AddImage(shown.Thumbnail.Texture.Ref, shown.Min, shown.Max, shown.Thumbnail.Uv0, shown.Thumbnail.Uv1, shown.Tint);
            }
    }

    private bool Pointed(int node) => node == _hover && node != _selectedNode;

    private float Framed(int node) => 3f * _framed.GetValueOrDefault(node);

    private void DrawBookmarks(ImDrawListPtr dl)
    {
        foreach (int node in _inView)
        {
            if (!_bookmarked[node]) continue;
            float lift = Framed(node) + (Pointed(node) ? 3f : 0f);
            if (_view.Pictures) DrawBookmark(dl, _drawnMax[node].X, _drawnMin[node].Y - lift);
            else DrawBookmark(dl, At(node).X + _view.Dot, At(node).Y - _view.Dot - lift - 3f);
        }
    }

    private void Outline(MapGraph graph, List<FoundRoute> routes, bool only)
    {
        _framed.Clear();
        _outlines.Clear();
        foreach (var route in routes)
        {
            uint color = RouteColour(route.Number);
            for (int i = 0; i < route.Nodes.Length; i++)
            {
                int node = route.Nodes[i], frames = _framed.GetValueOrDefault(node);
                if (frames > 0 && (only || i == 0 || i == route.Nodes.Length - 1)) continue;
                _framed[node] = frames + 1;
                _outlines.Add((node, color, frames * 3f));
            }
        }
        if (_routeFrom != 0 && graph.NodeOf(_routeFrom) is >= 0 and int start && _framed.TryAdd(start, 1)) _outlines.Add((start, RouteColours[0], 0f));
        if (_selectedNode < 0) return;
        _framed.TryAdd(_selectedNode, 1);
        _outlines.Add((_selectedNode, Lit, 0f));
    }

    private void DrawOutlines(ImDrawListPtr dl)
    {
        foreach (var (node, color, outset) in _outlines) Outline(dl, node, color, 2f, outset);
        if (_hover >= 0 && Pointed(_hover)) Outline(dl, _hover, Faded(Lit, 0.7f), 1f, Framed(_hover));
    }

    private void Outline(ImDrawListPtr dl, int node, uint color, float width, float outset)
    {
        if (!_shown[node]) return;
        if (_view.Pictures)
        {
            if (!_drawn[node]) return;
            Vector2 grow = new(1f + outset + width), min = _drawnMin[node] - grow, max = _drawnMax[node] + grow;
            dl.AddOutline(min, max, GameArt.Back, width + 1f);
            dl.AddOutline(min, max, color, width);
            return;
        }
        Vector2 at = At(node);
        float radius = _view.Dot + 2.5f + outset;
        if (outset == 0f)
        {
            dl.AddCircleFilled(at, radius, GameArt.Back);
            dl.AddCircleFilled(at, _view.Dot, Dimmed(node, _tint[node]));
        }
        else dl.AddCircle(at, _view.Dot + outset + 1.375f, GameArt.Back, 0, 1.25f);
        dl.AddCircle(at, radius, color, 0, width);
    }

    private void DrawMapMenu(MapGraph graph)
    {
        if (!ImGui.IsPopupOpen("##explorer_map_menu")) _menuAt = null;
        else if (_menuAt is { } beside) ImGui.SetNextWindowPos(beside.At, ImGuiCond.Appearing, beside.Pivot);
        if (!ImGui.BeginPopup("##explorer_map_menu")) return;
        int node = _menuNode;
        if (node >= 0 && node < graph.Count)
        {
            ImGui.TextDisabled(Fit(Name(graph, node), Em(20f)));
            ImGui.Separator();
            int from = RouteStart(graph);
            if (ImGui.MenuItem("Route from here", "", false, node != from)) _routeFrom = node == graph.Center ? 0 : graph.Ids[node];
            if (ImGui.MenuItem("Route to here", "", false, node != from)) (_selected, _onlyRoutes, _onlyConnections) = (graph.Ids[node], true, false);
            MapConditions(graph, from, node);
            int map = graph.Ids[node];
            bool center = node == graph.Center;
            if (MenuItem("Start/Center", "S", center, !center || node != graph.Start)) Data.SetCenter(map, !center);
            Tip(CenterHelp, disabled: true);
            if (MenuItem("Debug room", "D", Marks.IsDebugRoom(map), !Data.SharedLocked)) Marks.SetDebugRoom(map, !Marks.IsDebugRoom(map));
            Tip(DebugRoomHelp, disabled: true);
            if (MenuItem("Bookmark", "B", Marks.IsBookmarked(map))) Marks.SetBookmark(map, !Marks.IsBookmarked(map));
            Tip(BookmarkHelp);
            ImGui.Separator();
            if (ImGui.MenuItem("Open in the Editor")) OpenMap(graph.Ids[node]);
        }
        ImGui.EndPopup();
    }

    private void MapTip(MapGraph graph, int node, bool far)
    {
        int map = graph.Ids[node];
        string note = NoteShown(graph, node);
        Thumbnail picture = default;
        bool has = far && !IsHidden(node) && _thumbnails is { } thumbnails && (thumbnails.Large(map, out picture) || thumbnails.Small(map, out picture));
        if (!has && note.Length == 0) return;
        ImGui.BeginTooltip();
        if (has)
        {
            Vector2 size = new Vector2(picture.Width, picture.Height) * MathF.Min(160f / picture.Width, 120f / picture.Height), at = ImGui.GetCursorScreenPos();
            ImGui.Dummy(size);
            ImGui.GetWindowDrawList().AddImage(picture.Texture.Ref, at, at + size, picture.Uv0, picture.Uv1);
            ImGui.TextUnformatted(Name(graph, node));
            ColoredText(Gray, node == graph.Center ? "The Start/Center" : graph.Distances[node] < 0 ? "Not reached from the Start/Center" : $"{Words.Counted(graph.Distances[node], "teleport")} from the Start/Center");
        }
        if (note.Length > 0)
        {
            ImGui.PushTextWrapPos(Em(24f));
            ImGui.TextUnformatted(note);
            ImGui.PopTextWrapPos();
        }
        ImGui.EndTooltip();
    }

    private void OpenMap(int map) => work.OpenMap(new MapTarget(map, -1, -1));
}
