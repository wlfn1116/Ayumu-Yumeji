using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class CollaborationTab
{
    private string _incoming = "", _base = "", _planProblem = "";
    private DeltaMerge? _merge, _earlier;
    private (Game? Game, string Delta, string? Base) _asked;
    private readonly Background<Listing> _listing = new();
    private DeltaFiles? _files;
    private bool _awaitsIndex;
    private bool _showMerge;
    private readonly Background<Merged> _merging = new();
    private bool _openMerging;
    private (Game? Game, bool ReadOnly) _lookedAt;
    private readonly List<int> _mergeRows = [];
    private (DeltaMerge? Merge, int Version) _mergeRowsFor;
    private float _widestName;
    private readonly List<DeltaItem> _mergeOrder = [];
    private DeltaItem? _lastPicked;
    private bool _actionsChanged;
    private sealed record Listing(DeltaFiles Files, DeltaMerge Merge);
    private sealed record Merged(Listing Listing, bool Done);
    private const int QuietMergeMs = 200;
    private const string MergingPopup = "Merge###merging";

    private void Plan(Game game)
    {
        (_incoming, _base) = (OnDisk.Typed(_incoming, Parent(game)), OnDisk.Typed(_base, Parent(game)));
        var asked = (Game: game, Delta: _incoming, Base: _base.Length > 0 ? _base : null);
        if (asked != _asked) _merge = _earlier = null;
        if ((asked.Delta, asked.Base) != (_asked.Delta, _asked.Base)) _files = null;
        (_asked, _planProblem, _awaitsIndex) = (asked, "", asked.Delta.Length > 0 && work.IndexBuilding);
        _listing.Cancel();
        if (asked.Delta.Length == 0 || _awaitsIndex) return;
        _earlier = _merge ?? _earlier;
        var index = work.Index;
        var (before, shown, plan) = (_files, _earlier, Planner(_ => index));
        _merge = null;
        _listing.Start((cancel, _) =>
        {
            var own = Saved(game);
            var files = DeltaFiles.Read(own, asked.Delta, asked.Base, before, cancel);
            var merge = plan(own, files);
            if (shown != null) merge.Follow(shown);
            return new Listing(files, merge);
        });
    }

    private void ForgetMerge()
    {
        _listing.Cancel();
        (_merge, _earlier, _lastPicked, _asked.Game, _mergeRowsFor) = (null, null, null, null, default);
        _mergeOrder.Clear();
        _mergeRows.Clear();
    }

    private static string Why(Exception failed) => FileNotSavedException.Reason(failed is AggregateException { InnerException: { } inner } ? inner : failed);

    private static string HistoryFile(GameData data) => Path.ChangeExtension(data.BroughtInMaps, ".json");

    private Func<Game, DeltaFiles, DeltaMerge> Planner(Func<Game, GameIndex?> indexOf)
    {
        var (asked, history, ranges, kept, renames, page) =
            (_asked, work.Data.BroughtIn, work.Data.Ranges, work.Data.BroughtInMaps, work.Settings.NamesFollowNumbers, work.Settings.CodePage);
        return (game, files) => DeltaMerge.Plan(game, asked.Delta, asked.Base, indexOf(game), history, ranges, kept, renames, files, page);
    }

    private Func<Game, GameIndex?> UpToDate(Game game)
    {
        if (work.Index == null && !work.IndexBuilding) return _ => null;
        var (index, now, stamp) = (work.Index, GameSnapshot.Take(game), game.Database.File.Stamp);
        return own => GameIndex.Update(own.Database.File.Stamp == stamp ? now : GameSnapshot.Take(own), index, []);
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
        if (_listing.TryTake(out var listing, out var failed))
        {
            (_merge, _files, _planProblem) = (listing?.Merge, listing?.Files ?? _files, failed == null ? "" : Why(failed));
            if (_merge != null) _earlier = null;
        }
        _merge?.Follow(work.Data.Ranges);
        if (_showMerge) ImGui.SetScrollHereY(0f);
        _showMerge = false;
        BeginCard("##merge", width, "Merge");
        var style = ImGui.GetStyle();
        FormLabel(FolderLabel, LabelColumn);
        ImGui.SetNextItemWidth(-BrowseWidth - style.ItemSpacing.X);
        InputHint("##incoming", FittingHint($"{Words.Capital(Words.Delta)} folder, or another copy of the game, to merge into this game", $"{Words.Capital(Words.Delta)} folder or another copy of the game"), ref _incoming);
        bool plan = EnterPressed();
        ImGui.SameLine();
        plan |= BrowseButton("incoming", ref _incoming, Parent(game));
        FormLabel("Base game", LabelColumn);
        ImGui.SetNextItemWidth(-BrowseWidth - ClearButtonSize - style.ItemSpacing.X * 2f);
        InputHint("##base", "This copy", ref _base);
        plan |= EnterPressed();
        if (HelpHovered()) WrappedTooltip($"The copy of the game the {Words.Delta} was made from, if it isn't this copy.");
        ImGui.SameLine();
        plan |= ClearButton("×##clear_base", "Use this copy", ref _base);
        ImGui.SameLine();
        plan |= BrowseButton("base", ref _base, Parent(game));
        if (plan) Plan(game);
        if (_planProblem.Length > 0) WrappedText(Yellow, _planProblem);
        if (_merge is { } merge) DrawPlanned(game, merge);
        else if (_listing.Running || _awaitsIndex) ColoredText(Gray, "Comparing...");
        EndCard();
    }

    internal static string Label(string theirs, DeltaItem item, DeltaAction action) => action switch
    {
        DeltaAction.Take => item.Adds || item.Kind == DeltaKind.Added && !item.Choice ? "Add" : $"Use {theirs}'s",
        DeltaAction.Renumber => item.Action == DeltaAction.Renumber ? $"Add as {item.To:0000}" : "Add as new",
        DeltaAction.Update => $"Update {item.Match:0000}",
        DeltaAction.Remove => "Remove",
        DeltaAction.Merge => MergeLabel(item),
        _ => item.Adds ? "Leave out" : "Keep this game's",
    };

    private const string AllChanges = "Merge the changes";

    private static string MergeLabel(DeltaItem item)
    {
        if (item.Action != DeltaAction.Merge || item.Merge is not { } merge) return AllChanges;
        if (merge.Open > 0) return $"Merge the changes, {merge.Open} to choose";
        int all = merge.Changes.Count(change => change.Side != MergeSide.Here), taken = merge.Changes.Count(change => change.Side != MergeSide.Here && change.Pick != MergePick.Here);
        string said = taken == all ? AllChanges : taken == 0 ? "Keep this game's" : $"Merge {taken} of {all} changes";
        return item.Warnings.Count > 0 ? $"{said}, {Words.Counted(item.Warnings.Count, "warning")}" : said;
    }

    private void DrawPlanned(Game game, DeltaMerge merge)
    {
        var items = merge.Items;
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
        DrawMergeState(merge);
        DrawMergeRows(game, merge);
        int asked = items.Sum(i => i.Open);
        bool kept = items.All(i => i.Action == DeltaAction.Keep);
        ImGui.BeginDisabled(work.ReadOnly || asked > 0 || kept);
        if (Theme.PrimaryButton("Merge")) work.Guard(() => Apply(game, merge));
        ImGui.EndDisabled();
        if (HelpHovered(disabled: true))
            WrappedTooltip(work.ReadOnly ? "The game is open read-only."
                           : asked > 0 ? $"Choose a version for {Words.Counted(asked, "change")} on {Words.Listed(items.Where(i => i.Open > 0).Select(i => Shown(i.Change)))} first."
                           : kept ? "Every change is set to keep this game's, so there is nothing to merge."
                           : game.Delta != null ? $"Saves the merged changes to your {Words.Delta} folder."
                           : "Merges the changes into the game." + (work.Settings.SaveBackups > 0 ? " The files it replaces are kept as backups." : ""));
    }

    private void DrawMergeState(DeltaMerge merge)
    {
        var items = merge.Items;
        var style = ImGui.GetStyle();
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
        if (asking.Count < 2 && left == 0 && undo == null && redo == null) return;
        string which = left > 0 ? $"for {left} remaining" : $"for all {asking.Count}", keep = "Keep this game's ", take = $"Use {merge.Theirs}'s ";
        float keeps = ButtonWidth($"{keep}for {asks} remaining"), takes = ButtonWidth($"{take}for {asks} remaining");
        bool every = asks > 1;
        float buttons = (every ? keeps + takes + style.ItemSpacing.X * 2f : 0f) + Glyphs.UndoWidth();
        if (after + buttons <= right) ImGui.SameLine(after);
        var row = new OptionRow(style.ItemSpacing.X);
        if (every)
        {
            row.Place(keeps);
            if (ImGui.Button(Id(keep, which, "###keep_every"), new Vector2(keeps, 0f))) Every(merge, asking, accept: false, keep + which);
            row.Place(takes);
            if (ImGui.Button(Id(take, which, "###take_every"), new Vector2(takes, 0f))) Every(merge, asking, accept: true, take + which);
        }
        row.Place(Glyphs.UndoWidth());
        int pressed = Glyphs.UndoButtons(undo != null, redo != null, undoes: undo?.Name ?? "", redoes: redo?.Name ?? "");
        if (pressed == 0 && !AnyPopup) pressed = UndoPressed();
        if (pressed != 0) TakeBack(merge, again: pressed > 0);
    }

    private void DrawMergeRows(Game game, DeltaMerge merge)
    {
        var items = merge.Items;
        bool framed = items.Any(item => item.Choice || item.Compares);
        (DeltaItem Item, DeltaAction Action)? picked = null;
        if (!ImGui.BeginTable(Id("##incoming ", _asked.Delta), 5, Grid | ImGuiTableFlags.ScrollY, new Vector2(0f, Rows(items.Count, framed ? ImGui.GetFrameHeight() : ImGui.GetTextLineHeight())))) return;
        bool stale = _mergeRowsFor != (merge, merge.Version), fresh = stale || _actionsChanged;
        if (stale) OrderRows(merge);
        _actionsChanged = false;
        ImGui.TableSetupScrollFreeze(0, 1);
        bool narrow = ImGui.GetContentRegionAvail().X < Em(44f);
        ChangeColumns(_widestName);
        ControlColumn("Change", Em(narrow ? 4f : 6f), stretch: true, weight: 2f);
        ControlColumn("Merge as", ComboWidth([narrow ? "Keep this game's" : "Merge the changes, 99 to choose"]), stretch: true, weight: 1f);
        ControlColumn("##compare", CompareWidth);
        HeadersRow("delta_merge", _mergeRows, fresh, column => column == "Merge as"
            ? ByText(items.Count, i => Label(merge.Theirs, items[i], items[i].Action)) : DeltaOrder(column, items.Count, i => items[i].Change, i => Described(items[i])));
        DeltaItem? compared = null;
        bool refreshed = false;
        foreach (int row in VisibleRows(_mergeRows.Count))
        {
            int i = _mergeRows[row];
            var item = items[i];
            refreshed = refreshed || merge.Refresh(item);
            ImGui.PushID(i);
            ImGui.TableNextRow();
            Texts(framed, item.Change.Type, Shown(item.Change), Described(item));
            ImGui.TableNextColumn();
            if (DrawMergeAs(merge, item, framed) is { } choice) picked = (item, choice);
            ImGui.TableNextColumn();
            if (item.Compares && CompareButton(item.Waits)) compared = item;
            ImGui.PopID();
        }
        EndGrid();
        if (!refreshed) merge.Refresh();
        if (picked is var (chosen, action)) Pick(merge, chosen, action);
        if (compared == null) return;
        var all = _mergeRows.Select(i => items[i]).Where(item => item.Compares).ToList();
        Open([.. all.Select(item => Compared(game, merge, item))], all.IndexOf(compared));
    }

    private static DeltaAction? DrawMergeAs(DeltaMerge merge, DeltaItem item, bool framed)
    {
        if (!item.Choice)
        {
            if (framed) ImGui.AlignTextToFramePadding();
            TextFitted(Label(merge.Theirs, item, item.Action));
            return null;
        }
        DeltaAction? picked = null;
        ImGui.SetNextItemWidth(Fill);
        var warnings = item.Warnings;
        if (warnings.Count > 0) ImGui.PushStyleColor(ImGuiCol.Text, Yellow);
        bool open = FittedCombo("##do", Label(merge.Theirs, item, item.Action));
        if (warnings.Count > 0) ImGui.PopStyleColor();
        if (open)
        {
            foreach (var option in item.Options)
            {
                string label = Label(merge.Theirs, item, option);
                if (option == DeltaAction.Merge && label == Label(merge.Theirs, item, DeltaAction.Keep)) label = AllChanges;
                if (ComboRow(label, option == item.Action)) picked = option;
            }
            ImGui.EndCombo();
        }
        if (ImGui.IsItemHovered()) WrappedTooltip(string.Join('\n', [item.Why, .. warnings.Select(warning => warning.Text)]));
        return picked;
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
            if (item.Merge is { } merged && (item.Options[0] == DeltaAction.Merge || item.Open > 0 || accept && (item.Action == DeltaAction.Merge || item.Theirs == DeltaAction.Merge)))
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
        while (shown.Refresh()) { }
        if (shown.Items.Any(item => item.Open > 0)) return;
        _planProblem = "";
        work.Data.Finish();
        var (asked, before, plan, data) = (_asked, _files, Planner(UpToDate(game)), work.Data);
        var (backups, keepDeleted) = (work.Settings.SaveBackups, work.Settings.KeepDeleted);
        _merging.Start((_, _) =>
        {
            var own = Saved(game, readOnly: false);
            var files = DeltaFiles.Read(own, asked.Delta, asked.Base, before);
            var merge = plan(own, files);
            if (!merge.Follow(shown)) return new Merged(new Listing(files, merge), Done: false);
            merge.Apply(backups, keepDeleted, HistoryFile(data), () => Remember(merge, data));
            return new Merged(new Listing(files, merge), Done: true);
        });
        _openMerging = !_merging.Wait(QuietMergeMs);
        if (!_openMerging) TakeMerged();
    }

    private void TakeMerged()
    {
        if (_merging.TryTake(out var merged, out var failed)) Finish(merged, failed);
    }

    private void Remember(DeltaMerge merge, GameData data)
    {
        if (merge.Placements.Count > 0) data.Remember(merge.Identity, merge.Placements);
        try { merge.KeepMerged(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            work.Log.LogWarning($"Could not keep what was merged for the next merge of this {Words.Delta}: {ex.Message}");
        }
        data.Finish();
    }

    private void Finish(Merged? merged, Exception? failed)
    {
        if (merged is { Done: false })
        {
            (_merge, _files, _planProblem) = (merged.Listing.Merge, merged.Listing.Files, "The files changed since this list was made. Check it and merge again.");
            return;
        }
        if (merged == null)
        {
            work.Log.LogError($"Could not merge {_asked.Delta}: {Why(failed!)}");
            if (failed is not HalfMergedException)
            {
                _planProblem = $"Nothing was merged. {Why(failed!)}";
                return;
            }
        }
        else
        {
            var items = merged.Listing.Merge.Items;
            int taken = items.Count(i => i.Action != DeltaAction.Keep), renumbered = items.Count(i => i.Action == DeltaAction.Renumber);
            work.Log.Log($"Merged {Words.Counted(taken, "change")} from {_asked.Delta}" + (renumbered > 0 ? $", {renumbered} of them under new numbers." : "."));
        }
        if (work.Game is { } game) work.OpenGame(game.Folder, work.ReadOnly);
    }

    private void PutBackCutOff()
    {
        if (work.Game is not { } game || _lookedAt == (game, game.ReadOnly)) return;
        _lookedAt = (game, game.ReadOnly);
        using (var rollback = MergeRollback.Left(game.WriteFolder, HistoryFile(work.Data), game.ReadOnly))
        {
            if (rollback == null) return;
            const string cutOff = "The last merge into this game was cut off";
            if (game.ReadOnly)
            {
                work.Log.LogWarning($"{cutOff}. Open the game without \"Read-only\" to put its files back as they were before.");
                return;
            }
            if (rollback.ChangedSince() is { Count: > 0 } since)
            {
                string stays = $"{cutOff}. {Words.Listed(since, 3)} {(since.Count == 1 ? "was" : "were")} changed after that, so nothing was put back.";
                try
                {
                    string before = rollback.SaveBefore(game.Delta == null ? null : work.Data.Templates);
                    rollback.Done();
                    work.Log.LogWarning($"{stays} Merge the {Words.Delta} again to get the rest of its changes." + (before.Length > 0 ? $" The files from before the merge are in {before}" : ""));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    work.Log.LogWarning($"{stays} The files from before the merge could not be saved in a folder: {ex.Message}");
                }
                return;
            }
            work.Data.Finish();
            var left = rollback.PutBack();
            if (left.Count == 0) rollback.Done();
            work.Log.LogWarning(left.Count == 0 ? $"{cutOff}, so its files were put back as they were before."
                : $"{cutOff}. {Words.Listed(left, 3)} could not be put back. Open the game again once no other program uses {(left.Count == 1 ? "it" : "them")}.");
        }
        work.OpenGame(game.Folder);
        _lookedAt = (work.Game, ReadOnly: false);
    }

    private void DrawMerging()
    {
        OpenAsked(MergingPopup, ref _openMerging);
        if (!BeginDialog(MergingPopup)) return;
        ColoredText(Gray, "Merging the changes...");
        if (!_merging.Running) ImGui.CloseCurrentPopup();
        ImGui.EndPopup();
    }
}
