using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Config;
using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class ItemCompare(Workspace work)
{
    private readonly record struct Row(MergeChange Change, bool Here);

    private Comparison[] _all = [];
    private Comparison? _of, _next;
    private ItemMerge? _merge, _chosen;
    private MergeChange? _nextChange;
    private (MergeStanding Standing, IReadOnlyList<MergeChange> Changes) _accepts, _rejects;
    private int _gameVersion, _mergeVersion, _translationVersion;
    private MergeChange? _selected;
    private readonly List<Row> _rows = [];
    private readonly Dictionary<MergeChange, int> _shown = [];
    private string[] _views = [], _viewNames = [];
    private bool _rowsStale, _reveal, _takeKeys, _untidy, _listUsed;
    private float _scrolled;
    private float? _scrollTo;
    private Row? _focused;
    private IReadOnlyList<(MergeProblem Problem, MergeChange? Change)> _problems = [];
    private readonly HashSet<MergeChange> _warned = [], _passed = [];
    private CommandText? _ourText, _theirText;

    public bool IsOpen => _of != null;

    private MapMerge? _map => _merge as MapMerge;
    private RecordMerge? _record => _merge as RecordMerge;

    private bool Chooses => _of!.Chooses && _merge!.Whole == null;
    private bool Filters => Chooses && (_map != null || _merge!.Changes.Count > 1);

    private string Ours => Words.Capital(_merge!.Ours) + "'s";
    private string Theirs => Words.Capital(_merge!.Theirs) + "'s";
    private string By(bool here) => Words.Capital(here ? _merge!.Ours : _merge!.Theirs["the ".Length..]);

    public void Open(IReadOnlyList<Comparison> all, int at)
    {
        Close();
        _all = [.. all];
        Go(_all[at]);
    }

    public void Renew(IReadOnlyList<Comparison> all)
    {
        if (all.FirstOrDefault(other => other.Key == _of!.Key) is not { } of || of.Read() is not { } merge)
        {
            Close();
            return;
        }
        var order = new Dictionary<string, int>();
        foreach (var (at, old) in _all.Index()) order[old.Key] = at;
        (_all, _of) = ([.. all.OrderBy(other => order.GetValueOrDefault(other.Key, int.MaxValue))], of);
        Use(merge);
    }

    private void Go(Comparison of)
    {
        if (of.Read() is not { } merge)
        {
            work.Log.LogError($"Could not read {of.Title} to compare it.");
            return;
        }
        (_of, _selected, _chosen, _listed) = (of, null, null, null);
        Use(merge);
        _version = of.Chooses && merge.Whole == null ? Version.Result : Version.There;
        _fit = true;
        Select(_nextChange != null && merge.Find(_nextChange) is { } change ? change : _rows.Count > 0 ? _rows[0].Change : null);
        (_takeKeys, _nextChange) = (true, null);
    }

    private void Use(ItemMerge merge)
    {
        DropLayers();
        var (listed, page, place) = (_listed, _page, _commands.At);
        (_merge, _gameVersion, _translationVersion) = (merge, work.GameVersion, work.TranslationVersion);
        (_ourText, _theirText) = (TextOf(_of!.Here), TextOf(_of.There));
        _selected = _selected == null ? null : merge.Find(_selected);
        _marks = _map == null ? [] : [.. merge.Changes.Select(MarkOf)];
        SayRecord();
        Changed();
        MakeRows();
        Show(Listed);
        if (listed != null && merge.Find(listed) == _listed)
        {
            if (page < _slots.Count) ShowPage(page);
            _commands.Go(place);
        }

        CommandText TextOf(Game of) => new(of.Database, of.Tree, _of.Here.Database.Encoding, work.Translation);
    }

    public void Close()
    {
        DropLayers();
        (_all, _of, _next, _nextChange, _merge, _chosen, _selected, _ourText, _theirText, _focused) = ([], null, null, null, null, null, null, null, null, null);
        (_accepts, _rejects) = (default, default);
        (_listed, _slots, _herePage, _therePage, _commands) = (null, [], null, null, new());
        _facts.Clear();
        _rows.Clear();
        _shown.Clear();
        _warned.Clear();
        _passed.Clear();
        _cells.Clear();
        _talls.Clear();
        _palettes.Release();
        _marks = [];
        _problems = [];
        DrawAgain();
    }

    private void MakeRows()
    {
        _rows.Clear();
        _shown.Clear();
        foreach (var (at, change) in _merge!.Changes.Index())
        {
            if (change != _selected && !Matches(change, View)) continue;
            _shown[change] = at;
            bool both = HasTwoRows(change);
            if (both) _rows.Add(new Row(change, true));
            _rows.Add(new Row(change, !both && change.Side == MergeSide.Here));
        }
        (_rowsStale, _untidy) = (true, false);
    }

    private bool HasTwoRows(MergeChange change) => _map != null && Chooses && change.Conflict;

    private void Tidy()
    {
        float? was = Above(_rows);
        MakeRows();
        if (was - Above(Sorted(SortedAs, _rows.Count, column => RowOrder(column) is { } order ? (a, b) => order(_rows[a], _rows[b]) : null).ConvertAll(at => _rows[at])) is { } moved)
            _scrollTo = MathF.Max(0f, _scrolled - moved);

        float? Above(List<Row> rows) => rows.FindIndex(row => row.Change == _selected) is >= 0 and var at ? rows.Take(at).Sum(RowHeight) : null;
    }

    private float RowHeight(Row row) => (row.Change is RecordChange change ? Tall(change) : ImGui.GetFrameHeight()) + ImGui.GetStyle().CellPadding.Y * 2f;

    private void Changed()
    {
        _mergeVersion = _merge!.Version;
        RefreshResult();
        var numbered = _merge.Changes.OfType<MapEventChange>().SelectMany(ev => new[] { ev.Id, ev.CopyId }, (ev, id) => (Id: id, Change: ev))
                             .ToLookup(entry => entry.Id, entry => entry.Change);
        _warned.Clear();
        _problems = !Chooses ? [] : [.. _merge.Problems.Select(problem => (problem, Concerned(problem)))];
        var both = _merge.Changes.OfType<RecordChange>().Where(_ => Chooses).Select(BothLabel).OfType<string>().ToHashSet();
        _widestBoth = both.Count == 0 ? "" : both.SetEquals([KeepBoth]) ? KeepBoth : MixedAs;
        _views = Chooses && _merge.Known ? AppSettings.CompareViews : [.. AppSettings.CompareViews.Where(view => view is not ("incoming" or "own"))];
        _viewNames = [.. _views.Select(view => $"{NameOfView(view)} ({_merge.Changes.Count(change => Matches(change, view))})")];
        _untidy |= Filtered;
        CountBulk();

        MergeChange? Concerned(MergeProblem problem)
        {
            MergeChange[] changes = problem.Change is { } change ? [change] : [.. problem.Events.SelectMany(id => numbered[id])];
            _warned.UnionWith(changes);
            return changes.FirstOrDefault();
        }
    }

    private string View => Filters && _views.Contains(work.Settings.CompareView) ? work.Settings.CompareView : AppSettings.CompareViews[0];
    private bool Filtered => View != AppSettings.CompareViews[0];
    private IEnumerable<MergeChange> Matching => _merge!.Changes.Where(change => Matches(change, View));
    private void CountBulk() => (_accepts, _rejects) = (ItemMerge.Next(Matching, accept: true), ItemMerge.Next(Matching, accept: false));

    private bool Matches(MergeChange change, string view) => view switch
    {
        "open" => change.Open,
        "incoming" => change.Side != MergeSide.Here,
        "own" => change.Side is MergeSide.Here or MergeSide.Both,
        "left_out" => change.LeftBefore || change.AsksAgain,
        "warnings" => _warned.Contains(change),
        "accepted" => change.Side != MergeSide.Here && change.Pick is not (MergePick.None or MergePick.Here),
        _ => true,
    };

    private string NameOfView(string view) => view switch
    {
        "open" => "Still to choose",
        "incoming" => $"{Theirs} changes",
        "own" => $"{Ours} changes",
        "left_out" => "Left out before",
        "warnings" => "With warnings",
        "accepted" => "Accepted changes",
        _ => "All changes",
    };

    private void Select(MergeChange? change, bool look = true)
    {
        _untidy |= Filtered && change != _selected;
        bool other = change != _selected;
        _selected = change;
        _reveal = true;
        if (_map == null) return;
        if (other || _listed != change) Show(change);
        if (look && change != null) _look = MarkFor(change).Bounds;
    }

    private void Step(int by)
    {
        if (_rows.Count == 0) return;
        var (previous, next) = Neighbors();
        Select((by < 0 ? previous : next) ?? _selected);
        (_takeKeys, _listUsed) = (true, false);
    }

    private (MergeChange? Previous, MergeChange? Next) Neighbors()
    {
        _passed.Clear();
        MergeChange? previous = null, next = null;
        bool after = _selected == null;
        foreach (var (change, _) in _rows)
        {
            if (!_passed.Add(change)) continue;
            after |= change == _selected;
            if (change == _selected || !Matches(change, View)) continue;
            if (after) next ??= change;
            if (!after || _selected == null) previous = change;
        }
        return (previous, next);
    }

    private Comparison? Beside(int by) => Array.IndexOf(_all, _of) + by is var at && at >= 0 && at < _all.Length ? _all[at] : null;

    public bool Draw()
    {
        if (_next is { } next)
        {
            _next = null;
            Go(next);
        }
        if (_chosen is { } chosen)
        {
            _chosen = null;
            if (_nextChange != null) (_selected, _nextChange, _reveal) = (_nextChange, null, true);
            Use(chosen);
        }
        var of = _of!;
        if (_gameVersion != work.GameVersion || _translationVersion != work.TranslationVersion)
        {
            Renew(_all);
            if (!IsOpen) return false;
        }
        if (_mergeVersion != _merge!.Version) Changed();
        if (!DrawToolbar(of))
        {
            Close();
            return true;
        }
        Keys();
        if (_untidy && (!_listUsed || _selected != null && !_shown.ContainsKey(_selected))) Tidy();
        if (_map != null) DrawMap(of);
        else DrawRecord();
        DrawPictures();
        return true;
    }

    private void DrawBelow(Comparison of, PaneSize sides)
    {
        float moved = Splitter("##compare_split", new Vector2(ImGui.GetContentRegionAvail().X, FloatingPane.SplitterWidth), sideBySide: false, wholeLine: true);
        if (moved != 0f) work.Settings.CompareSidesHeight = sides.Moved(-moved);
        ImGui.BeginChild("##compare_sides");
        DrawSides(of, _listed!);
        ImGui.EndChild();
    }

    private static float LeastBelow => Em(9f);
    private static float SplitHeight => FloatingPane.SplitterWidth + ImGui.GetStyle().ItemSpacing.Y * 2f;

    private PaneSize Below(float room, float needed)
    {
        var settings = work.Settings;
        if (settings.CompareSidesHeight <= 0f) settings.CompareSidesHeight = room * 0.42f;
        float free = room - SplitHeight;
        return PaneSize.Of(settings.CompareSidesHeight, MathF.Max(LeastBelow, free - needed), free - MathF.Min(needed, LeastBelow));
    }

    private static bool Busy => ImGui.GetIO().WantTextInput || UI.AnyPopup;

    private void Keys()
    {
        if (Busy) return;
        var io = ImGui.GetIO();
        if ((ImGui.IsKeyPressed(ImGuiKey.F5) ? 1 : ImGui.IsKeyPressed(ImGuiKey.F4) ? -1 : 0) is not 0 and var step)
        {
            if (io.KeyShift) _commands.StepInto(step);
            else Step(step);
        }
        if (_all.Length > 1)
            foreach (var (key, by) in (ReadOnlySpan<(ImGuiKey, int)>)[(ImGuiKey.PageDown, 1), (ImGuiKey.PageUp, -1)])
                if (ImGuiP.IsKeyChordPressed((int)(ImGuiKey.ModCtrl | ImGuiKey.ModShift | key), ImGuiInputFlags.Repeat))
                {
                    ImGuiP.NavMoveRequestCancel();
                    _next = Beside(by);
                }
        if (!io.KeyCtrl) return;
        if (UndoPressed() is not 0 and var way) TakeBack(again: way > 0);
        else if (_map != null) ZoomKeys(_lens, ref _fit);
    }

    private void DrawNotes()
    {
        if (Chooses && !_merge!.Known)
            WrappedText(Yellow, $"The original {(_map != null ? "map" : "record")} isn't known, so it can't be told which side changed what. Choose a version for each difference.");
        if (_rows.Count == 0) WrappedText(Gray, View == "open" ? "Nothing is left to choose." : "There are none.");
    }

    private static Vector2 ProblemPad => new(ImGui.GetStyle().CellPadding.X, MathF.Ceiling(ImGui.GetStyle().ItemSpacing.Y * 0.5f) + 1f);

    private float ProblemsHeight(Vector2 room)
    {
        if (_problems.Count == 0) return 0f;
        Vector2 pad = ProblemPad;
        return MathF.Min(_problems.Sum(entry => WrappedHeight(entry.Problem.Text, room.X - pad.X * 2f) + ImGui.GetStyle().ItemSpacing.Y) + pad.Y * 2f, room.Y * 0.35f);
    }

    private void DrawProblems(float height)
    {
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, ProblemPad);
        ImGui.BeginChild("##compare_problems", new Vector2(0f, height), ImGuiChildFlags.NavFlattened | ImGuiChildFlags.AlwaysUseWindowPadding);
        ImGui.PopStyleVar();
        for (int i = 0; i < _problems.Count; i++)
        {
            var (problem, change) = _problems[i];
            Vector2 at = ImGui.GetCursorPos();
            if (ImGui.Selectable(Id("##problem", i.ToString()), false, ImGuiSelectableFlags.None, new Vector2(0f, WrappedHeight(problem.Text, ImGui.GetContentRegionAvail().X))))
            {
                if (change != null) Select(change);
                else if (ResultMap.Events.TryGetValue(problem.Events[0], out var ev)) LookAt(ev);
                if (problem.Slot is { } slot && _slots.ToList().IndexOf(slot) is >= 0 and var page) ShowPage(page);
            }
            ImGui.SetCursorPos(at);
            WrappedText(Yellow, problem.Text);
        }
        ImGui.EndChild();
    }

    private bool SelectableRow(Row row, bool framed, float tall = 0f)
    {
        bool selected = row.Change == _selected;
        bool pressed = RowSelectable("##change", selected, framed, overlap: true, tall), focused = ImGui.IsItemFocused();
        _twice |= RowDoubleClicked() || EnterOnItem();
        if (_takeKeys && selected)
        {
            (_takeKeys, _focused) = (false, row);
            ImGui.SetWindowFocus();
            ImGuiP.FocusItem();
        }
        else if (focused && _focused != row)
        {
            _focused = row;
            pressed |= ImGui.GetCurrentContext().NavCursorVisible;
        }
        bool space = Chooses && focused && ImGui.IsKeyPressed(ImGuiKey.Space, false);
        if (pressed && !space) Select(row.Change);
        if (_reveal && selected)
        {
            _reveal = _untidy && !_listUsed;
            float below = row.Here && HasTwoRows(row.Change) ? RowHeight(row) : 0f;
            GridCursor.ScrollTo(ImGui.GetItemRectMin(), ImGui.GetItemRectMax() + new Vector2(0f, below));
        }
        ImGui.SameLine(0, 0);
        return space;
    }

    private bool ListUsed()
    {
        _scrolled = ImGui.GetScrollY();
        return ImGui.IsAnyItemActive() || ImGui.IsWindowHovered(ImGuiHoveredFlags.AllowWhenBlockedByActiveItem) && !ImGui.GetCurrentContext().NavCursorVisible;
    }

    private string SortedAs => _map != null ? "map_changes" : "record_changes";

    private Comparison<Row>? RowOrder(string column) => column switch
    {
        "Name" => (a, b) => Natural.Compare(NameOf(a), NameOf(b)),
        "Change" => (a, b) => Natural.Compare(WhatOf(a), WhatOf(b)),
        "At" => (a, b) => (SquareOf(a) ?? (-1, -1)).CompareTo(SquareOf(b) ?? (-1, -1)),
        "By" when _map != null => (a, b) => b.Here.CompareTo(a.Here),
        _ when _record != null => RecordOrder(column),
        _ => null,
    };

    private string NameOf(Row row) => row is { Here: false, Change: MapEventChange { Pick: MergePick.Both } ev } && ResultMap.Events.TryGetValue(ev.CopyId, out var copy)
        ? MapsTab.EventLabel(copy.Id, work.Term(copy.Name)) : NameOf(row.Change, row.Here);

    private string NameOf(MergeChange change) => NameOf(change, change.Side == MergeSide.Here);

    private string NameOf(MergeChange change, bool here) => change switch
    {
        MapEventChange ev => MapsTab.EventLabel(ev.Side == MergeSide.Here || _map!.Whole == null ? ev.Id : ev.DeltaId, work.Term(((here ? ev.Here : ev.There) ?? ev.There ?? ev.Here)!.Name)),
        MapTileChange tiles => $"Tiles, {Words.Counted(tiles.Squares.Count, "square")}",
        MapSettingChange { Field: var field } => MapText.Name(field),
        _ => _cells.TryGetValue(change, out var cells) ? cells.Name.Text : "",
    };
}
