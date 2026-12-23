using System.Numerics;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class ExplorerTab
{
    private const float RouteColumn = 180f, RouteRow = 150f, RoutesZoom = 1.5f;
    private const float Corridor = RouteColumn * 2f, RingSlot = 120f, MostRing = RouteColumn * 6f, ThinLine = 1.5f;
    private const int OutRoute = 0, InRoute = 2;

    private static readonly List<FoundRoute> NoRoutes = [];
    private float[] _wayX = [], _wayY = [];
    private (int Version, float[]? Base) _laidFor;
    private readonly HashSet<int> _laid = [];
    private float[] _nearX = [], _nearY = [];
    private (int Version, float[]? Base) _nearFor;
    private bool[] _connected = [];
    private int[] _outLook = [], _inLook = [];
    private readonly List<int> _into = [], _both = [], _away = [];
    private readonly List<Connection> _connections = [];
    private (MapGraph? Graph, int Node, bool Out, bool In, int Debug, int Links, bool Skip) _connectedOf;
    private int _connectedVersion;
    private bool _crowded;

    private readonly record struct Connection(int From, int To, uint Colour, ExportDash Dash = ExportDash.Solid, bool Dim = false, bool Beside = false, bool Both = false);

    private float ConnectionWide => _crowded ? ThinLine : RouteWide;

    private bool RoutesAlone => _onlyRoutes && _shownRoutes.Count > 0;
    private bool ConnectionsAlone => _onlyConnections && !RoutesAlone && _graph is { } graph && graph.NodeOf(_selected) >= 0;

    private bool LayRoutes(float[] baseX, float[] baseY)
    {
        bool changed = _laidFor.Version != _routesVersion;
        if (!changed && ReferenceEquals(_laidFor.Base, baseX)) return false;
        _laidFor = (_routesVersion, baseX);
        if (_wayX.Length != baseX.Length) (_wayX, _wayY) = (new float[baseX.Length], new float[baseX.Length]);
        baseX.CopyTo(_wayX, 0);
        baseY.CopyTo(_wayY, 0);
        int longest = 1;
        foreach (var shown in _shownRoutes) longest = Math.Max(longest, shown.Nodes.Length - 1);
        float wide = longest * RouteColumn;
        _laid.Clear();
        for (int k = 0; k < _shownRoutes.Count; k++)
        {
            var route = _shownRoutes[k].Nodes;
            float row = (k + 1) / 2 * (k % 2 == 1 ? -RouteRow : RouteRow);
            for (int i = 0; i < route.Length; i++)
            {
                int node = route[i];
                if (!_laid.Add(node)) continue;
                bool end = i == 0 || i == route.Length - 1;
                (_wayX[node], _wayY[node]) = (wide * i / (route.Length - 1), end ? 0f : row);
            }
        }
        return changed;
    }

    private int LookOf(int from, int to)
    {
        var (dash, dim) = StepLook(from, to);
        return (int)dash * 2 + (dim ? 1 : 0);
    }

    private void Connect(MapGraph graph, int node)
    {
        bool skip = _linksOpen != null && work.Settings.ExplorerSkipClosed;
        var now = (graph, node, _connectionsOut, _connectionsIn, Marks.DebugRoomsVersion, _linksVersion, skip);
        if (_connectedOf == now) return;
        _connectedOf = now;
        _connectedVersion++;
        int count = graph.Count;
        if (_connected.Length != count) (_connected, _outLook, _inLook) = (new bool[count], new int[count], new int[count]);
        else Array.Clear(_connected);
        _into.Clear();
        _both.Clear();
        _away.Clear();
        _connected[node] = true;
        foreach (int p in _links.PairsOf(node))
        {
            var pair = _links.Pairs[p];
            int other = pair.Other(node);
            if (Marks.IsDebugRoom(graph.Ids[other])) continue;
            int outLook = _connectionsOut && pair.From(node).Any ? LookOf(node, other) : -1;
            int inLook = _connectionsIn && pair.To(node).Any ? LookOf(other, node) : -1;
            if (skip) (outLook, inLook) = (outLook % 2 == 1 ? -1 : outLook, inLook % 2 == 1 ? -1 : inLook);
            if (outLook < 0 && inLook < 0) continue;
            (_outLook[other], _inLook[other]) = (outLook, inLook);
            (outLook >= 0 && inLook >= 0 ? _both : outLook >= 0 ? _away : _into).Add(other);
            _connected[other] = true;
        }
        Comparison<int> order = (a, b) => (_outLook[a], _inLook[a], a).CompareTo((_outLook[b], _inLook[b], b));
        _into.Sort(order);
        _both.Sort(order);
        _away.Sort(order);
        ListConnections(node);
    }

    private void ListConnections(int node)
    {
        _connections.Clear();
        foreach (var others in (ReadOnlySpan<List<int>>)[_both, _away, _into])
            foreach (int other in others)
            {
                int outLook = _outLook[other], inLook = _inLook[other];
                bool beside = outLook >= 0 && inLook >= 0;
                if (outLook == 0 && inLook == 0) _connections.Add(new Connection(node, other, Lit, Both: true));
                else
                {
                    if (outLook >= 0) _connections.Add(new Connection(node, other, RouteColour(OutRoute), (ExportDash)(outLook / 2), outLook % 2 == 1, beside));
                    if (inLook >= 0) _connections.Add(new Connection(other, node, RouteColour(InRoute), (ExportDash)(inLook / 2), inLook % 2 == 1, beside));
                }
            }
    }

    private static float RingStep(List<int>[] sides)
    {
        int[] filled = [.. Enumerable.Range(0, sides.Length).Where(side => sides[side].Count > 0)];
        float step = MathF.PI / 3f;
        if (filled.Length == 1) step = MathF.Min(step, 2f * MathF.PI / sides[filled[0]].Count);
        for (int i = 0; i < filled.Length && filled.Length > 1; i++)
        {
            int a = filled[i], b = filled[(i + 1) % filled.Length];
            step = MathF.Min(step, (b - a + sides.Length) % sides.Length * MathF.PI / (sides[a].Count + sides[b].Count));
        }
        return step;
    }

    private bool LayConnections(MapGraph graph, float[] baseX, float[] baseY)
    {
        int node = graph.NodeOf(_selected);
        Connect(graph, node);
        if (_nearFor == (_connectedVersion, baseX)) return false;
        _nearFor = (_connectedVersion, baseX);
        if (_nearX.Length != baseX.Length) (_nearX, _nearY) = (new float[baseX.Length], new float[baseX.Length]);
        baseX.CopyTo(_nearX, 0);
        baseY.CopyTo(_nearY, 0);
        (_nearX[node], _nearY[node]) = (0f, 0f);
        int upper = (_both.Count + 1) / 2;
        List<int>[] sides = [_away, _both.GetRange(upper, _both.Count - upper), _into, _both.GetRange(0, upper)];
        float radius = MathF.Max(Corridor, RouteColumn / RingStep(sides));
        _crowded = radius > MostRing;
        if (_crowded)
        {
            LayDisc(sides);
            return true;
        }
        float step = RouteColumn / radius;
        for (int side = 0; side < sides.Length; side++)
            for (int k = 0; k < sides[side].Count; k++)
            {
                float angle = side * MathF.PI / 2f + (k - (sides[side].Count - 1) * 0.5f) * step;
                (_nearX[sides[side][k]], _nearY[sides[side][k]]) = (radius * MathF.Cos(angle), radius * MathF.Sin(angle));
            }
        return true;
    }

    private void LayDisc(List<int>[] sides)
    {
        var order = sides.SelectMany(side => side).ToList();
        var capacity = new List<int>();
        for (int room = 0; room < order.Count; room += capacity[^1])
            capacity.Add((int)(2f * MathF.PI * (Corridor + capacity.Count * RouteRow) / RingSlot));
        int total = capacity.Sum();
        int[] counts = [.. capacity.Select(c => order.Count * c / total)];
        for (int k = 0, left = order.Count - counts.Sum(); left > 0; k = (k + 1) % counts.Length)
            if (counts[k] < capacity[k]) (counts[k], left) = (counts[k] + 1, left - 1);
        var slots = new List<(float Angle, float Radius)>(order.Count);
        for (int k = 0; k < counts.Length; k++)
            for (int i = 0; i < counts[k]; i++)
                slots.Add((2f * MathF.PI * (i + (k % 2 == 0 ? 0.25f : 0.75f)) / counts[k], Corridor + k * RouteRow));
        slots.Sort((a, b) => a.Angle.CompareTo(b.Angle));
        int first = 0, start = 0;
        while (sides[first].Count == 0) first++;
        for (int side = 0; side < first; side++) start += sides[side].Count;
        float turn = first * MathF.PI / 2f - slots[start + sides[first].Count / 2].Angle;
        for (int j = 0; j < order.Count; j++)
        {
            float angle = slots[j].Angle + turn;
            (_nearX[order[j]], _nearY[order[j]]) = (slots[j].Radius * MathF.Cos(angle), slots[j].Radius * MathF.Sin(angle));
        }
    }

    private void LayConnectionLines()
    {
        float wide = ConnectionWide;
        foreach (var line in _connections)
        {
            if (Between(line.From, line.To, least: 1f) is not var (tail, head)) continue;
            if (line.Both)
            {
                Vector2 middle = (tail + head) * 0.5f;
                _routeLines.Add(new GraphLine(middle, head, line.Colour, line.Dash, line.From, line.To, line.Colour, wide));
                _routeLines.Add(new GraphLine(middle, tail, line.Colour, line.Dash, line.To, line.From, line.Colour, wide));
                continue;
            }
            Vector2 side = line.Beside ? Vector2.Normalize(new Vector2(tail.Y - head.Y, head.X - tail.X)) * LaneStep : Vector2.Zero;
            _routeLines.Add(new GraphLine(tail + side, head + side, line.Dim ? Closed(line.Colour) : line.Colour, line.Dash, line.From, line.To, line.Dim ? ClosedRed : line.Colour, wide));
        }
    }
}
