using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class ItemCompare
{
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
        ? CollaborationTab.Label(_merge!.Theirs, item, item.Theirs) : Words.Capital(Outcome(null, pick));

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
        else if (merge != null && merge != _merge) (_chosen, _selected, _reveal) = (merge, (step.Change ?? _selected) is { } was ? merge.Find(was) : null, true);
        else
        {
            Changed();
            if (step.Change != null && _merge!.Find(step.Change) is { } change) Select(change);
        }
    }
}
