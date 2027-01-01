using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class ExplorerTab
{
    private string _find = "";
    private readonly List<int> _found = [];
    private bool[] _isFound = [];
    private (MapGraph? Graph, string Text) _foundOf = (null, "");
    private int _foundVersion, _foundHidden;
    private double _typedAt = -1;
    private (MapGraph? Graph, int Node, int From, int Center, bool Closed, int Ways, int Hidden, bool Skip) _paneOf;
    private readonly List<(int Node, string Label)> _paneTo = [], _paneFrom = [];
    private readonly List<(int Node, string Label)> _leadsFromUnreached = [];
    private readonly List<(CommandPlace At, string Label)> _leadsFromCommon = [];
    private (int Count, string Text) _routesHeading = (0, "Routes");
    private readonly Fold _unsureHereFold = new();
    private bool _paneKeys, _paneRead;
    private string _paneTitle = "", _paneAbove = "", _paneSize = "", _paneEvents = "", _paneTileset = "", _paneDistance = "", _leadsTo = "", _reachedFrom = "",
                   _routeLine = "", _whyNoWayIn = "";

    private void Select(MapGraph graph, int node)
    {
        _selected = graph.Ids[node];
        Reveal(node);
    }

    private void DrawTabs(Game game, MapGraph graph)
    {
        _previewRoute = null;
        _paneKeys = ImGui.GetIO().NavVisible && ImGui.IsWindowFocused(ImGuiFocusedFlags.ChildWindows);
        if (!BeginGappedTabBar("##explorer_tabs")) return;
        if (Tab("Details", "Details", _findFocus ? "Details" : null))
        {
            DrawPane(game, graph);
            ImGui.EndTabItem();
        }
        TabGap("Details", "Conditions");
        if (Tab("Conditions", "Conditions", null))
        {
            DrawConditions(game, graph);
            ImGui.EndTabItem();
        }
        ImGui.EndTabBar();
    }

    private void DrawPane(Game game, MapGraph graph)
    {
        var style = ImGui.GetStyle();
        if (_focusPane)
        {
            _focusPane = false;
            ImGui.SetWindowFocus();
        }
        ImGui.SetNextItemWidth(-(ClearButtonSize + style.ItemInnerSpacing.X));
        if (_findFocus) StartTyping("##explorer_find");
        _findFocus = false;
        string before = _find;
        InputHint("##explorer_find", "Find by name or number", ref _find);
        bool entered = EnterPressed();
        ImGui.SameLine(0, style.ItemInnerSpacing.X);
        ClearButton("×##clear_explorer_find", "Clear the search", ref _find);
        if (_find != before) _typedAt = ImGui.GetTime();
        Find(graph);
        if (entered && _found.Count > 0)
        {
            _typedAt = -1;
            Select(graph, _found[0]);
        }
        else if (_typedAt >= 0 && ImGui.GetTime() - _typedAt > 0.4)
        {
            _typedAt = -1;
            ShowAll(_found.Where(node => _shown.Length == graph.Count && _shown[node]).ToList());
        }

        float room = ImGui.GetContentRegionAvail().Y;
        if (_foundOf.Text.Length > 0)
        {
            ColoredText(Gray, _found.Count == 0 ? "No map matches." : $"{_found.Count} found");
            if (_found.Count > 0)
            {
                float line = ImGui.GetTextLineHeightWithSpacing();
                float height = MathF.Min(_found.Count * line + style.WindowPadding.Y * 2f, MathF.Max(line * 4f, room * 0.34f));
                ImGui.BeginChild("##explorer_found", new Vector2(0, height), ImGuiChildFlags.Borders);
                foreach (int i in VisibleRows(_found.Count, line))
                {
                    int node = _found[i];
                    ImGui.PushID(node);
                    if (TextRow("##found", Name(graph, node), graph.Ids[node] == _selected)) Select(graph, node);
                    ImGui.PopID();
                }
                ImGui.EndChild();
            }
        }

        BeginRowChild("##explorer_facts");
        int selected = graph.NodeOf(_selected);
        if (selected >= 0) DrawSelected(game, graph, selected);
        else DrawOverview(game, graph);
        EndRowChild();
    }

    private string Above(Game game, MapGraph graph, int map)
    {
        string[] names = [.. game.Tree.Maps.Upwards(map).Skip(1).Where(info => info.Id != 0).Select(info => FolderName(graph, info.Id, info.Name)).Reverse()];
        return names.Length == 0 ? game.Tree.Maps.ContainsKey(map) ? "At the top" : "Not in the tree" : string.Join(" > ", names);
    }

    private void DrawSelected(Game game, MapGraph graph, int node)
    {
        ShownRoutes(graph);
        int from = RouteStart(graph);
        RefreshPane(game, graph, node, from);

        WrappedText(_paneTitle);
        DrawPaneButtons(graph, node, from);
        if (IsHidden(node))
        {
            ColoredText(Gray, "Not reached yet.");
            return;
        }
        DrawMapFacts(graph, node);
        DrawWhyNoWayIn(graph);
        DrawNote(graph, node);
        DrawLinkKey(graph, OpenWays(graph));
        DrawRoutesPart(game, graph, node, from);
        if (_paneRead)
        {
            GroupTitle(_leadsTo);
            Others(graph, _paneTo, "##to", tip: i => WayTip(game, graph, _links.Way(node, _paneTo[i].Node)), link: i => [node, _paneTo[i].Node]);
        }
        GroupTitle(_reachedFrom);
        Others(graph, _paneFrom, "##from", tip: i => WayTip(game, graph, _links.Way(_paneFrom[i].Node, node)), link: i => [_paneFrom[i].Node, node]);
    }

    private void RefreshPane(Game game, MapGraph graph, int node, int from)
    {
        var shown = (graph, node, from, graph.Center, _closed, _linksVersion, _namesVersion, work.Settings.ExplorerSkipClosed);
        if (_paneOf == shown) return;
        _paneOf = shown;
        WhyNoWayIn(graph, node);
        _paneTitle = Name(graph, node);
        _paneAbove = Above(game, graph, graph.Ids[node]);
        var (events, width, height) = graph.Sizes[node];
        (_paneRead, _paneSize, _paneEvents) = (width > 0, $"{width} x {height}", events.ToString());
        int chipset = graph.Chipsets[node];
        _paneTileset = work.Label(DbSections.Tilesets, chipset);
        _paneDistance = node == graph.Center ? "This is the Start/Center" : graph.Distances[node] < 0 ? "No way found" : Words.Counted(graph.Distances[node], "teleport");
        _paneTo.Clear();
        _paneFrom.Clear();
        foreach (int p in graph.PairsOf(node))
        {
            var pair = _links.Pairs[p];
            int other = pair.Other(node);
            if (pair.From(node) is { Any: true } leaves) _paneTo.Add((other, leaves.Count == 1 ? Name(graph, other) : $"{Name(graph, other)}  x{leaves.Count}"));
            if (pair.To(node) is { Any: true } arrives) _paneFrom.Add((other, arrives.Count == 1 ? Name(graph, other) : $"{Name(graph, other)}  x{arrives.Count}"));
        }
        _leadsTo = $"Leads to ({Words.Counted(_paneTo.Count, "map")})";
        _reachedFrom = $"Reached from ({Words.Counted(_paneFrom.Count, "map")})";
        _routeLine = from < 0 ? "The start map doesn't exist."
            : from == node ? "The routes start on this map."
            : IsHidden(from) ? "The map the routes start on isn't reached yet."
            : _routes.Count == 0 ? (_unticked ? "No route uses only the ticked links." : _closed ? "No route is open now." : "No way found.")
            : "";
    }

    private void DrawPaneButtons(MapGraph graph, int node, int from)
    {
        var row = new OptionRow(ImGui.GetStyle().ItemSpacing.X);
        row.Place(Glyphs.Width("Open in the Editor", Glyph.Open));
        if (Glyphs.Button("Open in the Editor", Glyph.Open)) OpenMap(graph.Ids[node]);
        row.Place(Glyphs.Width("Route from here", Glyph.Flag));
        ImGui.BeginDisabled(from == node);
        if (Glyphs.Button("Route from here", Glyph.Flag)) RouteFrom(graph, node);
        ImGui.EndDisabled();
        Tip("Routes start from this map. Ctrl+click another map to see routes to it, or press Ctrl+F and find it by name or number.", disabled: true);
        row.Place(OptionRow.ControlWidth("Start/Center", null));
        bool center = node == graph.Center;
        ImGui.BeginDisabled(center && node == graph.Start);
        if (ImGui.Checkbox("Start/Center", ref center)) Data.SetCenter(graph.Ids[node], center);
        ImGui.EndDisabled();
        Tip(CenterHelp, disabled: true);
        row.Place(OptionRow.ControlWidth("Debug room", null));
        bool debugRoom = Marks.IsDebugRoom(graph.Ids[node]);
        ImGui.BeginDisabled(Data.SharedLocked);
        if (ImGui.Checkbox("Debug room", ref debugRoom)) Marks.SetDebugRoom(graph.Ids[node], debugRoom);
        ImGui.EndDisabled();
        Tip(DebugRoomHelp, disabled: true);
    }

    private void DrawMapFacts(MapGraph graph, int node)
    {
        if (!BeginFacts("##explorer_map")) return;
        Fact("Under", _paneAbove);
        if (_paneRead)
        {
            Fact("Size", _paneSize);
            Fact("Tileset", _paneTileset);
            Fact("Events", _paneEvents);
        }
        Fact("From the Start/Center", _paneDistance);
        if (_whyNoWayIn.Length > 0) Fact("No way in", _whyNoWayIn);
        if (graph.VariableTeleports[node] > 0)
        {
            FactName("By variables");
            ImGui.TextUnformatted(Words.Counted(graph.VariableTeleports[node], "teleport"));
            HelpMarker("Teleports on this map, or in common events it calls, whose destination comes from variables that the commands before them don't set to a few maps. They aren't drawn as links.");
        }
        EndFacts();
    }

    private void DrawRoutesPart(Game game, MapGraph graph, int node, int from)
    {
        if (_routesHeading.Count != _routes.Count) _routesHeading = (_routes.Count, _routes.Count > 1 ? $"Routes ({_routes.Count})" : "Routes");
        GroupTitle(_routesHeading.Text);
        DrawRouteEnds(graph, node, from);
        if (_routeLine.Length > 0)
        {
            ColoredText(Gray, _routeLine);
            return;
        }
        DrawRouteOptions();
        if (_closed) WrappedText(Gray, "No route is open now. Each route below says what stops it.");
        else if (_unsureOpen) WrappedText(Gray, "Can't tell if a route is open now. Each route below says what it depends on.");
        if (_search is { Done: false } search && ImGui.GetTime() - _searchedSince > SearchShownAfter) ColoredText(Gray, $"Finding routes: {search.Found.Count} so far");
        DrawRoutes(game, graph);
    }

    private void DrawRouteEnds(MapGraph graph, int node, int from)
    {
        var style = ImGui.GetStyle();
        float fromTo = LabelWidth("From", "To");
        FormLabel("From", fromTo);
        ImGui.SetNextItemWidth(Fill);
        string Shown(string name) => Fit(name, ImGui.CalcItemWidth() - ImGui.GetFrameHeight() - style.FramePadding.X * 2f);
        int picked = NamePicker.Pick("##route_from", from >= 0 ? Shown(Name(graph, from)) : "", graph.Count, n => Name(graph, n), from);
        if (picked >= 0) RouteFrom(graph, picked);
        FormLabel("To", fromTo);
        float swap = Glyphs.Width("Swap", Glyph.Swap);
        ImGui.SetNextItemWidth(MathF.Max(Em(4f), ImGui.GetContentRegionAvail().X - swap - style.ItemSpacing.X));
        int to = NamePicker.Pick("##route_to", Shown(Name(graph, node)), graph.Count, n => Name(graph, n), node);
        if (to >= 0 && to != node) Select(graph, to);
        ImGui.SameLine();
        ImGui.BeginDisabled(from < 0 || from == node);
        if (Glyphs.Button("Swap", Glyph.Swap))
        {
            RouteFrom(graph, node);
            Select(graph, from);
        }
        ImGui.EndDisabled();
    }

    private string WayTip(Game game, MapGraph graph, MapWay way)
    {
        if (!way.Any) return "";
        var teleport = graph.Easiest(way, UsedState);
        var guard = graph.Guards[teleport.Guard];
        return guard.Any || guard.Odds.Chance || teleport.Several ? string.Join("\n", WayLines(game, graph, way)) : "";
    }

    private const int MostWays = 6;

    private List<string> WayLines(Game game, MapGraph graph, MapWay way)
    {
        var state = UsedState;
        var ways = graph.Ranked(way, state).DistinctBy(teleport => (teleport.Guard, teleport.Several, teleport.At.Event, teleport.Through)).ToList();
        var first = graph.Guards[ways[0].Guard];
        if (!ways[0].Several && !first.Odds.Chance && (state == null ? !first.Any : first.Status(state) == true)) ways.RemoveRange(1, ways.Count - 1);
        var lines = new List<string>(ways.Count * 2);
        foreach (var teleport in ways.Take(MostWays))
        {
            var guard = graph.Guards[teleport.Guard];
            string needs = guard.Text(game.Database, work.Translation) is { Length: > 0 } text ? text : "no conditions";
            if (state != null && guard.Any) needs = WayWords.Marked(needs, MapLeads.Open(guard, teleport.Several, state));
            lines.Add($"{(lines.Count == 0 ? "" : "Or ")}{EventLabel(teleport)}{Elsewhere(teleport)}; {needs}");
        }
        if (ways.Count > MostWays) lines.Add($"Or {Words.Counted(ways.Count - MostWays, "other way")}");
        return lines;
    }

    private void WhyNoWayIn(MapGraph graph, int node)
    {
        (_whyNoWayIn, _unsureHereFold.Filter) = ("", "");
        _leadsFromUnreached.Clear();
        _leadsFromCommon.Clear();
        if (node >= graph.NoWayIn.Length || _index == null) return;
        bool none = graph.NoWayIn[node];
        var maps = new HashSet<int>();
        foreach (var at in graph.LeadsIn(_index, node))
        {
            if (at.InCommonEvent)
            {
                if ((none || graph.RunsAnywhere.Contains(at.Event)) && !_leadsFromCommon.Exists(known => known.At.Event == at.Event))
                    _leadsFromCommon.Add((at, work.Label(DbSections.CommonEvents, at.Event)));
            }
            else if (none && graph.NodeOf(at.Map) is >= 0 and int from && maps.Add(from)) _leadsFromUnreached.Add((from, Name(graph, from)));
        }
        if (!none) return;
        _whyNoWayIn = (_leadsFromUnreached.Count > 0, _leadsFromCommon.Count > 0) switch
        {
            (false, false) => graph.Unsure.Count > 0 ? "Nothing leads here but teleports by variables that can hold any number" : _index.Failed.Count > 0 ? "Nothing that could be read leads here" : "Nothing in the game leads here",
            (true, false) => "Only maps with no way in lead here",
            (false, true) => "Only common events that never run lead here",
            _ => "Only maps with no way in and common events that never run lead here",
        };
    }

    private void DrawWhyNoWayIn(MapGraph graph)
    {
        if (_leadsFromUnreached.Count > 0)
        {
            WrappedText(Gray, "These maps lead here, but no way in was found to them either:");
            Others(graph, _leadsFromUnreached, "##leads_from");
        }
        if (_leadsFromCommon.Count > 0)
        {
            WrappedText(Gray, _whyNoWayIn.Length > 0 ? "These common events lead here, but nothing that runs calls them:"
                : "Common events that lead here from any map:");
            for (int i = 0; i < _leadsFromCommon.Count; i++)
            {
                ImGui.PushID(i);
                if (TextRow("##leads_common", _leadsFromCommon[i].Label)) work.Open(_leadsFromCommon[i].At);
                ImGui.PopID();
            }
        }
        if (_whyNoWayIn.Length == 0 || graph.Unsure.Count == 0) return;
        WrappedText(Gray, "A teleport whose map comes from a variable that can hold any number might lead here too.");
        DrawUnsure(graph, "unsure_here", _unsureHereFold);
    }
}
