using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class ExplorerTab
{
    private readonly Background<Compared> _comparing = new();
    private Compared? _compared;
    private string _comparingFolder = "";
    private readonly List<ChangeLink> _changes = [];
    private (MapGraph? Graph, Compared? Of, int Links) _changesOf;
    private readonly List<((int A, int B) Of, string Label)>[] _compareLines = [[], [], []];
    private readonly List<(int Node, string Label)> _onlyHere = [];
    private readonly List<(int Map, string Label)> _onlyThere = [];
    private readonly Fold[] _compareFolds = [new(), new(), new()];
    private readonly Fold _onlyHereFold = new(), _onlyThereFold = new();
    private (MapGraph? Graph, Compared? Of, int Hidden) _compareLinesOf;

    private sealed record Compared(string Folder, GraphDiff Diff, int GameVersion);

    private static readonly uint[] ChangeColours = [Hex(0x2F7DFF), Hex(0xE8332A), Hex(0xF2A900)];
    private const int LinkAdded = 0, LinkRemoved = 1, LinkChanged = 2;

    private void ForgetCompare()
    {
        _comparing.Cancel();
        work.EndProgress(_comparing);
        (_compared, _comparingFolder, _changesOf, _compareLinesOf) = (null, "", default, default);
        _changes.Clear();
        foreach (var lines in _compareLines) lines.Clear();
    }

    private void Compare(MapGraph graph)
    {
        if (work.Game is not { } game || !NativeDialogs.PickFolder(Path.GetDirectoryName(game.Folder.TrimEnd('\\', '/')), out string path)) return;
        if (!Game.LooksLikeGame(path))
        {
            work.Log.LogError($"Could not compare with {path}: it is not a game folder.");
            return;
        }
        if (DeltaFolder.SameFolder(path, game.Folder))
        {
            work.Log.LogError("Could not compare with the game that is open. Pick another version's folder.");
            return;
        }
        int version = work.GameVersion, codePage = work.Settings.CodePage;
        var opened = GameSnapshot.Take(game);
        _comparingFolder = path;
        _comparing.Start((cancel, progress) =>
        {
            var other = Game.OpenCopy(path, opened, codePage);
            var snapshot = GameSnapshot.Take(other);
            var index = GameIndex.Build(snapshot, progress, cancel);
            var there = MapGraph.Build(snapshot, index, cancel);
            return new Compared(path, GraphCompare.Compare(graph, there, cancel), version);
        });
    }

    public void Frame()
    {
        if (work.Game == null && _comparing.Running)
        {
            _comparing.Cancel();
            work.EndProgress(_comparing);
            return;
        }
        if (_comparing.TryTake(out var made, out var error))
        {
            work.EndProgress(_comparing);
            if (made == null) work.Log.LogError($"Could not compare with {_comparingFolder}: {error?.Message}");
            else
            {
                _compared = made;
                var diff = made.Diff;
                work.Log.Log($"Compared with {made.Folder}: {Words.Counted(diff.Added.Length, "link")} added, {Words.Counted(diff.Removed.Length, "link")} removed, " +
                             $"{Words.Counted(diff.Changed.Length, "link")} changed, {Words.Counted(diff.OnlyHere.Length, "map")} only in this version and {Words.Counted(diff.OnlyThere.Length, "map")} only in the other.");
            }
        }
        else if (_comparing.Progress is var (done, total)) work.ShowProgress(_comparing, done, total, "Comparing versions");
        else if (!_comparing.Running) work.EndProgress(_comparing);
    }

    private readonly record struct ChangeLink(int A, int B, int Kind, bool TwoWay, ExportDash Dash, bool Forth, bool Back);

    private void MakeChanges(MapGraph graph)
    {
        if (_changesOf == (graph, _compared, _linksVersion)) return;
        _changesOf = (graph, _compared, _linksVersion);
        _changes.Clear();
        if (_compared is not { } compared) return;
        void Add(LinkState[] states, int kind)
        {
            foreach (var state in states)
            {
                if (graph.NodeOf(state.A) is not (>= 0 and int a) || graph.NodeOf(state.B) is not (>= 0 and int b)) continue;
                if (kind != LinkRemoved && PairOf(a, b) is >= 0 and int p)
                {
                    var (dash, _, forth, back) = Look(p);
                    if (_links.Pairs[p].Any) _changes.Add(new ChangeLink(a, b, kind, _links.Pairs[p].TwoWay, dash, forth, back));
                    continue;
                }
                var was = ExportWay.DashOf(state.Kind);
                if (was == ExportDash.Dashed && _linksOpen != null) was = ExportDash.Wavy;
                if (work.Settings.ExplorerLinkKinds[(int)was]) _changes.Add(new ChangeLink(a, b, kind, state.Forth && state.Back, was, state.Forth, state.Back));
            }
        }
        Add(compared.Diff.Changed, LinkChanged);
        Add(compared.Diff.Removed, LinkRemoved);
        Add(compared.Diff.Added, LinkAdded);
    }

    private IEnumerable<ChangeLink> ShownChanges(bool? twoWay) => _compared == null || !work.Settings.ExplorerChanges ? []
        : _changes.Where(change => _shown[change.A] && _shown[change.B] && (twoWay == null || change.TwoWay == twoWay));

    private void DrawChanges(ImDrawListPtr dl)
    {
        foreach (var change in ShownChanges(WantedTwoWay))
        {
            if (Beyond(change.A, change.B) || Between(change.A, change.B, least: 9f) is not var (tail, head)) continue;
            Link(dl, change.Forth ? tail : head, change.Forth ? head : tail, 2f, ChangeColours[change.Kind], change.Forth != change.Back ? MathF.Max(_view.Arrow, 7f) : 0f, change.Dash);
        }
    }

    private void MakeCompareLines(MapGraph graph)
    {
        if (_compareLinesOf == (graph, _compared, _namesVersion)) return;
        _compareLinesOf = (graph, _compared, _namesVersion);
        foreach (var lines in _compareLines) lines.Clear();
        _onlyHere.Clear();
        _onlyThere.Clear();
        if (_compared is not { } compared) return;
        var diff = compared.Diff;
        var there = diff.OnlyThere.ToDictionary(map => map.Map, map => map.Label);
        string Of(int map, int node) => node >= 0 ? Name(graph, node) : there.GetValueOrDefault(map, map.ToString("0000"));
        void Fill(LinkState[] states, int kind)
        {
            foreach (var (from, to) in states.Select(state => state.Forth ? (state.A, state.B) : (state.B, state.A)).Order())
            {
                int a = graph.NodeOf(from), b = graph.NodeOf(to);
                _compareLines[kind].Add(((a, b), $"{Of(from, a)}  to  {Of(to, b)}"));
            }
        }
        Fill(diff.Added, LinkAdded);
        Fill(diff.Removed, LinkRemoved);
        Fill(diff.Changed, LinkChanged);
        foreach (int map in diff.OnlyHere)
            if (graph.NodeOf(map) is >= 0 and int node) _onlyHere.Add((node, Name(graph, node)));
        _onlyThere.AddRange(diff.OnlyThere);
    }

    private static readonly string[] ChangeHeads = ["Links added", "Links removed", "Links changed"], ChangeIds = ["links_added", "links_removed", "links_changed"];

    private void DrawCompare(MapGraph graph)
    {
        if (_compared is not { } compared) return;
        MakeCompareLines(graph);
        GroupTitle("Compared with another version");
        WrappedText(compared.Folder);
        if (compared.GameVersion != work.GameVersion) WrappedText(Gray, "This version has changed since. Compare again to bring the lists up to date.");
        if (ImGui.Button("Stop comparing")) (_compared, _comparingFolder) = (null, "");
        if (_compared == null) return;

        var dl = ImGui.GetWindowDrawList();
        float side = ImGui.GetTextLineHeight(), gap = InnerGap, wide = Whole(Em(1.6f));
        for (int kind = 0; kind < 3; kind++)
        {
            var lines = _compareLines[kind];
            Vector2 at = ImGui.GetCursorScreenPos();
            float middle = Whole(at.Y + ImGui.GetFrameHeight() * 0.5f);
            Link(dl, new Vector2(at.X, middle), new Vector2(at.X + wide, middle), 2f, ChangeColours[kind], 0f);
            ImGui.SetCursorScreenPos(at + new Vector2(wide + gap + (lines.Count == 0 ? ImGui.GetTreeNodeToLabelSpacing() : 0f), 0f));
            ImGui.AlignTextToFramePadding();
            if (lines.Count == 0)
            {
                ColoredText(Gray, $"{ChangeHeads[kind]} (0)");
                continue;
            }
            if (Folded($"{ChangeHeads[kind]} ({lines.Count})", ChangeIds[kind], lines, _compareFolds[kind])) DrawCompareLines(graph, lines, ChangeIds[kind], _compareFolds[kind].Shown);
        }
        if (_onlyHere.Count == 0) ColoredText(Gray, "No map is only in this version.");
        else FoldedMaps(graph, $"Maps only in this version ({_onlyHere.Count})", "only_here", _onlyHere, _onlyHereFold);
        if (_onlyThere.Count == 0) ColoredText(Gray, "No map is only in the other version.");
        else if (Folded($"Maps only in the other version ({_onlyThere.Count})", "only_there", _onlyThere, _onlyThereFold))
            foreach (int row in VisibleRows(_onlyThereFold.Shown.Count)) TextFitted(_onlyThere[_onlyThereFold.Shown[row]].Label);
    }

    private void DrawCompareLines(MapGraph graph, List<((int A, int B) Of, string Label)> lines, string id, List<int> shown)
    {
        ImGui.PushID(id);
        foreach (int row in VisibleRows(shown.Count))
        {
            var ((a, b), label) = lines[shown[row]];
            ImGui.PushID(shown[row]);
            if (TextRow("##change", label))
            {
                if (Math.Max(a, b) >= 0) Select(graph, a >= 0 ? a : b);
                if (a >= 0 && b >= 0) ShowAll([a, b]);
            }
            ImGui.PopID();
        }
        ImGui.PopID();
    }
}
