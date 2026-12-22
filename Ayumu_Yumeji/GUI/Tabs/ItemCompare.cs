using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Config;
using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed record Comparison(string Title, Func<ItemMerge?> Read, Game Here, Game There, Game? Origin)
{
    public DeltaItem? Item { get; init; }
    public Func<string, MergeChange?, Action, ItemMerge?>? Decide { get; init; }
    public Func<bool, MergeStep?> Next { get; init; } = _ => null;
    public Func<bool, ItemMerge?>? TakeBack { get; init; }
    public string Key { get; init; } = Title;
    public string Counts { get; init; } = "change";
    public bool Chooses => Item != null;
    public bool Waits => Item is { Waits: true };
    public string Label => !Waits ? Title : $"{Title}, {(Item!.Open > 0 ? $"{Item.Open} to choose" : "not chosen yet")}";
}

internal sealed partial class ItemCompare(Workspace work)
{
    private readonly record struct Row(MergeChange Change, bool Here);

    private IReadOnlyList<Comparison> _all = [];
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
    private readonly HashSet<MergeChange> _warned = [];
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
        _all = all;
        Go(all[at]);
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
        (_of, _selected, _chosen) = (of, null, null);
        Use(merge);
        _version = of.Chooses && merge.Whole == null ? Version.Result : Version.There;
        _fit = true;
        Select(_nextChange != null && merge.Find(_nextChange) is { } change ? change : _rows.Count > 0 ? _rows[0].Change : null);
        (_takeKeys, _nextChange) = (true, null);
    }

    private void Use(ItemMerge merge)
    {
        DropLayers();
        (_merge, _gameVersion, _translationVersion) = (merge, work.GameVersion, work.TranslationVersion);
        (_ourText, _theirText) = (TextOf(_of!.Here), TextOf(_of.There));
        _selected = _selected == null ? null : merge.Find(_selected);
        _marks = _map == null ? [] : [.. merge.Changes.Select(MarkOf)];
        SayRecord();
        Changed();
        MakeRows();
        Show(Listed);

        CommandText TextOf(Game of) => new(of.Database, of.Tree, _of.Here.Database.Encoding, work.Translation);
    }

    public void Close()
    {
        DropLayers();
        (_all, _of, _next, _merge, _chosen, _selected, _ourText, _theirText, _focused) = ([], null, null, null, null, null, null, null, null);
        _rows.Clear();
        _shown.Clear();
        _cells.Clear();
        _talls.Clear();
        _palettes.Release();
        _marks = [];
        _problems = [];
    }

    private void MakeRows()
    {
        _rows.Clear();
        _shown.Clear();
        foreach (var (at, change) in _merge!.Changes.Index())
        {
            if (change != _selected && !Matches(change, View)) continue;
            _shown[change] = at;
            bool both = _map != null && Chooses && change.Conflict;
            if (both) _rows.Add(new Row(change, true));
            _rows.Add(new Row(change, !both && change.Side == MergeSide.Here));
        }
        (_rowsStale, _untidy) = (true, false);
    }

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

    private void Decide(string name, MergeChange? change, Action choose)
    {
        if (_of!.Decide!(name, change, choose) is { } now && now != _merge) _chosen = now;
        else Changed();
    }

    private void Choose(string name, MergeChange? change, Action choose) => Decide(name, change, () =>
    {
        choose();
        _of!.Item!.AlignAction();
    });

    private string WholeAs(MergePick pick) => pick == MergePick.Delta && _of!.Item is { Theirs: not DeltaAction.Merge } item
        ? ContributionsTab.Label(_merge!.Theirs, item, item.Theirs) : Words.Capital(Outcome(null, pick));

    private void ChooseWhole(MergePick pick) => Decide(WholeAs(pick), null, () => _of!.Item!.Pick(pick));

    private void Choose(MergeChange change, MergePick pick) => Choose(Said(change, pick), change, () => _merge!.Choose(change, pick));

    private void Choose(MergeChange change, IReadOnlyCollection<MergePart> parts, MergePick pick, string what) =>
        Choose($"{NameOf(change)}, {what} from {pick switch { MergePick.Here => "this game", MergePick.Delta => _merge!.Theirs, _ => "both" }}", change, () =>
        {
            if (change.ByPart) _merge!.Choose(change, parts, pick);
            else _merge!.Choose(change, pick);
        });

    private string Said(MergeChange change, MergePick pick) => $"{NameOf(change)}, " +
        (pick == MergePick.None ? "not chosen" : change.Conflict || change.Side == MergeSide.Both ? Outcome(change, pick)
         : change.Side == MergeSide.Here ? pick == MergePick.Here ? "keep it" : "go back to how it was" : pick == MergePick.Here ? "leave it out" : "take it");

    private string Outcome(MergeChange? change, MergePick pick) => (pick, change) switch
    {
        (MergePick.Here, MapEventChange { Here: null, Side: MergeSide.Both }) => "leave it removed",
        (MergePick.Here, MapEventChange { Here: null }) => "leave it out",
        (MergePick.Here, _) => "keep this game's",
        (MergePick.Delta, MapEventChange { There: null }) => "remove it",
        (MergePick.Delta, MapEventChange { Here: null }) => $"add {_merge!.Theirs}'s",
        (MergePick.Delta, _) => $"use {_merge!.Theirs}'s",
        (MergePick.Both, MapEventChange { CopyId: var copy }) => $"keep both as separate events, {_merge!.Theirs}'s as {MapEvent.DefaultName(copy)}",
        (MergePick.Both, _) => "keep both",
        _ => CombinedAs.ToLowerInvariant(),
    };

    private const string CombinedAs = "Combine both changes", MixedAs = "Mix both as picked below";

    private MergeStep? Undoable(bool again) => _of!.Next(again) is { About: { } about } step && _all.Any(other => other.Item?.Change == about) ? step : null;

    private string UndoHelp(bool again) => Undoable(again)?.Name ?? (_of!.Next(again) == null ? "" : "This choice was made in the merge list. Go back to the list for it.");

    private void TakeBack(bool again)
    {
        if (Undoable(again) is not { } step) return;
        var merge = _of!.TakeBack!(again);
        if (step.About != _of.Item!.Change) (_next, _nextChange) = (_all.First(other => other.Item?.Change == step.About), step.Change);
        else if (merge != null && merge != _merge) (_chosen, _selected, _reveal) = (merge, step.Change ?? _selected, true);
        else
        {
            Changed();
            if (step.Change != null && _merge!.Find(step.Change) is { } change) Select(change);
        }
    }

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
        var order = _rows.Select(row => row.Change).Distinct().Where(change => change == _selected || Matches(change, View)).ToList();
        int at = _selected == null ? by > 0 ? -1 : 0 : order.IndexOf(_selected);
        var next = order.Count == 0 ? null : order[((at + by) % order.Count + order.Count) % order.Count];
        Select(next != null && Matches(next, View) ? next : null);
        (_takeKeys, _listUsed) = (true, false);
    }

    private Comparison Beside(int by)
    {
        int count = _all.Count, at = Array.IndexOf([.. _all], _of);
        var around = Enumerable.Range(1, count - 1).Select(step => _all[((at + by * step) % count + count) % count]);
        return around.FirstOrDefault(item => item.Waits) ?? around.First();
    }

    public void Draw()
    {
        if (_next is { } next)
        {
            _next = null;
            Go(next);
        }
        if (_chosen is { } chosen)
        {
            _chosen = null;
            Use(chosen);
        }
        var of = _of!;
        if (_gameVersion != work.GameVersion || _translationVersion != work.TranslationVersion)
        {
            Renew(_all);
            if (!IsOpen) return;
        }
        if (_mergeVersion != _merge!.Version) Changed();
        if (!DrawToolbar(of))
        {
            Close();
            return;
        }
        Keys();
        if (_untidy && (!_listUsed || _selected != null && !_shown.ContainsKey(_selected))) Tidy();
        if (_map != null) DrawMap(of);
        else DrawRecord();
        DrawPictures();
    }

    private void DrawBelow(Comparison of, float sides)
    {
        var settings = work.Settings;
        float moved = Splitter("##compare_split", new Vector2(ImGui.GetContentRegionAvail().X, FloatingPane.SplitterWidth), sideBySide: false, wholeLine: true);
        if (moved != 0f) settings.CompareSidesHeight = MathF.Max(LeastBelow, sides - moved);
        ImGui.BeginChild("##compare_sides");
        DrawSides(of, _listed!);
        ImGui.EndChild();
    }

    private static float LeastBelow => Em(9f);
    private static float SplitHeight => FloatingPane.SplitterWidth + ImGui.GetStyle().ItemSpacing.Y * 2f;

    private float Below(float room, float needed)
    {
        var settings = work.Settings;
        if (settings.CompareSidesHeight <= 0f) settings.CompareSidesHeight = room * 0.42f;
        return Math.Clamp(MathF.Max(settings.CompareSidesHeight, room - SplitHeight - needed), LeastBelow, MathF.Max(LeastBelow, room - SplitHeight - MathF.Min(needed, LeastBelow)));
    }

    private static bool Busy => ImGui.GetIO().WantTextInput || ImGui.IsPopupOpen("", ImGuiPopupFlags.AnyPopupId | ImGuiPopupFlags.AnyPopupLevel);

    private void Keys()
    {
        if (Busy) return;
        var io = ImGui.GetIO();
        if ((ImGui.IsKeyPressed(ImGuiKey.F5) ? 1 : ImGui.IsKeyPressed(ImGuiKey.F4) ? -1 : 0) is not 0 and var step)
        {
            if (io.KeyShift) _commands.StepInto(step);
            else Step(step);
        }
        if (_all.Count > 1)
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

    private bool DrawToolbar(Comparison of)
    {
        var row = new OptionRow(ImGui.GetStyle().ItemSpacing.X, lines: true);
        float gap = ImGui.GetStyle().ItemSpacing.X, back = Glyphs.Width("Back", Glyph.Back) + gap, next = gap + ButtonWidth(NextItem);
        float rest = (_map != null ? gap + MapToolsWidth : 0f) + (of.Chooses ? gap + Glyphs.UndoWidth() : 0f);
        float room = ImGui.GetContentRegionAvail().X - back - next - rest, items = room >= Em(12f) ? MathF.Min(room, Em(20f)) : Em(20f);
        row.Place(back + (_all.Count > 1 ? items + next : TextWidth(of.Title)));
        bool leaves = Glyphs.Button("Back", Glyph.Back);
        if (!Busy) leaves |= ImGui.GetIO().KeyAlt && ImGui.IsKeyPressed(ImGuiKey.LeftArrow, false) || ImGui.IsMouseClicked((ImGuiMouseButton)3);
        ImGui.SameLine();
        if (_all.Count > 1) DrawItems(of, items);
        else
        {
            ImGui.AlignTextToFramePadding();
            ColoredText(Theme.Accent, of.Title);
        }
        if (_map != null) DrawMapTools(ref row);
        if (!of.Chooses) return !leaves;
        row.Place(Glyphs.UndoWidth());
        int pressed = Glyphs.UndoButtons(Undoable(again: false) != null, Undoable(again: true) != null, undoes: UndoHelp(again: false), redoes: UndoHelp(again: true));
        if (pressed != 0) TakeBack(again: pressed > 0);
        return !leaves;
    }

    private const string NextItem = "Next";

    private void DrawItems(Comparison of, float width)
    {
        ImGui.SetNextItemWidth(width);
        if (FittedCombo("##items", of.Title))
        {
            for (int i = 0; i < _all.Count; i++)
                if (ComboRow(Id(_all[i].Label, "##", i.ToString()), _all[i] == of)) _next = _all[i];
            ImGui.EndCombo();
        }
        ImGui.SameLine();
        var next = Beside(1);
        if (next.Waits && !of.Waits ? Theme.PrimaryButton(NextItem) : ImGui.Button(NextItem)) _next = next;
        if (HelpHovered()) WrappedTooltip($"Goes to {next.Label}.");
    }

    private string Counted
    {
        get
        {
            int count = _merge!.Changes.Count, open = _map != null ? _of!.Item?.Open ?? 0 : 0;
            string counted = (_shown.Count < count ? $"{_shown.Count} of " : "") + Words.Counted(count, _of!.Counts);
            return open > 0 ? $"{counted}, {open} to choose" : counted;
        }
    }

    private static float ArrowsWidth => ImGui.GetFrameHeight() * 2f + ImGui.GetStyle().ItemInnerSpacing.X;

    private void DrawArrows()
    {
        float square = ImGui.GetFrameHeight();
        ImGui.BeginDisabled(_rows.Count == 0);
        if (Glyphs.Square("<##previous_change", Glyph.Back, "Previous change. F4", square)) Step(-1);
        ImGui.SameLine(0, ImGui.GetStyle().ItemInnerSpacing.X);
        if (Glyphs.Square(">##next_change", Glyph.Forward, "Next change. F5", square)) Step(1);
        ImGui.EndDisabled();
    }

    private void DrawFilter(float width)
    {
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("Show");
        ImGui.SameLine();
        if (Pick("##view", ref work.Settings.CompareView, _viewNames, _views, width)) Filter();
        if (HelpHovered()) WrappedTooltip($"What the list {(_map != null ? "and the map show" : "shows")}. The selected change stays until you go to another one.");
    }

    private void DrawBulk(bool accept, float width)
    {
        var (standing, changes) = accept ? _accepts : _rejects;
        string label = BulkLabel(accept, standing, changes.Count);
        ImGui.BeginDisabled(changes.Count == 0);
        if (ImGui.Button(Id(label, accept ? "###accept" : "###reject"), new Vector2(width, 0f))) Choose(label, null, () => _merge!.ChooseAll(changes, accept));
        ImGui.EndDisabled();
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled)) WrappedTooltip(BulkHelp(accept, standing));
    }

    private static float BulkWidth => ButtonWidth(BulkLabel(accept: true, MergeStanding.LeftBefore, 99));

    private static string BulkLabel(bool accept, MergeStanding standing, int count) => (accept ? "Accept " : "Reject ") + standing switch
    {
        MergeStanding.Open => Words.Counted(count, "remaining change"),
        MergeStanding.Rejected => Words.Counted(count, "rejected change"),
        MergeStanding.LeftBefore => Words.Counted(count, "change") + " left out before",
        MergeStanding.Accepted => Words.Counted(count, "accepted change"),
        MergeStanding.Combined => Words.Counted(count, "combined change"),
        _ => "all",
    };

    private string BulkHelp(bool accept, MergeStanding standing) => standing switch
    {
        MergeStanding.Open => $"Uses {(accept ? _merge!.Theirs : "this game")}'s version of everything in the list that is still to choose. What you have chosen stays.",
        MergeStanding.Rejected => "Nothing in the list is left to choose, so this takes the changes you rejected. What you combined stays.",
        MergeStanding.LeftBefore => "Takes the changes in the list that you left out when you merged before.",
        MergeStanding.Accepted => "Nothing in the list is left to choose, so this leaves out the accepted changes. What you combined stays.",
        MergeStanding.Combined => "Keeps only this game's version where you combined both changes or kept both.",
        _ => accept ? "There is nothing in the list to accept." : "There is nothing in the list to reject.",
    };

    private void Filter()
    {
        CountBulk();
        if (_selected != null && !Matches(_selected, View)) _selected = null;
        MakeRows();
        if (_selected == null) Select(_rows.Count > 0 ? _rows[0].Change : null);
    }

    private void DrawNotes()
    {
        if (Chooses && !_merge!.Known)
            Note(Yellow, $"The original {(_map != null ? "map" : "record")} isn't known, so it can't be told which side changed what. Choose a version for each difference.");
        if (_rows.Count == 0) Note(Gray, View == "open" ? "Nothing is left to choose." : "There are none.");
    }

    private static float Wrapped(string text, float width) => ImGui.CalcTextSize(text, false, width).Y;

    private static Vector2 ProblemPad => new(ImGui.GetStyle().CellPadding.X, MathF.Ceiling(ImGui.GetStyle().ItemSpacing.Y * 0.5f) + 1f);

    private float ProblemsHeight(Vector2 room)
    {
        if (_problems.Count == 0) return 0f;
        Vector2 pad = ProblemPad;
        return MathF.Min(_problems.Sum(entry => Wrapped(entry.Problem.Text, room.X - pad.X * 2f) + ImGui.GetStyle().ItemSpacing.Y) + pad.Y * 2f, room.Y * 0.35f);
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
            if (ImGui.Selectable(Id("##problem", i.ToString()), false, ImGuiSelectableFlags.None, new Vector2(0f, Wrapped(problem.Text, ImGui.GetContentRegionAvail().X))))
            {
                if (change != null) Select(change);
                else if (ResultMap.Events.TryGetValue(problem.Events[0], out var ev)) LookAt(ev);
                if (problem.Slot is { } slot && _slots.ToList().IndexOf(slot) is >= 0 and var page) ShowPage(page);
            }
            ImGui.SetCursorPos(at);
            Note(Yellow, problem.Text);
        }
        ImGui.EndChild();
    }

    private static void Note(Vector4 color, string text)
    {
        ImGui.PushTextWrapPos(0f);
        ColoredText(color, text);
        ImGui.PopTextWrapPos();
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
            _reveal = false;
            GridCursor.ScrollTo(ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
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
        "At" => (a, b) => (a.Change.Square ?? (-1, -1)).CompareTo(b.Change.Square ?? (-1, -1)),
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
