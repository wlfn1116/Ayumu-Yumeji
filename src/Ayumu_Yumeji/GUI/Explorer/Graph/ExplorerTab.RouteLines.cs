using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class ExplorerTab
{
    private const float RouteWide = 3f, LaneStep = RouteWide + 2f, LineReach = 6f * 6f;
    private const int MostSteps = 6;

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
        var style = ImGui.GetStyle();
        float font = ImGui.GetFontSize(), line = ImGui.GetTextLineHeight(), gap = style.ItemSpacing.Y, high = TooltipRoom().Window.Y;
        float rail = MathF.Max(3f, MathF.Round(font * 0.22f)), indent = rail + MathF.Round(font * 0.6f);
        var steps = _stepsUnder.GroupBy(i => (_routeLines[i].From, _routeLines[i].To), i => _routeLines[i].Rail).ToList();
        int shown = Math.Min(steps.Count, Math.Clamp((int)(high / (line * 4f + gap * 3f)), 1, MostSteps)), more = steps.Count - shown;
        if (more > 0) steps = [.. steps.OrderBy(step => Ends(step.Key.From, step.Key.To) != _stepsTip)];
        var told = steps.Take(shown).Select(step => (Title: $"{Name(graph, step.Key.From)} to {Name(graph, step.Key.To)}",
                                                     Ways: string.Join('\n', WayLines(game, graph, _links.Way(step.Key.From, step.Key.To))), Rails: step.Distinct().ToList())).ToList();
        float wide = TooltipWidth(string.Join('\n', told.Select(step => $"{step.Title}\n{step.Ways}")), font * 32f - style.WindowPadding.X - indent);
        float each = (high - (more > 0 ? line + gap : 0f)) / shown - gap * 2f - 1f;
        ImGui.BeginTooltip();
        foreach (var (i, step) in told.Index())
        {
            if (i > 0) ImGui.Separator();
            Vector2 top = ImGui.GetCursorScreenPos();
            ImGui.Indent(indent);
            WrappedText(step.Title, wide);
            WrappedText(Gray, Shortened(step.Ways, wide, each - gap - WrappedHeight(step.Title, wide)), wide);
            ImGui.Unindent(indent);
            Rail(top.X, top.Y, ImGui.GetItemRectMax().Y, rail, step.Rails);
        }
        if (more > 0) ColoredText(Gray, $"and {more} more");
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
