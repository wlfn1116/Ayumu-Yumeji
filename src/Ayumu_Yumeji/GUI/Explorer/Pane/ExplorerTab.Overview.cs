using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class ExplorerTab
{
    private (MapGraph? Graph, int Version, int Center, int Open, int Hidden) _overviewOf;
    private readonly List<(string Name, string Value)> _overview = [];
    private readonly string[] _linkKey = ["", "", "", "", ""];
    private readonly List<(int Node, string Label)> _noWayIn = [];
    private readonly List<(CommandPlace At, string Label)> _unsure = [];
    private (MapGraph? Graph, int Version, int Names) _unsureOf;
    private readonly Fold _noWayInFold = new(), _unsureFold = new();
    private const int LongList = 20;
    private (MapGraph? Graph, int Open) _linkKeyOf;

    private sealed class Fold
    {
        public string Filter = "";
        public readonly List<int> Shown = [];
    }

    private static bool Folded<T>(string heading, string id, List<(T Of, string Label)> lines, Fold fold)
    {
        int count = lines.Count;
        ImGui.SetNextItemOpen(count <= LongList, ImGuiCond.Once);
        if (!ImGui.TreeNodeEx($"{heading}###{id}", ImGuiTreeNodeFlags.SpanAvailWidth | ImGuiTreeNodeFlags.NoTreePushOnOpen)) return false;
        bool filtered = count > LongList;
        if (filtered)
        {
            var style = ImGui.GetStyle();
            ImGui.SetNextItemWidth(-(ClearButtonSize + style.ItemInnerSpacing.X));
            InputHint($"##{id}_filter", "Filter by name or number", ref fold.Filter);
            ImGui.SameLine(0, style.ItemInnerSpacing.X);
            ClearButton($"×##clear_{id}_filter", "Clear the filter", ref fold.Filter);
        }
        fold.Shown.Clear();
        for (int i = 0; i < count; i++)
            if (!filtered || fold.Filter.Length == 0 || lines[i].Label.Contains(fold.Filter, StringComparison.OrdinalIgnoreCase)) fold.Shown.Add(i);
        if (fold.Shown.Count == 0) ColoredText(Gray, "Nothing matches.");
        return true;
    }

    private void FoldedMaps(MapGraph graph, string heading, string id, List<(int Node, string Label)> lines, Fold fold)
    {
        if (Folded(heading, id, lines, fold)) Others(graph, lines, Id("##", id), fold.Shown);
    }

    private void ListUnsure(MapGraph graph)
    {
        if (_unsureOf == (graph, work.GameVersion, _namesVersion)) return;
        _unsureOf = (graph, work.GameVersion, _namesVersion);
        _unsure.Clear();
        if (work.Text != null)
            foreach (var at in graph.Unsure) _unsure.Add((at, work.Place(at, graph.NodeOf(at.Map) is >= 0 and int node ? Name(graph, node) : null)));
    }

    private void DrawUnsure(MapGraph graph, string id, Fold fold)
    {
        ListUnsure(graph);
        if (_unsure.Count == 0 || !Folded($"Teleports that could go to any map ({_unsure.Count})", id, _unsure, fold)) return;
        foreach (int row in VisibleRows(fold.Shown.Count))
        {
            int i = fold.Shown[row];
            ImGui.PushID(i);
            if (TextRow("##unsure", _unsure[i].Label, tip: "Its destination comes from a variable that can hold any number. Click to open it.")) work.Open(_unsure[i].At);
            ImGui.PopID();
        }
    }

    private void DrawLinkKey(MapGraph graph, bool[]? open)
    {
        if (graph.Count == 0) return;
        if (_linkKeyOf != (graph, _openVersion))
        {
            _linkKeyOf = (graph, _openVersion);
            var drawn = new int[4];
            var state = UsedState;
            foreach (var pair in graph.Pairs)
            {
                int kinds = 0;
                foreach (var way in (ReadOnlySpan<MapWay>)[pair.Forth, pair.Back])
                    if (way.Any)
                        foreach (var teleport in way.Teleports) kinds |= 1 << (int)TeleportDash(graph, teleport, state);
                for (int i = 0; i < 4; i++) drawn[i] += kinds >> i & 1;
            }
            string[] names = open == null ? ["No conditions", "Chance", "Conditional", "Uncertain"] : ["Open", "Chance", "Closed", "Uncertain"];
            for (int i = 0; i < 4; i++) _linkKey[i] = $"{names[i]} ({drawn[i]})";
            _linkKey[4] = $"Maps with no links ({graph.Unlinked})";
        }
        var dl = ImGui.GetWindowDrawList();
        var settings = work.Settings;
        float wide = Em(1.6f);
        GroupTitle("Links");
        for (var dash = ExportDash.Solid; dash <= ExportDash.Wavy && graph.Pairs.Length > 0; dash++)
        {
            Vector2 at = DrawKeyRow((int)dash, wide, ref settings.ExplorerLinkKinds[(int)dash]);
            if (dash == ExportDash.Dotted && ImGui.IsItemHovered())
                WrappedTooltip("The teleports of these links depend on a random number, so no conditions close them.");
            if (dash == ExportDash.Wavy && ImGui.IsItemHovered())
                WrappedTooltip("The teleports of these links depend on something no save settles, such as a timer, or take their map from variables that can hold several maps.");
            Link(dl, at, at + new Vector2(wide, 0f), 1f, open != null && dash == ExportDash.Dashed ? Faded(ClosedRed, 0.9f * ClosedAlpha) : Faded(Line, 0.9f), 0f, dash);
        }
        Vector2 alone = DrawKeyRow(4, wide, ref settings.ExplorerUnlinked);
        dl.AddCircleFilled(new Vector2(Whole(alone.X + wide * 0.5f), alone.Y), Em(0.25f), Faded(Line, 0.9f));
    }

    private Vector2 DrawKeyRow(int row, float wide, ref bool on)
    {
        float square = ImGui.GetFrameHeight(), gap = InnerGap;
        ImGui.PushID(row);
        if (ImGui.Selectable("##link_kind", false, ImGuiSelectableFlags.AllowOverlap, new Vector2(0f, square))) on = !on;
        ImGui.SameLine(0, 0);
        ImGui.Checkbox("##link_tick", ref on);
        ImGui.SameLine(0, gap);
        Vector2 at = ImGui.GetCursorScreenPos();
        ImGui.Dummy(new Vector2(wide, square));
        ImGui.SameLine(0, gap);
        ImGui.AlignTextToFramePadding();
        TextFitted(_linkKey[row]);
        ImGui.PopID();
        return new Vector2(at.X, Whole(at.Y + square * 0.5f));
    }

    private void DrawOverview(Game game, MapGraph graph)
    {
        var open = OpenWays(graph);
        ListOverview(graph);
        if (BeginFacts("##explorer_overview"))
        {
            foreach (var (name, value) in _overview) Fact(name, value);
            if (graph.Start >= 0)
            {
                FactName("A new game starts on");
                if (TextRow("##start", Name(graph, graph.Start))) Select(graph, graph.Start);
            }
            if (graph.Center >= 0 && graph.Center != graph.Start)
            {
                FactName("Start/Center");
                if (TextRow("##center", Name(graph, graph.Center))) Select(graph, graph.Center);
            }
            EndFacts();
        }
        if (_noWayIn.Count > 0)
        {
            FoldedMaps(graph, $"No way in ({Words.Counted(_noWayIn.Count, "map")})", "no_way_in", _noWayIn, _noWayInFold);
            DrawUnsure(graph, "unsure", _unsureFold);
        }
        ListMarked(graph);
        DrawDebugRooms(graph);
        if (_bookmarkLines.Count > 0) FoldedMaps(graph, $"Bookmarks ({Words.Counted(_bookmarkLines.Count, "map")})", "bookmarks", _bookmarkLines, _bookmarkFold);
        DrawLinkKey(graph, open);
        DrawCompare(graph);
        DrawColours(game, graph, work.Settings.ExplorerColour);
    }

    private void ListOverview(MapGraph graph)
    {
        if (_overviewOf == (graph, work.GameVersion, graph.Center, _openVersion, _namesVersion)) return;
        _overviewOf = (graph, work.GameVersion, graph.Center, _openVersion, _namesVersion);
        _overview.Clear();
        int twoWay = graph.Pairs.Count(pair => pair.TwoWay), byVariables = graph.VariableTeleports.Sum();
        _overview.Add(("Maps", graph.Count.ToString()));
        _overview.Add(("Links", graph.Pairs.Length == 0 ? "0" : $"{graph.Pairs.Length}, {twoWay} of them two-way"));
        if (graph.Center >= 0) _overview.Add(("Reached from the Start/Center", graph.Farthest == 0 ? "1" : $"{graph.Reached}, the farthest {Words.Counted(graph.Farthest, "teleport")} away"));
        _overview.Add(("With no links", graph.Unlinked.ToString()));
        if (byVariables > 0) _overview.Add(("By variables", $"{Words.Counted(byVariables, "teleport")}, not drawn as links"));
        _noWayIn.Clear();
        for (int node = 0; node < graph.NoWayIn.Length; node++)
            if (graph.NoWayIn[node]) _noWayIn.Add((node, Name(graph, node)));
        string unsure = graph.Unsure.Count == 1 ? "1 teleport that uses variables" : $"{graph.Unsure.Count} teleports that use variables";
        string unread = $"{Words.Counted(_index?.Failed.Count ?? 0, "map")} that can't be read";
        _overview.Add(("No way in", (_noWayIn.Count, graph.Unsure.Count > 0, _index?.Failed.Count > 0) switch
        {
            (0, _, _) => "None",
            (int maps, false, false) => Words.Counted(maps, "map"),
            (int maps, true, false) => $"{Words.Counted(maps, "map")}; {unsure} could still lead there",
            (int maps, false, true) => $"{Words.Counted(maps, "map")}; {unread} could still lead there",
            (int maps, true, true) => $"{Words.Counted(maps, "map")}; {unsure} and {unread} could still lead there",
        }));
    }

    private void DrawColours(Game game, MapGraph graph, string colour)
    {
        if (colour == "none") return;
        Style(graph, RoutesAlone, ConnectionsAlone);
        GroupTitle(colour == "distance" ? "Color: distance from the Start/Center" : "Color: map tree folder");
        if (colour == "distance")
        {
            DrawDistances(graph);
            return;
        }
        foreach (var (folder, maps, color) in _folders) Coloured(color, $"{FolderName(graph, folder, game.Tree.Name(folder))}  ({Words.Counted(maps, "map")})");
        if (_otherMaps > 0) Coloured(Apart, _folders.Count == 0 ? "No folder holds more than one map" : $"{Words.Counted(_otherFolders, "other folder")}  ({Words.Counted(_otherMaps, "map")})");
    }

    private void DrawDistances(MapGraph graph)
    {
        if (graph.Reached < graph.Count) Coloured(_unreached, "Not reached from the Start/Center");
        if (graph.Farthest == 0)
        {
            if (graph.Center >= 0) Coloured(Shade(0f), "The Start/Center");
            return;
        }
        string far = graph.Farthest.ToString();
        float wide = MathF.Max(Em(6f), ImGui.GetContentRegionAvail().X - TextWidth("0") - TextWidth(far) - InnerGap * 2f), side = ImGui.GetTextLineHeight();
        ImGui.TextUnformatted("0");
        ImGui.SameLine(0, InnerGap);
        Vector2 at = ImGui.GetCursorScreenPos();
        ImGui.Dummy(new Vector2(wide, side));
        int steps = Math.Clamp(graph.Farthest + 1, 2, 24);
        var dl = ImGui.GetWindowDrawList();
        for (int step = 0; step < steps; step++)
            dl.AddRectFilled(at + new Vector2(MathF.Floor(wide * step / steps), 2f), at + new Vector2(MathF.Floor(wide * (step + 1) / steps), side - 2f),
                             Shade(step / (float)(steps - 1)));
        ImGui.SameLine(0, InnerGap);
        ImGui.TextUnformatted(far);
    }

    private static void Coloured(uint color, string text)
    {
        Swatch(color);
        TextFitted(text);
    }
}
