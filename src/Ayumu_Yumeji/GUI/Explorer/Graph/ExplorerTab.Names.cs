using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class ExplorerTab
{
    private const float Bin = 32f, Slack = 2f;
    private const double Hold = 0.2;
    private (MapGraph? Graph, float Size, float Room, int Version) _namesOf;
    private NodeName?[] _names = [];
    private int[] _nameOrder = [];
    private readonly List<(Vector2 Min, Vector2 Max)> _always = [];
    private readonly HashSet<int> _named = [];
    private readonly List<Claim> _claims = [];
    private List<int>[] _bins = [];
    private int _binsAcross, _binsDown;
    private Vector2 _binsFrom;
    private bool[] _showing = [], _showingNow = [];
    private double[] _changed = [];
    private float _namedZoom;
    private List<int> _showingNames = [], _shownNames = [];

    private sealed record NodeName(string First, float FirstWidth, string? Second, float SecondWidth, string Short, float ShortWidth);

    private readonly record struct Claim(Vector2 Min, Vector2 Max, Vector2 Node, Vector2 Plate, float From = 0f);

    private void ReadyNames(MapGraph graph, float room)
    {
        var now = (graph, ImGui.GetFontSize(), room, _namesVersion);
        if (_namesOf == now) return;
        if (!ReferenceEquals(_namesOf.Graph, graph)) _nameOrder = [.. Enumerable.Range(0, graph.Count).OrderByDescending(graph.Degree)];
        _namesOf = now;
        if (_names.Length != graph.Count) _names = new NodeName?[graph.Count];
        else Array.Clear(_names);
    }

    private NodeName Named(MapGraph graph, int node)
    {
        if (_names[node] is { } known) return known;
        string text = ShownCaption(graph, node);
        float room = _namesOf.Room, width = ImGui.CalcTextSize(text).X;
        if (width <= room) return _names[node] = new NodeName(text, width, null, 0f, text, width);
        int fits = 1, most = text.Length - 1;
        while (fits < most)
        {
            int middle = (fits + most + 1) / 2;
            if (ImGui.CalcTextSize(text[..middle]).X <= room) fits = middle;
            else most = middle - 1;
        }
        var (first, rest) = Words.Broken(text, fits);
        string second = Fit(rest, room), cut = Fit(text, room);
        return _names[node] = new NodeName(first, ImGui.CalcTextSize(first).X, second, ImGui.CalcTextSize(second).X, cut, ImGui.CalcTextSize(cut).X);
    }

    private static bool Overlap(Vector2 min, Vector2 max, Vector2 otherMin, Vector2 otherMax) =>
        min.X < otherMax.X && max.X > otherMin.X && min.Y < otherMax.Y && max.Y > otherMin.Y;

    private void Unclaim(Vector2 from, Vector2 size)
    {
        (_binsFrom, _binsAcross, _binsDown) = (from - new Vector2(Bin), (int)(size.X / Bin) + 3, (int)(size.Y / Bin) + 3);
        if (_bins.Length < _binsAcross * _binsDown) _bins = [.. Enumerable.Range(0, _binsAcross * _binsDown).Select(_ => new List<int>())];
        foreach (var bin in _bins) bin.Clear();
        _claims.Clear();
    }

    private (int Left, int Top, int Right, int Bottom) Bins(Claim claim) =>
        (Math.Max(0, (int)MathF.Floor((claim.Min.X - _binsFrom.X) / Bin)), Math.Max(0, (int)MathF.Floor((claim.Min.Y - _binsFrom.Y) / Bin)),
         Math.Min(_binsAcross - 1, (int)MathF.Floor((claim.Max.X - _binsFrom.X) / Bin)), Math.Min(_binsDown - 1, (int)MathF.Floor((claim.Max.Y - _binsFrom.Y) / Bin)));

    private void Take(Claim claim)
    {
        var (left, top, right, bottom) = Bins(claim);
        for (int y = top; y <= bottom; y++)
            for (int x = left; x <= right; x++) _bins[y * _binsAcross + x].Add(_claims.Count);
        _claims.Add(claim);
    }

    private float FreeFrom(Claim claim)
    {
        var (left, top, right, bottom) = Bins(claim);
        float from = 0f;
        for (int y = top; y <= bottom; y++)
            for (int x = left; x <= right; x++)
                foreach (int other in _bins[y * _binsAcross + x])
                {
                    var held = _claims[other];
                    if (!Overlap(claim.Min, claim.Max, held.Min, held.Max)) continue;
                    float parting = held.Plate == Vector2.Zero ? float.PositiveInfinity : Parting(claim, held);
                    if (held.From < parting) from = MathF.Max(from, parting);
                }
        return from;
    }

    private static float Parting(Claim name, Claim held)
    {
        Vector2 away = held.Node - name.Node;
        return MathF.Min((name.Plate.X + held.Plate.X) * 0.5f / MathF.Abs(away.X), (away.Y > 0f ? name.Plate.Y : held.Plate.Y) / MathF.Abs(away.Y));
    }

    private Vector2 Spot(int node) => PlaceOf(node) * _view.Zoom;

    private float Below(int node) => _view.Box.Y + _view.Edge.X + MathF.Max(3f, Framed(node) + 2f) + 2f;

    private float Within(float left, float wide, float from) => Math.Clamp(left, from + 4f, MathF.Max(from + 4f, from + _view.Size.X - wide - 4f));

    private (Vector2 Min, Vector2 Max) Plate(Vector2 corner, float wide, float lines) =>
        (corner - new Vector2(2f, 0f), corner + new Vector2(wide + 2f, _view.LineHeight * lines));

    private void DrawNames(MapGraph graph, ImDrawListPtr dl, bool alone)
    {
        float between = MathF.Floor(MathF.Min(_view.NodeWide * 1.5f - 8f, Em(14f)) / 6f) * 6f;
        bool rows = between >= Em(5.5f);
        ReadyNames(graph, alone ? MathF.Max(Em(3f), MathF.Floor((RouteColumn * _view.NodeWide / MapArrangement.NodeWidth - 10f) / 6f) * 6f) : rows ? between : Em(9f));
        Unclaim(_view.Corner, _view.Size);
        if (!_view.Far)
            foreach (int node in _inView) Take(new Claim(Spot(node) - _view.Box, Spot(node) + _view.Box, PlaceOf(node), Vector2.Zero));
        _always.Clear();
        _named.Clear();
        if (alone)
        {
            if (_selectedNode >= 0 && _shown[_selectedNode]) NameOnRoute(graph, dl, _selectedNode);
            foreach (int node in _inView)
                if (node != _selectedNode) NameOnRoute(graph, dl, node);
            NameAlways(graph, dl, _hover);
            return;
        }
        NameAlways(graph, dl, _selectedNode);
        NameAlways(graph, dl, _hover);
        if (_routeFrom != 0) NameAlways(graph, dl, graph.NodeOf(_routeFrom));
        if (_shownRoutes.Count > 0) NameAlways(graph, dl, _shownRoutes[0].Nodes[0]);
        foreach (var route in _shownRoutes)
            for (int step = route.Nodes.Length - 1; step >= 0; step--) NameAlways(graph, dl, route.Nodes[step]);
        if (_foundOf.Text.Length > 0 && _found.Count <= 40)
            foreach (int node in _found) NameAlways(graph, dl, node);
        if (work.Settings.ExplorerNames) NameWhereRoom(graph, dl, rows);
    }

    private void NameAlways(MapGraph graph, ImDrawListPtr dl, int node)
    {
        if (node < 0 || !_shown[node] || !_named.Add(node)) return;
        string label = Name(graph, node);
        Vector2 extent = ImGui.CalcTextSize(label), pad = new(3f, 1f), min = Pinned(Spot(node), _view.Corner) - pad, max = min + extent + pad * 2f;
        foreach (var (otherMin, otherMax) in _always)
            if (Overlap(min, max, otherMin, otherMax)) return;
        _always.Add((min, max));
        Take(new Claim(min, max, PlaceOf(node), Vector2.Zero));
        Vector2 corner = Snap(Pinned(At(node), _view.Origin));
        dl.AddRectFilled(corner - pad, corner + extent + pad, Backing);
        dl.AddText(corner, Lit, label);

        Vector2 Pinned(Vector2 middle, Vector2 from)
        {
            float top = middle.Y + Below(node);
            if (top + extent.Y > from.Y + _view.Size.Y - 2f) top = middle.Y - Below(node) - extent.Y;
            return new Vector2(Within(middle.X - extent.X * 0.5f, extent.X, from.X), top);
        }
    }

    private void NameOnRoute(MapGraph graph, ImDrawListPtr dl, int node)
    {
        var name = Named(graph, node);
        float tall = _view.LineHeight, wide = MathF.Max(name.FirstWidth, name.Second == null ? 0f : name.SecondWidth), lines = name.Second == null ? 1f : 2f;
        var (low, high) = Plate(Corner(Spot(node), _view.Corner.X), wide, lines);
        var claim = new Claim(low, high, PlaceOf(node), new Vector2(wide + 4f, tall * lines));
        if (FreeFrom(claim) > 0f) return;
        Take(claim);
        Vector2 corner = Snap(Corner(At(node), _view.Origin.X));
        var (min, max) = Plate(corner, wide, lines);
        dl.AddRectFilled(min, max, Backing);
        dl.AddText(new Vector2(MathF.Round(corner.X + (wide - name.FirstWidth) * 0.5f), corner.Y), NameText, name.First);
        if (name.Second != null) dl.AddText(new Vector2(MathF.Round(corner.X + (wide - name.SecondWidth) * 0.5f), corner.Y + tall), NameText, name.Second);

        Vector2 Corner(Vector2 middle, float from) => new(Within(middle.X - wide * 0.5f, wide, from), middle.Y + Below(node));
    }

    private void NameWhereRoom(MapGraph graph, ImDrawListPtr dl, bool rows)
    {
        int count = graph.Count, selected = _selectedNode;
        double now = ImGui.GetTime();
        bool calm = MathF.Abs(_view.Zoom / _namedZoom - 1f) < 0.05f, far = _view.Far;
        _namedZoom = _view.Zoom;
        if (_showing.Length != count) (_showing, _showingNow, _changed, _showingNames) = (new bool[count], new bool[count], new double[count], []);
        Array.Clear(_showingNow);
        _shownNames.Clear();
        Vector2 view = _view.Corner, origin = _view.Origin, size = _view.Size;
        float tall = _view.LineHeight, left = origin.X - Em(10f), right = origin.X + size.X + Em(10f), top = origin.Y - tall - _view.Box.Y, bottom = origin.Y + size.Y;

        foreach (int node in _showingNames)
            if (now - _changed[node] < Hold && node != selected && node != _hover) Show(node, held: true);
        int most = far ? (int)Math.Clamp(_view.NodeWide * 16f, 32f, 144f) : int.MaxValue, rank = 0;
        foreach (int node in _nameOrder)
        {
            if (!_shown[node]) continue;
            if (rank++ >= most) break;
            if (node != selected && node != _hover && now - _changed[node] >= Hold && (calm || _showing[node])) Show(node, held: false);
        }
        foreach (int node in _showingNames)
            if (!_showingNow[node]) _changed[node] = now;
        foreach (int node in _shownNames)
            if (!_showing[node]) _changed[node] = now;
        (_showing, _showingNow, _showingNames, _shownNames) = (_showingNow, _showing, _shownNames, _showingNames);

        void Show(int node, bool held)
        {
            Vector2 middle = At(node), place = Spot(node);
            if (!held && (middle.X < left || middle.X > right || middle.Y < top || middle.Y > bottom)) return;
            var name = Named(graph, node);
            float below = Below(node);
            uint color = Faint(node) ? Faded(NameText, 0.35f) : NameText;
            if (rows && name.Second != null && Room(MathF.Max(name.FirstWidth, name.SecondWidth), 2))
            {
                dl.AddText(Corner(name.FirstWidth, 2), color, name.First);
                dl.AddText(Corner(name.SecondWidth, 2) + new Vector2(0f, tall), color, name.Second);
            }
            else if (Room(name.ShortWidth, 1))
            {
                Vector2 corner = Corner(name.ShortWidth, 1);
                if (far)
                {
                    var (min, max) = Plate(corner, name.ShortWidth, 1);
                    dl.AddRectFilled(min, max, Faded(Backing, Faint(node) ? 0.4f : 1f));
                }
                dl.AddText(corner, color, name.Short);
            }
            else return;
            _showingNow[node] = true;
            _shownNames.Add(node);

            Vector2 Kept(Vector2 corner, float width, int lines, Vector2 from) =>
                held ? new Vector2(Within(corner.X, width, from.X), Math.Clamp(corner.Y, from.Y, MathF.Max(from.Y, from.Y + size.Y - tall * lines))) : corner;

            Vector2 Corner(float width, int lines) => Snap(Kept(middle + new Vector2(width * -0.5f, below), width, lines, origin));

            bool Room(float width, int lines)
            {
                var (min, max) = Plate(Kept(place + new Vector2(width * -0.5f, below), width, lines, view), width, lines);
                var claim = new Claim(min, max, PlaceOf(node), new Vector2(width + 4f, tall * lines));
                float from = held ? 0f : FreeFrom(_showing[node] ? claim with { Min = min + new Vector2(Slack), Max = max - new Vector2(Slack) } : claim);
                bool shows = held || (from == 0f && min.X >= view.X && min.Y >= view.Y && max.X <= view.X + size.X && max.Y <= view.Y + size.Y);
                if (shows || far) Take(claim with { From = shows ? 0f : from });
                return shows;
            }
        }
    }
}
