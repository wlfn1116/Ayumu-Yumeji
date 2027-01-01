using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;
using Target = (string Label, int[] Nodes, string Subject, uint Colour);

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class ExplorerTab
{
    private readonly List<(int From, int To)> _menuLinks = [];
    private readonly List<FoundRoute> _menuRoutes = [];

    private RouteSearch? _menuSearch;
    private (MapGraph? Graph, int From, int To, bool[]? Open) _menuSearchOf;
    private readonly List<FoundRoute> _menuFound = [];

    private readonly Dictionary<string, Satisfaction> _solved = [];
    private (MapGraph? Links, PageOverlay? State, int Names) _solvedOf;

    private List<FoundRoute> RoutesTo(MapGraph graph, int from, int to)
    {
        if (_shownRoutes.Where(route => route.Nodes.Contains(to)).ToList() is { Count: > 0 } through) return through;
        if (graph.Ids[to] == _selected && _routes.Count > 0) return _routes;
        var open = _linksOpen;
        if (_menuSearch == null || _menuSearchOf != (_links, from, to, open))
        {
            _menuSearchOf = (_links, from, to, open);
            _menuSearch = new RouteSearch(_links, from, to, WantedRoutes, open != null && _links.Route(from, to, open) != null ? open : null);
            _menuFound.Clear();
        }
        _menuSearch.Wanted = WantedRoutes;
        _menuSearch.Step(SearchTime);
        for (int i = _menuFound.Count; i < _menuSearch.Found.Count; i++) _menuFound.Add(new FoundRoute(_menuSearch.Found[i], i));
        return _menuFound;
    }

    private readonly record struct Pick(string Label, IReadOnlyList<int[]> Paths, string Subject, uint Colour, bool Padded);

    private void MapConditions(MapGraph graph, int from, int node)
    {
        bool links = ConnectionsAlone, start = node == from && !links, hidden = IsHidden(node);
        if (!ImGui.BeginMenu("Conditions", !start && !hidden))
        {
            if (start || hidden) Tip(start ? "Routes start on this map." : "Not reached yet.", disabled: true);
            return;
        }
        var targets = links ? ConnectionTargets(graph, node) : RouteTargets(RoutesTo(graph, from, node));
        string every = links ? "every link's conditions" : "every route's conditions";
        if (targets.Count == 0) ImGui.TextDisabled(!links && _menuSearch is { Done: false } ? "Finding routes..." : "No way found");
        else
        {
            Choices(graph, "Satisfy", targets, every, Satisfying, always: true);
            Choices(graph, "Unsatisfy", targets, every, Unsatisfying, always: true);
        }
        ImGui.EndMenu();
    }

    private List<Target> ConnectionTargets(MapGraph graph, int node)
    {
        var targets = new List<Target>();
        int center = graph.NodeOf(_selected);
        if (center < 0) return targets;
        foreach (int other in _both.Concat(_away).Concat(_into))
        {
            if (node != center && node != other) continue;
            if (_outLook[other] >= 0) targets.Add(LinkTarget(graph, center, other));
            if (_inLook[other] >= 0) targets.Add(LinkTarget(graph, other, center));
        }
        return targets;
    }

    private Target LinkTarget(MapGraph graph, int from, int to) =>
        ($"{Name(graph, from)} to {Name(graph, to)}", [from, to], LinkConditions(graph, [from, to]),
         !ConnectionsAlone ? 0u : graph.Ids[from] == _selected ? RouteColour(OutRoute) : RouteColour(InRoute));

    private static string RouteConditions(FoundRoute route) => $"route {route.Number + 1}'s conditions";

    private List<Target> RouteTargets(IEnumerable<FoundRoute> routes) =>
        [.. routes.OrderBy(route => route.Number).Select(route => ($"Route {route.Number + 1}", route.Nodes, RouteConditions(route), RouteColour(route.Number)))];

    private string LinkConditions(MapGraph graph, int[] nodes) => $"the conditions of {Name(graph, nodes[0])} to {Name(graph, nodes[^1])}";

    private void ConditionsMenu(MapGraph graph, List<Target> targets, string everySubject)
    {
        Choices(graph, "Satisfy conditions", targets, everySubject, Satisfying, always: false);
        Choices(graph, "Unsatisfy conditions", targets, everySubject, Unsatisfying, always: false);
    }

    private readonly record struct ConditionAction(Func<MapGraph, IReadOnlyList<int[]>, bool> Can, Action<MapGraph, Pick> Item, string Idle, string IdleAll);

    private ConditionAction Satisfying =>
        new((graph, paths) => Solve(graph, paths) is { } result && (result.Changes.Length > 0 || result.Problems.Length > 0 || result.Chances.Length > 0), SatisfyItem,
            SatisfiedAlready, "All of these are already open with the current values.");

    private ConditionAction Unsatisfying =>
        new((graph, paths) => Changed(graph, paths).Count > 0, UnsatisfyItem, NothingChanged, "None of the values these check are changed.");

    private const string SatisfiedAlready = "Already open with the current values.", NothingChanged = "None of the values it checks are changed.";

    private static void Choices(MapGraph graph, string label, List<Target> targets, string everySubject, ConditionAction action, bool always)
    {
        if (targets.Count == 0) return;
        if (targets.Count == 1 && !always)
        {
            action.Item(graph, new Pick(label, [targets[0].Nodes], targets[0].Subject, 0, false));
            return;
        }
        if (!targets.Exists(target => action.Can(graph, [target.Nodes])))
        {
            ImGui.BeginMenu(label, false);
            Tip(targets.Count == 1 ? action.Idle : action.IdleAll, disabled: true);
            return;
        }
        if (!ImGui.BeginMenu(label)) return;
        bool padded = targets.Exists(target => target.Colour != 0);
        if (targets.Count > 1)
        {
            action.Item(graph, new Pick("All", [.. targets.Select(target => target.Nodes)], everySubject, 0, padded));
            ImGui.Separator();
        }
        foreach (var (name, nodes, subject, colour) in targets) action.Item(graph, new Pick(name, [nodes], subject, colour, padded));
        ImGui.EndMenu();
    }

    private static bool Entry(Pick pick, bool enabled)
    {
        if (!pick.Padded) return ImGui.MenuItem(AsLabel(pick.Label), "", false, enabled);
        float side = ImGui.GetTextLineHeight();
        int pad = (int)MathF.Ceiling((side + InnerGap) / TextWidth(" "));
        bool chosen = ImGui.MenuItem(new string(' ', pad) + AsLabel(pick.Label), "", false, enabled);
        if (pick.Colour == 0) return chosen;
        Vector2 min = ImGui.GetItemRectMin();
        float top = MathF.Round(min.Y + (ImGui.GetItemRectMax().Y - min.Y - side) * 0.5f);
        ImGui.GetWindowDrawList().AddRectFilled(new Vector2(min.X + 2f, top + 2f), new Vector2(min.X + side - 2f, top + side - 2f), enabled ? pick.Colour : Faded(pick.Colour, 0.4f));
        return chosen;
    }

    private string TipText(MapGraph graph, IReadOnlyList<int[]> paths, string outcome) =>
        paths.Count == 1 ? string.Join(" > ", paths[0].Select(node => Name(graph, node))) + "\n" + outcome : outcome;

    private Satisfaction? Solve(MapGraph graph, IReadOnlyList<int[]> paths)
    {
        if (work.Game is not { } game) return null;
        var state = work.Pages;
        if (_solvedOf != (_links, state, _namesVersion))
        {
            _solvedOf = (_links, state, _namesVersion);
            _solved.Clear();
        }
        string asked = string.Join('|', paths.Select(nodes => string.Join(' ', nodes)));
        if (_solved.TryGetValue(asked, out var known)) return known;
        var steps = new List<IReadOnlyList<WayTeleport>>();
        var names = new List<string>();
        foreach (var (from, to) in paths.SelectMany(nodes => nodes.Zip(nodes.Skip(1))).Distinct())
        {
            steps.Add([.. graph.Ranked(_links.Way(from, to), state)]);
            names.Add($"{Name(graph, from)} to {Name(graph, to)}");
        }
        return _solved[asked] = Satisfaction.Of(steps, names, graph.Guards, state, game.Database, work.Translation);
    }

    private void SatisfyItem(MapGraph graph, Pick pick)
    {
        if (work.Game is not { } game || Solve(graph, pick.Paths) is not { } result) return;
        bool open = result.Changes.Length == 0 && result.Problems.Length == 0;
        if (Entry(pick, !open)) Satisfy(game, pick.Subject, result);
        if (!HelpHovered(disabled: true)) return;
        string chances = string.Join("\n", result.Chances);
        string outcome = open ? chances.Length > 0 ? chances : SatisfiedAlready
            : result.Changes.Length == 0 ? "Nothing it needs can be set here."
            : $"Sets {Values(game.Database, result.Changes.Select(change => (change.Kind, change.Id, change.Becomes)), "")}.";
        WrappedTooltip(TipText(graph, pick.Paths, !open && chances.Length > 0 ? outcome + "\n" + chances : outcome));
    }

    private void Satisfy(Game game, string subject, Satisfaction result)
    {
        var set = result.Changes.Select(change => (change.Kind, change.Id, change.Becomes)).ToList();
        var said = new List<string>();
        if (set.Count > 0)
        {
            work.Pages = work.Pages.With(set);
            said.Add($"Satisfied {subject}{(result.Problems.Length > 0 ? " as far as possible" : "")}: {Values(game.Database, set, "")}.");
        }
        work.Log.Log(string.Join(" ", [.. said, .. result.Problems, .. result.Chances]));
    }

    private List<(NeedKind Kind, int Id, int Value)> Changed(MapGraph graph, IReadOnlyList<int[]> paths)
    {
        var pages = work.Pages;
        var read = new HashSet<(NeedKind Kind, int Id)>();
        foreach (int[] nodes in paths)
            for (int step = 0; step + 1 < nodes.Length; step++)
                foreach (var teleport in _links.Way(nodes[step], nodes[step + 1]).Teleports) read.UnionWith(graph.Guards[teleport.Guard].Reads());
        return [.. pages.Facts.Where(fact => read.Contains((fact.Kind, fact.Id)) && fact.Value != pages.Otherwise(fact.Kind, fact.Id))];
    }

    private void UnsatisfyItem(MapGraph graph, Pick pick)
    {
        if (work.Game is not { } game) return;
        var pages = work.Pages;
        var changed = Changed(graph, pick.Paths);
        if (Entry(pick, changed.Count > 0))
        {
            work.Pages = Without();
            work.Log.Log($"Unsatisfied {pick.Subject}: {Returned(work.Pages, "back to ")}.");
        }
        if (HelpHovered(disabled: true))
            WrappedTooltip(TipText(graph, pick.Paths, changed.Count == 0 ? NothingChanged : $"Puts back {Returned(Without(), "to ")}."));

        PageOverlay Without() => PageOverlay.From(pages.Under, pages.Facts.Where(fact => !changed.Contains(fact)));

        string Returned(PageOverlay left, string before) => Values(game.Database, changed.Select(fact => (fact.Kind, fact.Id, left.Value(fact.Kind, fact.Id))), before);
    }

    private string Values(Database db, IEnumerable<(NeedKind Kind, int Id, int Value)> values, string before) =>
        string.Join(", ", values.Select(value => ConditionTable.Line(work, db, value.Kind, value.Id) is var line
            ? $"{line.Type.ToLowerInvariant()} {line.Number} {line.Name}".Replace("  ", " ").TrimEnd() + " " + before + ValueText(value.Kind, value.Value)
            : ""));

    private bool LinesAt(Vector2 mouse)
    {
        _menuLinks.Clear();
        _menuRoutes.Clear();
        var near = new HashSet<(int, int)>();
        foreach (var line in _routeLines)
            if (Away(mouse, line.Tail, line.Head) <= LineReach) near.Add((line.From, line.To));
        if (ConnectionsAlone) _menuLinks.AddRange(near);
        else
            foreach (var route in _shownRoutes)
                if (Enumerable.Range(0, route.Nodes.Length - 1).Any(step => near.Contains((route.Nodes[step], route.Nodes[step + 1])))) _menuRoutes.Add(route);
        return _menuLinks.Count + _menuRoutes.Count > 0;
    }

    private void DrawLinkMenu(MapGraph graph)
    {
        if (!ImGui.BeginPopup("##explorer_link_menu")) return;
        if (_menuRoutes.Count + _menuLinks.Count == 0) ImGui.CloseCurrentPopup();
        ConditionsMenu(graph, RouteTargets(_menuRoutes), "every route's conditions");
        ConditionsMenu(graph, [.. _menuLinks.Select(link => LinkTarget(graph, link.From, link.To))], "every link's conditions");
        ImGui.EndPopup();
    }

    private static string ValueText(NeedKind kind, int value) => kind == NeedKind.Switch ? (value != 0 ? "on" : "off") : ConditionValue.Named(kind, value);
}
