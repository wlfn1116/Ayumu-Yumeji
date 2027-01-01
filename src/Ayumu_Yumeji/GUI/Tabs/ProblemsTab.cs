using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class ProblemsTab(Workspace work) : ITab
{
    private static readonly ProblemKind[] Kinds = Enum.GetValues<ProblemKind>();
    private static readonly ProblemGroup[] Groups = Enum.GetValues<ProblemGroup>();

    public string Title => "Problems";
    public bool Available => work.Settings.Experiment("problems");

    private sealed record Found(List<GameProblem> Problems, List<int> Unread, DbSection[] Damaged);

    private Found? _found;
    private List<GameProblem> _problems = [];
    private readonly List<string> _where = [], _what = [];
    private int _namedFor = -1;
    private readonly List<int> _rows = [];
    private readonly int[] _counts = new int[Kinds.Length];
    private readonly Background<Found> _looking = new();
    private bool _looked, _refilter = true;
    private string _filter = "", _filtered = "", _leftOut = "";
    private int _lookedAt = -1;

    public void Draw()
    {
        if (work.Game is not { } game)
        {
            ColoredText(Gray, "Open a game on the Game tab first.");
            return;
        }
        if (work.Index is not { } index)
        {
            ColoredText(Gray, work.MapsUnread);
            return;
        }
        TakeFound();
        if (_namedFor != work.TranslationVersion && work.Text is { } text) Describe(text);
        DrawCheck(game, index);
        if (!_looked) return;
        DrawFilter();
        if (_leftOut.Length > 0) WrappedText(Yellow, _leftOut);
        DrawKinds();
        DrawProblems(fresh: RefreshRows());
    }

    private void TakeFound()
    {
        if (!_looking.TryTake(out var found, out var error)) return;
        if (error != null) work.Log.LogWarning("Looking for problems failed: " + error.Message);
        (_found, _problems) = (found, found?.Problems ?? []);
        Array.Clear(_counts);
        foreach (var problem in _problems) _counts[(int)problem.Kind]++;
        (_looked, _refilter, _namedFor) = (error == null, true, -1);
    }

    private void Describe(CommandText text)
    {
        (_namedFor, _refilter) = (work.TranslationVersion, true);
        _leftOut = _found == null ? "" : work.LeftOut("checked", _found.Unread, _found.Damaged);
        _where.Clear();
        _what.Clear();
        foreach (var problem in _problems)
        {
            _where.Add(problem.At is { } at ? work.Place(at)
                : problem.Switch > 0 ? $"Switch {work.Label(DbSections.Switches, problem.Switch)}"
                : problem.Variable > 0 ? $"Variable {work.Label(DbSections.Variables, problem.Variable)}"
                : problem.Where);
            _what.Add(problem.What(text.MapName));
        }
    }

    private void DrawCheck(Game game, GameIndex index)
    {
        ImGui.BeginDisabled(_looking.Running);
        if (Theme.PrimaryButton(_looked ? "Check again" : "Check the game"))
        {
            _lookedAt = work.GameVersion;
            var snapshot = GameSnapshot.Take(game);
            int[] debugRooms = [.. snapshot.MapFiles.Keys.Where(work.Data.Marks.IsDebugRoom)];
            var graph = ReferenceEquals(work.GraphIndex, index) ? work.Graph : null;
            bool maniacLoops = game.Runtime.ManiacLoops;
            var weather = GameWeather.Unnoticed(work.EffectSystem, index);
            _looking.Start((cancel, _) => new Found(GameProblems.Find(snapshot, index, graph, debugRooms, maniacLoops, weather, cancel), index.Failed,
                                                    [.. snapshot.Database.DamagedSections]));
        }
        ImGui.EndDisabled();
        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        WrappedText(Gray, _looking.Running ? "Checking every map..."
            : !_looked ? "Unsaved changes are not checked."
            : _lookedAt != work.GameVersion ? $"{Words.Counted(_problems.Count, "problem")} found before your latest changes. Double-click or press Enter to open one."
            : $"{Words.Counted(_problems.Count, "problem")} found. Double-click or press Enter to open one.");
    }

    private void DrawKinds()
    {
        var hidden = work.Settings.ProblemsHidden;
        float labels = LabelWidth([.. Groups.Select(group => GameProblems.Name(group))]);
        foreach (var group in Groups)
        {
            if (!Kinds.Any(kind => GameProblems.Group(kind) == group && _counts[(int)kind] > 0)) continue;
            ImGui.PushStyleColor(ImGuiCol.Text, Color(group));
            FormLabel(GameProblems.Name(group), labels);
            ImGui.PopStyleColor();
            var row = new OptionRow();
            foreach (var kind in Kinds)
            {
                if (GameProblems.Group(kind) != group || _counts[(int)kind] == 0) continue;
                string key = GameProblems.Key(kind);
                bool shown = !hidden.Contains(key), was = shown;
                row.Checkbox($"{GameProblems.Name(kind)} ({_counts[(int)kind]})##{key}", ref shown);
                if (shown == was) continue;
                if (shown) hidden.Remove(key);
                else hidden.Add(key);
                _refilter = true;
            }
        }
    }

    private bool RefreshRows()
    {
        string filter = _filter.Trim();
        if (!_refilter && filter == _filtered) return false;
        (_refilter, _filtered) = (false, filter);
        var hidden = work.Settings.ProblemsHidden;
        _rows.Clear();
        for (int i = 0; i < _problems.Count; i++)
            if (!hidden.Contains(GameProblems.Key(_problems[i].Kind)) && Matches(i, filter)) _rows.Add(i);
        return true;
    }

    private void DrawProblems(bool fresh)
    {
        float type = TextWidth("Type");
        foreach (var kind in Kinds)
            if (_counts[(int)kind] > 0) type = MathF.Max(type, TextWidth(GameProblems.Name(kind)));
        if (!ImGui.BeginTable("##problems", 3, Grid | ImGuiTableFlags.ScrollY)) return;
        ImGui.TableSetupScrollFreeze(0, 1);
        float room = ImGui.GetContentRegionAvail().X;
        ImGui.TableSetupColumn("Where", ImGuiTableColumnFlags.WidthFixed, MathF.Min(Em(26f), room * 0.35f));
        ImGui.TableSetupColumn("Type", ImGuiTableColumnFlags.WidthFixed, MathF.Min(type + ImGui.GetStyle().CellPadding.X * 2f, room * 0.3f));
        ImGui.TableSetupColumn("Problem", ImGuiTableColumnFlags.WidthStretch);
        HeadersRow("problems", _rows, fresh, ProblemOrder);
        foreach (int r in VisibleRows(_rows.Count))
        {
            int i = _rows[r];
            var problem = _problems[i];
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.PushID(i);
            RowSelectable("##problem");
            if (ItemOpened()) Open(problem);
            ImGui.SameLine(0, 0);
            TextFitted(_where[i]);
            ImGui.PopID();
            ImGui.TableNextColumn();
            TextFitted(Color(GameProblems.Group(problem.Kind)), GameProblems.Name(problem.Kind));
            ImGui.TableNextColumn();
            TextFitted(_what[i]);
        }
        EndGrid();
    }

    private Comparison<int>? ProblemOrder(string column) => column switch
    {
        "Where" => (a, b) => Natural.Compare(_where[a], _where[b]),
        "Type" => (a, b) => GameProblems.Group(_problems[a].Kind).CompareTo(GameProblems.Group(_problems[b].Kind)) is var c and not 0 ? c
            : Natural.Compare(GameProblems.Name(_problems[a].Kind), GameProblems.Name(_problems[b].Kind)),
        "Problem" => (a, b) => Natural.Compare(_what[a], _what[b]),
        _ => null,
    };

    private static Vector4 Color(ProblemGroup group) => group switch
    {
        ProblemGroup.Broken => Red,
        ProblemGroup.ProbablyBroken => Yellow,
        _ => Gray,
    };

    public void ForgetGame()
    {
        _looking.Cancel();
        (_found, _problems, _leftOut) = (null, [], "");
        Array.Clear(_counts);
        _rows.Clear();
        _where.Clear();
        _what.Clear();
        (_looked, _refilter, _namedFor, _lookedAt) = (false, true, -1, -1);
    }

    private void DrawFilter()
    {
        var style = ImGui.GetStyle();
        float field = Em(16f), width = field + style.ItemInnerSpacing.X + ClearButtonSize;
        ImGui.SameLine();
        float room = ImGui.GetContentRegionAvail().X;
        if (room >= width) ImGui.SetCursorPosX(ImGui.GetCursorPosX() + room - width);
        else ImGui.NewLine();
        ImGui.SetNextItemWidth(field);
        InputHint("##problems_filter", FittingHint("Filter by place, type or problem", "Filter"), ref _filter);
        ImGui.SameLine(0, style.ItemInnerSpacing.X);
        ClearButton("×##clear_problems_filter", "Clear the filter", ref _filter);
    }

    private bool Matches(int i, string filter) =>
        ListFilter.Matches(filter, _where[i], _what[i], GameProblems.Name(_problems[i].Kind));

    private void Open(GameProblem problem)
    {
        if (problem.At is { } at) work.Open(at);
        else if (problem.Switch > 0) work.OpenRecord(DbSections.Switches, problem.Switch);
        else if (problem.Variable > 0) work.OpenRecord(DbSections.Variables, problem.Variable);
        else if (problem.Record is var (section, id)) work.OpenRecord(section, id);
        else work.OpenMap(new MapTarget(problem.Map, -1, -1));
    }
}
