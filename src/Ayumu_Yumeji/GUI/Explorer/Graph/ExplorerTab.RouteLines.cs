using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class ExplorerTab
{
    private const float RouteWide = 3f, LaneStep = RouteWide + 2f, LineReach = 6f * 6f;

    private readonly record struct GraphLine(Vector2 Tail, Vector2 Head, uint Color, ExportDash Dash, int From, int To, uint Rail, float Wide);
    private readonly List<GraphLine> _routeLines = [];
    private readonly Dictionary<(int, int), (int Count, int Taken)> _lanes = [];
    private readonly List<int> _stepsUnder = [];
    private readonly HashSet<(int, int)> _linksUnder = [];

    private static (int Low, int High) Ends(int a, int b) => a < b ? (a, b) : (b, a);

    private void LayRouteLines(List<FoundRoute> routes, bool alone)
    {
        _lanes.Clear();
        _routeLines.Clear();
        foreach (var route in routes)
            for (int step = 0; step + 1 < route.Nodes.Length; step++)
            {
                var ends = Ends(route.Nodes[step], route.Nodes[step + 1]);
                _lanes[ends] = (_lanes.GetValueOrDefault(ends).Count + 1, 0);
            }
        foreach (var route in routes)
        {
            uint color = RouteColour(route.Number);
            for (int step = 0; step + 1 < route.Nodes.Length; step++)
            {
                int from = route.Nodes[step], to = route.Nodes[step + 1];
                var ends = Ends(from, to);
                var (sharing, taken) = _lanes[ends];
                _lanes[ends] = (sharing, taken + 1);
                Vector2 along = At(ends.High) - At(ends.Low), side = Vector2.Zero;
                if (sharing > 1 && along.LengthSquared() > 1f) side = Vector2.Normalize(new Vector2(-along.Y, along.X)) * ((taken - (sharing - 1) * 0.5f) * LaneStep);
                LayRouteLine(from, to, side, color, color);
            }
        }
        if (alone || _previewRoute is not { Ticked: false } preview) return;
        uint rail = RouteColour(preview.Number);
        for (int step = 0; step + 1 < preview.Nodes.Length; step++) LayRouteLine(preview.Nodes[step], preview.Nodes[step + 1], Vector2.Zero, Faded(rail, 0.85f), rail);
    }

    private void LayRouteLine(int from, int to, Vector2 side, uint color, uint rail)
    {
        if (Between(from, to, side) is not var (tail, head)) return;
        var (dash, dim) = StepLook(from, to);
        _routeLines.Add(new GraphLine(tail, head, dim ? Closed(color) : color, dash, from, to, dim ? ClosedRed : rail, RouteWide));
    }

    private void DrawRouteLines(ImDrawListPtr dl)
    {
        foreach (var line in _routeLines)
            if (line.Wide >= RouteWide) Link(dl, line.Tail, line.Head, line.Wide + 2f, GameArt.Back, 0f);
        foreach (var line in _routeLines) Link(dl, line.Tail, line.Head, line.Wide, line.Color, line.Wide >= RouteWide ? MathF.Max(_view.Arrow, 8f) : _view.Arrow, line.Dash);
    }

    private (int, int)? StepsUnder(Vector2 mouse)
    {
        _stepsUnder.Clear();
        _linksUnder.Clear();
        float nearest = LineReach;
        (int, int)? key = null;
        foreach (var line in _routeLines)
        {
            float away = Away(mouse, line.Tail, line.Head);
            if (away > LineReach) continue;
            _linksUnder.Add(Ends(line.From, line.To));
            if (away <= nearest) (nearest, key) = (away, Ends(line.From, line.To));
        }
        if (key == null) return null;
        for (int i = 0; i < _routeLines.Count; i++)
            if (_linksUnder.Contains(Ends(_routeLines[i].From, _routeLines[i].To))) _stepsUnder.Add(i);
        return key;
    }

    private static float Away(Vector2 point, Vector2 tail, Vector2 head)
    {
        Vector2 along = head - tail;
        float length = along.LengthSquared();
        float t = length > 0f ? Math.Clamp(Vector2.Dot(point - tail, along) / length, 0f, 1f) : 0f;
        return Vector2.DistanceSquared(point, tail + along * t);
    }

    private void StepsTip(MapGraph graph)
    {
        if (work.Game is not { } game || _stepsUnder.Count == 0) return;
        float font = ImGui.GetFontSize(), rail = MathF.Max(3f, MathF.Round(font * 0.22f)), indent = rail + MathF.Round(font * 0.6f);
        ImGui.BeginTooltip();
        ImGui.PushTextWrapPos(font * 32f);
        var told = new HashSet<(int, int)>();
        foreach (int i in _stepsUnder)
        {
            var (from, to) = (_routeLines[i].From, _routeLines[i].To);
            if (!told.Add((from, to))) continue;
            if (told.Count > 1) ImGui.Separator();
            var colours = new List<uint>();
            foreach (int j in _stepsUnder)
                if (_routeLines[j].From == from && _routeLines[j].To == to && !colours.Contains(_routeLines[j].Rail)) colours.Add(_routeLines[j].Rail);
            Vector2 top = ImGui.GetCursorScreenPos();
            ImGui.Indent(indent);
            ImGui.TextUnformatted($"{Name(graph, from)} to {Name(graph, to)}");
            foreach (string line in WayLines(game, graph, _links.Way(from, to))) ColoredText(Gray, line);
            ImGui.Unindent(indent);
            Rail(top.X, top.Y, ImGui.GetItemRectMax().Y, rail, colours);
        }
        ImGui.PopTextWrapPos();
        ImGui.EndTooltip();
    }

    private static void Rail(float x, float top, float bottom, float wide, List<uint> colours)
    {
        var dl = ImGui.GetWindowDrawList();
        (x, top, bottom) = (MathF.Round(x), MathF.Round(top), MathF.Round(bottom));
        float each = (bottom - top) / Math.Max(1, colours.Count);
        for (int n = 0; n < colours.Count; n++)
            dl.AddRectFilled(new Vector2(x, MathF.Round(top + n * each)), new Vector2(x + wide, MathF.Round(top + (n + 1) * each)), colours[n]);
    }
}
