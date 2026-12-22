using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class ContributionsTab
{
    internal sealed record Mode(bool On, string Delta);

    private Mode _mode = new(false, "");
    private string _modeText = "", _modeProblem = "";
    private Game? _modeFor;
    private readonly Background<DeltaMetadata> _describing = new();
    private DeltaMetadata? _described, _ownFor;
    private (DeltaMetadata? Of, string? Text) _outside;
    private (DeltaMetadata? Of, float Widest) _ownNames;
    private readonly List<int> _own = [], _mergeRows = [];
    private (DeltaMerge? Merge, int Version) _mergeRowsFor;
    private float _widestName;
    private readonly List<DeltaItem> _mergeOrder = [];
    private DeltaItem? _lastPicked;
    private bool _actionsChanged;
    private Game? _describedFor;
    private (int Count, long Size, DateTime Newest) _stamp;
    private long _polled;

    private string _incoming = "", _base = "", _planProblem = "";
    private DeltaMerge? _merge;
    private (Game? Game, string Delta, string? Base) _asked;
    private sealed record Listing(DeltaFiles Files, DeltaMerge Merge);
    private readonly Background<Listing> _listing = new();
    private DeltaFiles? _files;
    private bool _awaitsIndex;
    private bool _showMerge;
    private sealed record Merged(Listing Listing, bool Done);
    private readonly Background<Merged> _merging = new();
    private bool _openMerging;
    private const int QuietMergeMs = 200;
    private const string MergingPopup = "Merge###merging";

    internal static string? DeltaOf(GameData data) =>
        Load(data.ContributionMode, SettingsJson.Default.Mode) is { On: true, Delta.Length: > 0 } mode ? mode.Delta : null;

    private static T? Load<T>(string path, JsonTypeInfo<T> type) where T : class
    {
        try { return File.Exists(path) ? JsonSerializer.Deserialize(File.ReadAllText(path), type) : null; }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }

    private bool Store<T>(string path, T value, JsonTypeInfo<T> type, string what)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(value, type));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            work.Log.LogError($"Could not save {what}: {ex.Message}");
            return false;
        }
    }

    private static string? Parent(Game game) => Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(game.Folder));

    private void Switch(Game game, Mode next)
    {
        _modeProblem = next.Delta.Length > 0 && DeltaFolder.Overlaps(next.Delta, game.Folder) ? $"The {Words.Delta} folder has to be outside the game folder."
            : next.Delta.Length > 0 && Directory.Exists(next.Delta) && !DeltaFolder.Fits(next.Delta) ? $"That folder has other files in it. Pick an empty folder or a {Words.Delta} folder."
            : "";
        if (_modeProblem.Length > 0) return;
        if (next.On && !Directory.Exists(next.Delta))
            try { Directory.CreateDirectory(next.Delta); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                _modeProblem = $"Could not make the folder: {ex.Message}";
                return;
            }
        string? delta = next.On ? next.Delta : null;
        if (delta == null ? game.Delta == null : game.Delta != null && DeltaFolder.SameFolder(delta, game.Delta))
        {
            if (Store(work.Data.ContributionMode, next, SettingsJson.Default.Mode, "the collaboration mode")) _mode = next;
            return;
        }
        work.Guard(() =>
        {
            if (Store(work.Data.ContributionMode, next, SettingsJson.Default.Mode, "the collaboration mode")) work.OpenGame(game.Folder, work.ReadOnly);
        });
    }

    private void DrawMode(Game game, float width)
    {
        if (!ReferenceEquals(_modeFor, game))
        {
            _mode = Load(work.Data.ContributionMode, SettingsJson.Default.Mode) ?? new(false, "");
            (_modeFor, _modeText, _modeProblem) = (game, _mode.Delta, "");
        }
        BeginCard("##contribution_mode", width, "Collaboration mode");
        var style = ImGui.GetStyle();
        FormLabel(FolderLabel, LabelColumn);
        ImGui.SetNextItemWidth(-(Glyphs.Width("Browse...", Glyph.Browse) + OptionRow.ControlWidth("On", null) + style.ItemSpacing.X * 2f));
        InputHint("##delta", "Folder for your changes", ref _modeText, 1024);
        bool entered = EnterPressed();
        ImGui.SameLine();
        if (Glyphs.Button("Browse...##delta", Glyph.Browse) && NativeDialogs.PickFolder(_modeText.Length > 0 ? _modeText : Parent(game), out string picked))
            (_modeText, entered) = (picked, true);
        string folder = _modeText.Trim();
        if (entered && folder.Length > 0) Switch(game, _mode with { Delta = folder });
        ImGui.SameLine();
        bool on = game.Delta != null;
        ImGui.BeginDisabled(folder.Length == 0 && !on);
        if (ImGui.Checkbox("On", ref on)) Switch(game, new Mode(on, folder));
        ImGui.EndDisabled();
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled)) WrappedTooltip($"Saves your changes to the {Words.Delta} folder and leaves the game folder as it is.");
        if (_modeProblem.Length > 0) ColoredText(Yellow, _modeProblem);
        if (game.Delta != null) DrawOwn(game);
        EndCard();
    }

    private void DrawOwn(Game game)
    {
        if (_described is not { Changes.Count: > 0 } meta) return;
        ImGui.Spacing();
        if (!ReferenceEquals(_outside.Of, meta)) _outside = (meta, work.Data.OwnRange()?.Outside(meta.Changes));
        if (_outside.Text is { } outside)
        {
            ImGui.PushTextWrapPos(0f);
            ColoredText(Yellow, $"You write outside your range: {outside}.");
            ImGui.PopTextWrapPos();
        }
        if (!ReferenceEquals(_ownNames.Of, meta)) _ownNames = (meta, WidestName(meta.Changes));
        bool framed = meta.Changes.Any(change => change.Compares);
        if (!ImGui.BeginTable(Id("##own ", _ownNames.Widest.ToString("0")), 4, Grid | ImGuiTableFlags.ScrollY, new Vector2(0f, Rows(meta.Changes.Count, framed ? ImGui.GetFrameHeight() : ImGui.GetTextLineHeight())))) return;
        bool fresh = !ReferenceEquals(_ownFor, meta);
        if (fresh)
        {
            _ownFor = meta;
            _own.Clear();
            for (int i = 0; i < meta.Changes.Count; i++) _own.Add(i);
        }
        ImGui.TableSetupScrollFreeze(0, 1);
        ChangeColumns(_ownNames.Widest);
        ControlColumn("Change", Em(10f), stretch: true);
        ControlColumn("##compare", CompareWidth);
        HeadersRow("delta_changes", _own, fresh, column => DeltaOrder(column, meta.Changes.Count, i => meta.Changes[i], i => Described(meta.Changes[i])));
        DeltaChange? compared = null;
        var clipper = ImGui.ImGuiListClipper();
        clipper.Begin(_own.Count);
        while (clipper.Step())
            for (int row = clipper.DisplayStart; row < clipper.DisplayEnd; row++)
            {
                var change = meta.Changes[_own[row]];
                ImGui.PushID(_own[row]);
                ImGui.TableNextRow();
                Texts(framed, change.Type, Shown(change), Described(change));
                ImGui.TableNextColumn();
                if (change.Compares && CompareButton()) compared = change;
                ImGui.PopID();
            }
        clipper.End();
        clipper.Destroy();
        EndGrid();
        if (compared != null) CompareOwn(game, meta, compared);
    }

    private static void Texts(bool framed, params ReadOnlySpan<string> texts)
    {
        foreach (string text in texts)
        {
            ImGui.TableNextColumn();
            if (framed) ImGui.AlignTextToFramePadding();
            TextFitted(text);
        }
    }

    private void CompareOwn(Game game, DeltaMetadata meta, DeltaChange? picked)
    {
        Game under, over;
        try { (under, over) = Halves(game.Folder, game.CodePage, game.Delta!); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            work.Log.LogError($"Could not read the {Words.Delta} to compare it: {ex.Message}");
            _compare.Close();
            return;
        }
        var changes = (picked == null ? meta.Changes : _own.Select(i => meta.Changes[i])).Where(change => change.Compares).ToList();
        List<Comparison> all = [.. changes.Select(change => new Comparison(Titled(change), () => Read(() => DeltaFolder.Between(under, over, change)), under, over, null) { Key = $"{change.Part} {change.Id}" })];
        if (picked == null) _compare.Renew(all);
        else Open(game, all, changes.IndexOf(picked));
        _comparedOwn = meta;
    }

    private static (Game Under, Game Over) Halves(string folder, int page, string delta) => (Game.Open(folder, page, readOnly: true), Game.Open(folder, page, readOnly: true, [delta]));

    private string Titled(DeltaChange change) => $"{change.Type} {Shown(change)}".TrimEnd();

    private float WidestName(IEnumerable<DeltaChange> changes) => changes.Select(change => TextWidth(Shown(change))).DefaultIfEmpty().Max();

    private static void ChangeColumns(float name)
    {
        TextColumn("Type", TextWidth("Battler Animation"), least: Em(4f));
        TextColumn("Name", MathF.Min(name, Em(18f)), least: Em(9f));
    }

    private string Shown(DeltaChange change) =>
        change.Part is DeltaChange.MapPart or DeltaChange.TreePart && change.Name.Length > 0 ? change.Label.Replace(change.Name, work.MapName(change.Name)) : change.Label;

    private Comparison<int>? DeltaOrder(string column, int count, Func<int, DeltaChange> change, Func<int, string> described) => column switch
    {
        "Type" => ByText(count, i => change(i).Type),
        "Name" => ByText(count, i => Shown(change(i))),
        "Change" => ByText(count, described),
        _ => null,
    };

    private static string Described(DeltaItem item) =>
        item.LeftOut > 0 ? $"{Words.Counted(item.LeftOut, "change")} left out before" : Described(item.Change with { Detail = item.Detail });

    private static string Described(DeltaChange change) => change switch
    {
        { Detail: DeltaFolder.UsedWithoutName } => "Used without a name",
        { Detail: DeltaFolder.Named } => "Named",
        { Kind: DeltaKind.Added } => "Added",
        { Kind: DeltaKind.Removed } => "Removed",
        { Part: DeltaChange.MapPart, Detail.Length: > 0 } => Words.Capital(change.Detail),
        _ => change.Detail.Length > 0 ? "Changed: " + change.Detail : "Changed",
    };

    public void Frame()
    {
        if (_merging.TryTake(out var merged, out var error)) Finish(merged, error);
        if (_merging.Running || work.Game is not { Delta: { } delta } game) return;
        if (_describing.TryTake(out var described, out var failed))
        {
            if (failed != null) work.Log.LogError($"Could not read the {Words.Delta} folder: " + failed.Message);
            else if (described != null && ReferenceEquals(_describedFor, game))
            {
                _described = described;
                if (!game.ReadOnly)
                    try { DeltaFolder.Write(delta, described); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { work.Log.LogWarning($"Could not save {DeltaFolder.MetadataFile}: {ex.Message}"); }
            }
        }
        long now = Environment.TickCount64;
        if (now - _polled < 2000) return;
        _polled = now;
        (int, long, DateTime) stamp;
        try
        {
            var files = DeltaFolder.Files(delta).Select(f => new FileInfo(OnDisk.Place(delta, f))).ToList();
            stamp = (files.Count, files.Sum(f => f.Length), files.Count == 0 ? default : files.Max(f => f.LastWriteTimeUtc));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return; }
        bool fresh = !ReferenceEquals(_describedFor, game);
        if (stamp == _stamp && !fresh) return;
        (_stamp, _describedFor) = (stamp, game);
        if (fresh) _described = null;
        (string folder, int page) = (game.Folder, game.CodePage);
        string? contributor = work.Data.Contributor is { Length: > 0 } name ? name : null;
        _describing.Start((cancel, _) =>
        {
            var (under, over) = Halves(folder, page, delta);
            return DeltaFolder.Describe(under, over, contributor, cancel);
        });
    }

    private static Dictionary<string, Dictionary<string, Placed>> History(GameData data) =>
        Load(data.BroughtIn, SettingsJson.Default.DictionaryStringDictionaryStringPlaced) ?? [];

    private void Plan(Game game)
    {
        var asked = (Game: game, Delta: _incoming.Trim(), Base: _base.Trim() is { Length: > 0 } from ? from : null);
        if (asked != _asked) _merge = null;
        if ((asked.Delta, asked.Base) != (_asked.Delta, _asked.Base)) _files = null;
        (_asked, _planProblem, _awaitsIndex) = (asked, "", asked.Delta.Length > 0 && work.IndexBuilding);
        _listing.Cancel();
        if (asked.Delta.Length == 0 || _awaitsIndex) return;
        var (before, shown, plan) = (_files, _merge, Planner());
        _merge = null;
        _listing.Start((cancel, _) =>
        {
            var own = Game.Open(game.Folder, game.CodePage, readOnly: true, game.Deltas);
            var files = DeltaFiles.Read(own, asked.Delta, asked.Base, before, cancel);
            var merge = plan(own, files);
            if (shown != null) merge.Follow(shown);
            return new Listing(files, merge);
        });
    }

    private static string Why(Exception failed) => (failed is AggregateException { InnerException: { } inner } ? inner : failed).Message;

    private Func<Game, DeltaFiles, DeltaMerge> Planner()
    {
        var (asked, index, history, ranges, kept, renames, page) =
            (_asked, work.Index, History(work.Data), work.Data.ReadRanges(), work.Data.BroughtInMaps, work.Settings.NamesFollowNumbers, work.Settings.CodePage);
        return (game, files) => DeltaMerge.Plan(game, asked.Delta, asked.Base, index, history, ranges, kept, renames, files, page);
    }

    private Comparison Compared(Game game, DeltaMerge merge, DeltaItem item) =>
        new(Titled(item.Change), () => merge.Compare(item), game, merge.Delta, merge.Base)
        {
            Item = item,
            Decide = (name, change, choose) =>
            {
                Decide(merge, new MergeStep($"{Shown(item.Change)}: {name}", item.Change, change), item, choose);
                return item.Merge;
            },
            Next = merge.Next,
            TakeBack = again =>
            {
                TakeBack(merge, again);
                merge.Refresh(item);
                return item.Merge;
            },
        };

    private void Pick(DeltaMerge merge, DeltaItem item, DeltaAction action) =>
        Decide(merge, new MergeStep($"{Shown(item.Change)}: {Label(merge.Theirs, item, action)}"), item, () =>
        {
            item.Pick(action);
            if (action == DeltaAction.Merge && item.Merge == null) merge.Compare(item);
        });

    private void Decide(DeltaMerge merge, MergeStep step, DeltaItem? item, Action choose)
    {
        merge.Decide(step, work.Settings.UndoSteps, choose);
        if (item != null) merge.Refresh(item);
        (_actionsChanged, _lastPicked) = (true, item);
    }

    private void TakeBack(DeltaMerge merge, bool again)
    {
        if (merge.TakeBack(again) is not { } step) return;
        (_actionsChanged, _lastPicked) = (true, null);
        work.Log.Log($"{(again ? "Redid" : "Undid")} the choice \"{step.Name}\".");
    }

    private void OrderRows(DeltaMerge merge)
    {
        var at = merge.Items.Index().ToDictionary(entry => entry.Item, entry => entry.Index);
        if (!ReferenceEquals(_mergeRowsFor.Merge, merge))
        {
            _mergeOrder.Clear();
            _mergeOrder.AddRange(merge.Items.OrderBy(item => !item.Asks));
            _widestName = WidestName(merge.Items.Select(item => item.Change));
        }
        else
        {
            _mergeOrder.RemoveAll(item => !at.ContainsKey(item));
            var listed = _mergeOrder.ToHashSet();
            _mergeOrder.InsertRange(_lastPicked == null ? 0 : _mergeOrder.IndexOf(_lastPicked) + 1, merge.Items.Where(item => !listed.Contains(item)).ToList());
        }
        _mergeRowsFor = (merge, merge.Version);
        _mergeRows.Clear();
        _mergeRows.AddRange(_mergeOrder.Select(item => at[item]));
    }

    private void DrawMerge(Game game, float width)
    {
        if (!ReferenceEquals(_asked.Game, game) || _awaitsIndex && !work.IndexBuilding) Plan(game);
        if (_listing.TryTake(out var listing, out var failed)) (_merge, _files, _planProblem) = (listing?.Merge, listing?.Files ?? _files, failed == null ? "" : Why(failed));
        if (_showMerge) ImGui.SetScrollHereY(0f);
        _showMerge = false;
        BeginCard("##merge", width, "Merge");
        var style = ImGui.GetStyle();
        float browse = Glyphs.Width("Browse...", Glyph.Browse);
        FormLabel(FolderLabel, LabelColumn);
        ImGui.SetNextItemWidth(-browse - style.ItemSpacing.X);
        InputHint("##incoming", FittingHint($"{Words.Capital(Words.Delta)} folder, or another copy of the game, to merge into this game", $"{Words.Capital(Words.Delta)} folder or another copy of the game"), ref _incoming, 1024);
        bool plan = EnterPressed();
        ImGui.SameLine();
        if (Glyphs.Button("Browse...##incoming", Glyph.Browse) && NativeDialogs.PickFolder(_incoming.Length > 0 ? _incoming : Parent(game), out string folder))
            (_incoming, plan) = (folder, true);
        FormLabel("Base game", LabelColumn);
        ImGui.SetNextItemWidth(-browse - ClearButtonSize - style.ItemSpacing.X * 2f);
        InputHint("##base", "This copy", ref _base, 1024);
        plan |= EnterPressed();
        if (HelpHovered()) WrappedTooltip($"The copy of the game the {Words.Delta} was made from, if it isn't this copy.");
        ImGui.SameLine();
        plan |= ClearButton("×##clear_base", "Use this copy", ref _base);
        ImGui.SameLine();
        if (Glyphs.Button("Browse...##base", Glyph.Browse) && NativeDialogs.PickFolder(_base.Length > 0 ? _base : Parent(game), out string from))
            (_base, plan) = (from, true);
        if (plan) Plan(game);
        if (_planProblem.Length > 0) ColoredText(Yellow, _planProblem);
        if (_merge is { } merge) DrawPlanned(game, merge);
        else if (_listing.Running || _awaitsIndex) ColoredText(Gray, "Comparing...");
        EndCard();
    }

    internal static string Label(string theirs, DeltaItem item, DeltaAction action) => action switch
    {
        DeltaAction.Take => item.Adds || item.Change.Kind == DeltaKind.Added && !item.Choice ? "Add" : $"Use {theirs}'s",
        DeltaAction.Renumber => item.Action == DeltaAction.Renumber ? $"Add as {item.To:0000}" : "Add as new",
        DeltaAction.Update => $"Update {item.Match:0000}",
        DeltaAction.Remove => "Remove",
        DeltaAction.Merge => MergeLabel(item),
        _ => item.Adds ? "Leave out" : "Keep this game's",
    };

    private static string MergeLabel(DeltaItem item)
    {
        if (item.Action != DeltaAction.Merge || item.Merge is not { } merge) return "Merge the changes";
        if (merge.Open > 0) return $"Merge the changes, {merge.Open} to choose";
        int all = merge.Changes.Count(change => change.Side != MergeSide.Here), taken = merge.Changes.Count(change => change.Side != MergeSide.Here && change.Pick != MergePick.Here);
        string said = taken == all ? "Merge the changes" : taken == 0 ? "Keep this game's" : $"Merge {taken} of {all} changes";
        return item.Warnings.Count > 0 ? $"{said}, {Words.Counted(item.Warnings.Count, "warning")}" : said;
    }

    private void DrawPlanned(Game game, DeltaMerge merge)
    {
        var items = merge.Items;
        var style = ImGui.GetStyle();
        ImGui.Spacing();
        ImGui.PushTextWrapPos(0f);
        if (merge.MadeFrom.Length > 0 && _asked.Base == null && merge.MadeFrom != game.Title) ColoredText(Yellow, $"The {Words.Delta} was made from {merge.MadeFrom}.");
        foreach (string note in merge.Notes) ColoredText(Yellow, note);
        ImGui.PopTextWrapPos();
        if (items.Count == 0)
        {
            ColoredText(Gray, "Nothing to merge.");
            return;
        }
        var asking = items.Where(i => i.Waits).ToList();
        int left = asking.Count;
        int asks = items.Count(i => i.Asks);
        string Summary(int open) => Words.Counted(items.Count, "change") + (open > 0 ? $", {open} to choose" : "") +
                                    (merge.Same > 0 ? $". {Words.Counted(merge.Same, "file")} {(merge.Same == 1 ? "is" : "are")} already the same here." : ".");
        float start = ImGui.GetCursorPosX(), right = start + ImGui.GetContentRegionAvail().X, after = start + TextWidth(Summary(Math.Max(left, asks))) + style.ItemSpacing.X;
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(Summary(left));
        if (left == 0) asking.AddRange(items.Where(i => i.Asks));
        var (undo, redo) = (merge.Next(again: false), merge.Next(again: true));
        if (asking.Count > 1 || left > 0 || undo != null || redo != null)
        {
            string which = left > 0 ? $"for {left} remaining" : $"for all {asking.Count}", keep = "Keep this game's ", take = $"Use {merge.Theirs}'s ";
            float keeps = ButtonWidth($"{keep}for {asks} remaining"), takes = ButtonWidth($"{take}for {asks} remaining");
            bool every = asks > 1;
            float buttons = (every ? keeps + takes + style.ItemSpacing.X * 2f : 0f) + Glyphs.UndoWidth();
            if (after + buttons <= right) ImGui.SameLine(after);
            if (every)
            {
                if (ImGui.Button(Id(keep, which, "###keep_every"), new Vector2(keeps, 0f))) Every(merge, asking, accept: false, keep + which);
                ImGui.SameLine();
                if (ImGui.Button(Id(take, which, "###take_every"), new Vector2(takes, 0f))) Every(merge, asking, accept: true, take + which);
                ImGui.SameLine();
            }
            int pressed = Glyphs.UndoButtons(undo != null, redo != null, undoes: undo?.Name ?? "", redoes: redo?.Name ?? "");
            if (pressed == 0 && !ImGui.IsPopupOpen("", ImGuiPopupFlags.AnyPopup)) pressed = UndoPressed();
            if (pressed != 0) TakeBack(merge, again: pressed > 0);
        }
        bool framed = items.Any(item => item.Choice || item.Compares);
        (DeltaItem Item, DeltaAction Action)? picked = null;
        if (ImGui.BeginTable(Id("##incoming ", _asked.Delta), 5, Grid | ImGuiTableFlags.ScrollY, new Vector2(0f, Rows(items.Count, framed ? ImGui.GetFrameHeight() : ImGui.GetTextLineHeight()))))
        {
            bool stale = _mergeRowsFor != (merge, merge.Version), fresh = stale || _actionsChanged;
            if (stale) OrderRows(merge);
            _actionsChanged = false;
            ImGui.TableSetupScrollFreeze(0, 1);
            ChangeColumns(_widestName);
            ControlColumn("Change", Em(6f), stretch: true, weight: 2f);
            ControlColumn("Merge as", ComboWidth(["Merge the changes, 99 to choose"]), stretch: true, weight: 1f);
            ControlColumn("##compare", CompareWidth);
            HeadersRow("delta_merge", _mergeRows, fresh, column => column == "Merge as"
                ? ByText(items.Count, i => Label(merge.Theirs, items[i], items[i].Action)) : DeltaOrder(column, items.Count, i => items[i].Change, i => Described(items[i])));
            DeltaItem? compared = null;
            bool refreshed = false;
            var clipper = ImGui.ImGuiListClipper();
            clipper.Begin(_mergeRows.Count);
            while (clipper.Step())
                for (int row = clipper.DisplayStart; row < clipper.DisplayEnd; row++)
                {
                    int i = _mergeRows[row];
                    var item = items[i];
                    refreshed = refreshed || merge.Refresh(item);
                    ImGui.PushID(i);
                    ImGui.TableNextRow();
                    Texts(framed, item.Change.Type, Shown(item.Change), Described(item));
                    ImGui.TableNextColumn();
                    if (!item.Choice)
                    {
                        if (framed) ImGui.AlignTextToFramePadding();
                        TextFitted(Label(merge.Theirs, item, item.Action));
                    }
                    else
                    {
                        ImGui.SetNextItemWidth(Fill);
                        var warnings = item.Warnings;
                        if (warnings.Count > 0) ImGui.PushStyleColor(ImGuiCol.Text, Yellow);
                        bool open = FittedCombo("##do", Label(merge.Theirs, item, item.Action));
                        if (warnings.Count > 0) ImGui.PopStyleColor();
                        if (open)
                        {
                            foreach (var option in item.Options)
                                if (ComboRow(Label(merge.Theirs, item, option), option == item.Action)) picked = (item, option);
                            ImGui.EndCombo();
                        }
                        if (ImGui.IsItemHovered()) WrappedTooltip(string.Join('\n', [item.Why, .. warnings.Select(warning => warning.Text)]));
                    }
                    ImGui.TableNextColumn();
                    if (item.Compares && CompareButton(item.Waits)) compared = item;
                    ImGui.PopID();
                }
            clipper.End();
            clipper.Destroy();
            EndGrid();
            if (picked is var (chosen, action)) Pick(merge, chosen, action);
            if (compared != null)
            {
                var all = _mergeRows.Select(i => items[i]).Where(item => item.Compares).ToList();
                Open(game, [.. all.Select(item => Compared(game, merge, item))], all.IndexOf(compared));
            }
        }
        int asked = items.Sum(i => i.Open);
        bool kept = items.All(i => i.Action == DeltaAction.Keep);
        ImGui.BeginDisabled(work.ReadOnly || asked > 0 || kept);
        if (Theme.PrimaryButton("Merge")) work.Guard(() => Apply(game, merge));
        ImGui.EndDisabled();
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            WrappedTooltip(work.ReadOnly ? "The game is open read-only."
                           : asked > 0 ? $"Choose a version for {Words.Counted(asked, "change")} on {string.Join(", ", items.Where(i => i.Open > 0).Select(i => Shown(i.Change)))} first."
                           : kept ? "Every change is set to keep this game's, so there is nothing to merge."
                           : game.Delta != null ? $"Saves the merged changes to your {Words.Delta} folder."
                           : "Merges the changes into the game. The files it replaces are kept as backups.");
    }

    private static float Rows(int rows, float tall)
    {
        float pad = ImGui.GetStyle().CellPadding.Y * 2f;
        return ImGui.GetTextLineHeight() + pad + Math.Min(rows, 16) * (tall + pad) + 2f;
    }

    private void Every(DeltaMerge merge, List<DeltaItem> items, bool accept, string name) => Decide(merge, new MergeStep(name), null, () =>
    {
        foreach (var item in items)
        {
            if (item.Merge is { } merged && (item.Options[0] == DeltaAction.Merge || item.Action == DeltaAction.Merge))
            {
                item.Pick(DeltaAction.Merge);
                bool open = merged.Open > 0;
                merged.ChooseAll([.. merged.Changes.Where(change => open ? change.Open : change.Conflict && (!accept || change.Standing != MergeStanding.Combined))], accept);
            }
            else item.Pick(accept ? MergePick.Delta : MergePick.Here);
        }
    });

    private void Apply(Game game, DeltaMerge shown)
    {
        if (work.ReadOnly || !ReferenceEquals(work.Game, game)) return;
        var (asked, before, plan, data) = (_asked, _files, Planner(), work.Data);
        var (backups, keepDeleted) = (work.Settings.SaveBackups, work.Settings.KeepDeleted);
        _merging.Start((_, _) =>
        {
            var own = Game.Open(game.Folder, game.CodePage, deltas: game.Deltas);
            var files = DeltaFiles.Read(own, asked.Delta, asked.Base, before);
            var merge = plan(own, files);
            if (!merge.Follow(shown)) return new Merged(new Listing(files, merge), Done: false);
            merge.Apply(backups, keepDeleted);
            Remember(merge, data);
            return new Merged(new Listing(files, merge), Done: true);
        });
        _openMerging = !_merging.Wait(QuietMergeMs);
    }

    private void Remember(DeltaMerge merge, GameData data)
    {
        if (merge.Placements.Count > 0)
        {
            var history = History(data);
            if (!history.TryGetValue(merge.Identity, out var placed)) history[merge.Identity] = placed = [];
            foreach (var (key, at) in merge.Placements) placed[key] = at;
            Store(data.BroughtIn, history, SettingsJson.Default.DictionaryStringDictionaryStringPlaced, $"where the {Words.Delta} was merged");
        }
        try { merge.KeepMerged(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            work.Log.LogWarning($"Could not keep what was merged for the next merge of this {Words.Delta}: {ex.Message}");
        }
    }

    private void Finish(Merged? merged, Exception? failed)
    {
        if (merged is { Done: false })
        {
            (_merge, _files, _planProblem) = (merged.Listing.Merge, merged.Listing.Files, "The game changed since this list was made. Check it and merge again.");
            return;
        }
        if (merged == null) work.Log.LogError($"Could not merge {_asked.Delta}: {Why(failed!)}");
        else
        {
            var items = merged.Listing.Merge.Items;
            int taken = items.Count(i => i.Action != DeltaAction.Keep), renumbered = items.Count(i => i.Action == DeltaAction.Renumber);
            work.Log.Log($"Merged {Words.Counted(taken, "change")} from {_asked.Delta}" + (renumbered > 0 ? $", {renumbered} of them under new numbers." : "."));
        }
        if (work.Game is { } game) work.OpenGame(game.Folder, work.ReadOnly);
    }

    private void DrawMerging()
    {
        if (_openMerging) ImGui.OpenPopup(MergingPopup);
        _openMerging = false;
        if (!BeginDialog(MergingPopup)) return;
        ColoredText(Gray, "Merging the changes...");
        if (!_merging.Running) ImGui.CloseCurrentPopup();
        ImGui.EndPopup();
    }
}
