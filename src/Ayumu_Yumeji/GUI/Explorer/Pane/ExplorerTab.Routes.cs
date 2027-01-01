using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class ExplorerTab
{
    private RouteSearch? _search;
    private (MapGraph? Graph, int From, int To, bool[]? Open, int Hidden, bool Skip) _routesOf;
    private bool _closed, _unsureOpen, _unticked;
    private bool[]? _open;
    private (MapGraph? Graph, IPageState? State) _openOf;
    private int _openVersion;
    private readonly Dictionary<(int Guard, bool Several), ExportDash> _dashes = [];
    private MapGraph _links = null!;
    private bool[]? _linksOpen;
    private (MapGraph? Graph, int Open, int Kinds) _linksOf;
    private int _linksVersion;
    private readonly List<FoundRoute> _allRoutes = [], _routes = [], _shownRoutes = [];
    private int _routesVersion, _searchedAt = -1;
    private double _searchedSince;
    private bool _onlyRoutes, _onlyConnections, _connectionsOut = true, _connectionsIn = true;
    private FoundRoute? _previewRoute;
    private bool _findFocus;
    private bool _retick;
    private readonly Dictionary<string, bool> _ticked = [];
    private (int From, int To) _tickedOf;
    private float _stepHeight = 40f;

    private sealed class FoundRoute(int[] nodes, int number)
    {
        public readonly int[] Nodes = nodes;
        public readonly int Number = number;
        public bool Ticked;
        public string? Row;
        public List<(MapTarget Target, string Label, string Detail)>? Steps;
        public string Needs = "", Lacks = "";
        public float Height;
    }

    private IPageState? UsedState => work.Settings.ExplorerUseConditions ? work.Pages : null;

    private bool[]? OpenWays(MapGraph graph)
    {
        var state = UsedState;
        var now = (graph, state);
        if (_openOf == now) return _open;
        (_openOf, _open) = (now, state == null ? null : graph.Open(state));
        _dashes.Clear();
        _openVersion++;
        return _open;
    }

    private void Relink(MapGraph graph)
    {
        var open = OpenWays(graph);
        var kinds = work.Settings.ExplorerLinkKinds;
        int ticks = (kinds[0] ? 1 : 0) | (kinds[1] ? 2 : 0) | (kinds[2] ? 4 : 0) | (kinds[3] ? 8 : 0);
        var now = (graph, _openVersion, ticks);
        if (_linksOf == now) return;
        _linksOf = now;
        _linksVersion++;
        var state = UsedState;
        _links = ticks == 15 ? graph : graph.Keeping(teleport => kinds[(int)DashOf(graph, teleport)]);
        _linksOpen = ticks == 15 || state == null ? open : _links.Open(state);
        MakeLooks(graph);
        _previewRoute = null;
    }

    private ExportDash DashOf(MapGraph graph, WayTeleport teleport)
    {
        if (_dashes.TryGetValue((teleport.Guard, teleport.Several), out var known)) return known;
        var kind = teleport.Kind(graph.Guards);
        return _dashes[(teleport.Guard, teleport.Several)] = _openOf.State is not { } state ? ExportWay.DashOf(kind) : graph.Status(teleport, state) switch
        {
            true => kind == WayKind.Chance ? ExportDash.Dotted : ExportDash.Solid, false => ExportDash.Dashed, null => ExportDash.Wavy,
        };
    }

    private static readonly TimeSpan SearchTime = TimeSpan.FromMilliseconds(6);
    private const double SearchShownAfter = 0.3;

    private int RouteStart(MapGraph graph) => _routeFrom == 0 ? graph.Center : graph.NodeOf(_routeFrom);

    private void RouteFrom(MapGraph graph, int node) => _routeFrom = node == graph.Center ? 0 : graph.Ids[node];

    private int WantedRoutes => Math.Clamp(work.Settings.ExplorerMostRoutes, 1, Math.Max(1, work.Settings.RoutesAtMost));

    private List<FoundRoute> ShownRoutes(MapGraph graph)
    {
        if (_routeFrom != 0 && graph.NodeOf(_routeFrom) < 0) _routeFrom = 0;
        var wanted = (_links, _routeFrom, _selected, _linksOpen, _hiddenVersion, work.Settings.ExplorerSkipClosed);
        if (_routesOf != wanted)
        {
            _routesOf = wanted;
            int to = graph.NodeOf(_selected), from = RouteStart(graph);
            if (_tickedOf != (_routeFrom, _selected)) _ticked.Clear();
            _tickedOf = (_routeFrom, _selected);
            var open = wanted.Item4;
            bool between = from >= 0 && to >= 0 && from != to;
            bool none = between && open != null && _links.Route(from, to, open) == null;
            if (none && UsedState is { } state) open = _links.Open(state, orUnsure: true);
            _unsureOpen = none && _links.Route(from, to, open) != null;
            _closed = none && !_unsureOpen && _links.Route(from, to) != null;
            _unticked = _links != graph && between && _links.Route(from, to) == null && graph.Route(from, to) != null;
            if (_closed) open = null;
            _search = to < 0 || from < 0 || from == to || IsHidden(to) || IsHidden(from) || (_closed && wanted.Item6) ? null : new RouteSearch(_links, from, to, WantedRoutes, open);
            _searchedSince = ImGui.GetTime();
            _allRoutes.Clear();
            _routes.Clear();
            ListRoutes();
        }
        if (_search == null || _searchedAt == ImGui.GetFrameCount()) return _shownRoutes;
        _searchedAt = ImGui.GetFrameCount();
        int wantedRoutes = WantedRoutes;
        bool more = _search.Wanted != wantedRoutes;
        _search.Wanted = wantedRoutes;
        more |= _search.Step(SearchTime) || _allRoutes.Count < _search.Found.Count;
        if (more) ListRoutes();
        return _shownRoutes;
    }

    private void ListRoutes()
    {
        if (_search != null)
            for (int i = _allRoutes.Count; i < _search.Found.Count; i++)
                _allRoutes.Add(new FoundRoute(_search.Found[i], i) { Ticked = _ticked.TryGetValue(MapsOf(_search.Found[i]), out bool on) ? on : i == 0 || work.Settings.ExplorerTickAll });
        int listed = _search is { Wanted: > 0 } search ? Math.Min(search.Wanted, _allRoutes.Count) : _allRoutes.Count;
        if (listed != _routes.Count)
        {
            _routes.Clear();
            _routes.AddRange(_allRoutes.Take(listed).OrderBy(route => route.Nodes.Length).ThenBy(route => route.Number));
        }
        Ticked();
    }

    private string MapsOf(int[] nodes) => string.Join(' ', nodes.Select(node => _links.Ids[node]));

    private void Ticked()
    {
        int before = _shownRoutes.Count;
        bool same = true;
        int at = 0;
        foreach (var route in _routes)
        {
            if (!route.Ticked) continue;
            same &= at < before && ReferenceEquals(_shownRoutes[at], route);
            at++;
        }
        if (same && at == before) return;
        _shownRoutes.Clear();
        _shownRoutes.AddRange(_routes.Where(route => route.Ticked));
        _routesVersion++;
    }

    private void ForgetRoutes()
    {
        (_search, _routesOf, _searchedAt, _closed, _unsureOpen, _unticked) = (null, default, -1, false, false, false);
        _allRoutes.Clear();
        _routes.Clear();
        _shownRoutes.Clear();
        _menuRoutes.Clear();
        _menuLinks.Clear();
        _routesVersion++;
    }

    private void Find(MapGraph graph)
    {
        string text = _find.Trim();
        if (_foundOf == (graph, text) && _foundHidden == _namesVersion) return;
        _foundHidden = _namesVersion;
        _foundOf = (graph, text);
        _foundVersion++;
        _found.Clear();
        if (_isFound.Length != graph.Count) _isFound = new bool[graph.Count];
        Array.Clear(_isFound);
        if (text.Length == 0) return;
        for (int node = 0; node < graph.Count; node++)
            if (!IsHidden(node) && ListFilter.Matches(text, graph.Names[node], ShownCaption(graph, node)) || ListFilter.Matches(text, graph.Ids[node]))
            {
                _found.Add(node);
                _isFound[node] = true;
            }
    }

    private void DrawRouteOptions()
    {
        var settings = work.Settings;
        var style = ImGui.GetStyle();
        float inner = style.ItemInnerSpacing.X;
        var row = new OptionRow(style.ItemSpacing.X);
        row.Place(TextWidth("At most") + inner + NumberWidth);
        InlineLabel("At most", inner);
        ImGui.SetNextItemWidth(NumberWidth);
        WholeNumber("##most_routes", ref settings.ExplorerMostRoutes, 1, Math.Max(1, settings.RoutesAtMost));
        bool all = settings.ExplorerTickAll;
        row.Checkbox("Tick all", ref all);
        Tip("Ctrl+R");
        if (all != settings.ExplorerTickAll) TickAll(all);
    }

    private void TickAll(bool on)
    {
        work.Settings.ExplorerTickAll = on;
        _ticked.Clear();
        foreach (var found in _allRoutes) found.Ticked = on || found.Number == 0;
        Ticked();
    }

    private void DrawRoutes(Game game, MapGraph graph)
    {
        var style = ImGui.GetStyle();
        float square = ImGui.GetFrameHeight(), side = ImGui.GetTextLineHeight(), inner = style.ItemInnerSpacing.X;
        var dl = ImGui.GetWindowDrawList();
        float gap = style.ItemSpacing.Y, rowHeight = square + gap;
        foreach (var route in _routes)
        {
            Vector2 top0 = ImGui.GetCursorScreenPos();
            float height = !route.Ticked ? rowHeight : route.Height > 0f ? route.Height : rowHeight + (route.Nodes.Length - 1) * _stepHeight;
            if (!ImGui.IsRectVisible(top0, top0 + new Vector2(1f, height)))
            {
                ImGui.Dummy(new Vector2(0f, height - gap));
                continue;
            }
            ImGui.PushID(route.Number);
            bool on = route.Ticked;
            if (ImGui.Selectable("##route", false, ImGuiSelectableFlags.AllowOverlap, new Vector2(0f, square))) on = !on;
            if (ImGui.BeginPopupContextItem("##route_menu"))
            {
                ConditionsMenu(graph, RouteTargets([route]), "");
                ImGui.EndPopup();
            }
            if (ImGui.IsMouseHoveringRect(ImGui.GetItemRectMin(), ImGui.GetItemRectMax()) && ImGui.IsWindowHovered()) _previewRoute = route;
            ImGui.SameLine(0, 0);
            ImGui.Checkbox("##tick", ref on);
            ImGui.SameLine(0, inner);
            Vector2 at = ImGui.GetCursorScreenPos();
            ImGui.Dummy(new Vector2(side, square));
            float top = at.Y + MathF.Round((square - side) * 0.5f);
            dl.AddRectFilled(new Vector2(at.X + 2f, top + 2f), new Vector2(at.X + side - 2f, top + side - 2f), RouteColour(route.Number));
            ImGui.SameLine(0, inner);
            ImGui.AlignTextToFramePadding();
            TextFitted(route.Row ??= RouteLine(graph, route.Nodes));
            if (on)
            {
                route.Steps ??= RouteSteps(game, graph, route);
                DrawNeeds(route, square + inner);
                DrawSteps(route.Steps, square + inner);
            }
            ImGui.PopID();
            if (on)
            {
                route.Height = ImGui.GetCursorScreenPos().Y - top0.Y;
                if (route.Nodes.Length > 1) _stepHeight = Math.Max(0f, (route.Height - rowHeight) / (route.Nodes.Length - 1));
            }
            if (on == route.Ticked) continue;
            route.Ticked = _ticked[MapsOf(route.Nodes)] = on;
            _retick = true;
        }
        if (!_retick) return;
        _retick = false;
        Ticked();
    }

    private string RouteLine(MapGraph graph, int[] nodes)
    {
        string via = string.Join(", ", nodes[1..^1].Select(node => ShownCaption(graph, node)));
        return via.Length == 0 ? Words.Counted(nodes.Length - 1, "teleport") : $"{Words.Counted(nodes.Length - 1, "teleport")} via {via}";
    }

    private List<(MapTarget Target, string Label, string Detail)> RouteSteps(Game game, MapGraph graph, FoundRoute route)
    {
        var nodes = route.Nodes;
        var state = UsedState;
        var steps = new List<(MapTarget, string, string)>(nodes.Length - 1);
        var all = Guard.None;
        var chances = new List<string>();
        for (int step = 0; step + 1 < nodes.Length; step++)
        {
            var (teleport, guard, ev, several) = StepTeleport(graph, nodes[step], nodes[step + 1]);
            all = Guard.Both(all, new Guard(guard.Needs, guard.Unless));
            if (guard.Odds.Chance) chances.Add($"chance in {Name(graph, nodes[step])}, {guard.Odds.Text}");
            string needs = guard.Text(game.Database, work.Translation) is { Length: > 0 } text ? "; " + text : "";
            var at = teleport.At;
            steps.Add((new MapTarget(at.Map, teleport.X, teleport.Y, at.Event, at.Page, at.Line),
                       $"{step + 1}  {Name(graph, nodes[step])}", $"{ev}, to {Name(graph, nodes[step + 1])}{several}{needs}"));
        }
        route.Needs = WayWords.Sentence(string.Join("; ", chances.Prepend(all.Text(game.Database, work.Translation)).Where(part => part.Length > 0)));
        route.Lacks = "";
        if (!_closed && !_unsureOpen || state == null || all.Status(state) == true) return steps;
        if (all.Size + chances.Count > 1) route.Lacks = WayWords.Status(all, game.Database, work.Translation, state);
        else route.Needs = WayWords.Marked(route.Needs, all.Status(state));
        return steps;
    }

    private (WayTeleport Teleport, Guard Guard, string Event, string Several) StepTeleport(MapGraph graph, int from, int to)
    {
        var teleport = graph.Easiest(_links.Way(from, to), UsedState);
        return (teleport, graph.Guards[teleport.Guard], EventLabel(teleport), Elsewhere(teleport));
    }

    private string EventLabel(WayTeleport teleport)
    {
        string through = teleport.Through > 0 ? $", calling common event {work.Label(DbSections.CommonEvents, teleport.Through)}" : "";
        return $"EV{teleport.At.Event:0000}{through}";
    }

    private static string Elsewhere(WayTeleport teleport) => teleport.Several ? ", which may lead elsewhere" : "";

    private static void DrawNeeds(FoundRoute route, float indent)
    {
        if (route.Needs.Length == 0 && route.Lacks.Length == 0) return;
        ImGui.Indent(indent);
        ImGui.PushTextWrapPos(0f);
        if (route.Needs.Length > 0) ColoredText(Gray, route.Needs);
        if (route.Lacks.Length > 0) ImGui.TextUnformatted(route.Lacks);
        ImGui.PopTextWrapPos();
        ImGui.Unindent(indent);
    }

    private void DrawSteps(List<(MapTarget Target, string Label, string Detail)> steps, float indent)
    {
        float line = ImGui.GetTextLineHeight(), second = line + Whole(ImGui.GetStyle().ItemSpacing.Y * 0.5f), tall = second + line, under = Whole(Em(1.4f));
        var dl = ImGui.GetWindowDrawList();
        for (int i = 0; i < steps.Count; i++)
        {
            var (target, label, detail) = steps[i];
            ImGui.PushID(i);
            Vector2 at = ImGui.GetCursorScreenPos() + new Vector2(indent, 0f);
            if (ImGui.Selectable("##step", false, ImGuiSelectableFlags.None, new Vector2(0f, tall)))
            {
                work.OpenMap(target);
            }
            float wide = ImGui.GetContentRegionAvail().X - indent;
            dl.AddText(at, ImGui.GetColorU32(ImGuiCol.Text), Fit(label, wide));
            dl.AddText(at + new Vector2(under, second), ImGui.GetColorU32(Gray), Fit(detail, wide - under));
            if (ImGui.IsItemHovered() && (ImGui.CalcTextSize(label).X > wide || ImGui.CalcTextSize(detail).X > wide - under)) WrappedTooltip(label + "\n" + detail);
            ImGui.PopID();
        }
    }

    private void Others(MapGraph graph, List<(int Node, string Label)> others, string id, List<int>? shown = null, Func<int, string>? tip = null, Func<int, int[]>? link = null)
    {
        ImGui.PushID(id);
        foreach (int row in VisibleRows(shown?.Count ?? others.Count))
        {
            int i = shown?[row] ?? row;
            ImGui.PushID(i);
            if (ImGui.Selectable("##other")) Select(graph, others[i].Node);
            if (link != null && ImGui.BeginPopupContextItem("##link_menu"))
            {
                ConditionsMenu(graph, [("", link(i), LinkConditions(graph, link(i)), 0u)], "");
                ImGui.EndPopup();
            }
            if (tip != null && ImGui.IsItemHovered() && tip(i) is { Length: > 0 } text) WrappedTooltip(text);
            ImGui.SameLine(0, 0);
            TextFitted(others[i].Label);
            ImGui.PopID();
        }
        ImGui.PopID();
    }
}
