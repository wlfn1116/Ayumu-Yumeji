using System.Text.Json.Serialization;

namespace Ayumu_Yumeji.Lcf;

public enum DeltaAction { Take, Renumber, Update, Keep, Remove, Merge }

public sealed record Placed(int To, string Hash,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Node = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Dictionary<int, int>? Events = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] List<string>? LeftOut = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? From = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Made = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Before = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Base = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? BasePlain = null)
{
    internal bool Untouched(string? now) => now == (Made ?? Hash);

    internal bool SameBase(DeltaChange change) => Base != null ? Base == (change.Base ?? "") : To == change.Id || change.Kind != DeltaKind.Changed;
}

internal sealed record ItemChoice(DeltaAction Action, bool Picked, Dictionary<string, MergeChoice>? Merge, Dictionary<string, MergeChoice>? Combined)
{
    internal ItemChoice Unlike(ItemChoice other) =>
        other.Merge is not { } others ? this : this with { Merge = Merge?.Where(choice => others.TryGetValue(choice.Key, out var held) && !held.Same(choice.Value)).ToDictionary() };

    internal bool Same(ItemChoice other) => (Action, Picked) == (other.Action, other.Picked) && Unlike(other).Merge is not { Count: > 0 };
}

public sealed record MergeStep(string Name, DeltaChange? About = null, MergeChange? Change = null)
{
    internal IReadOnlyList<(string Key, ItemChoice Before, ItemChoice After)> Choices { get; init; } = [];
}

public sealed class DeltaItem(DeltaChange change, DeltaAction action, DeltaAction[] options, string why)
{
    public DeltaChange Change { get; } = change;
    public DeltaAction Action { get; internal set; } = action;
    public bool Adds { get; internal init; }
    public int To { get; internal set; } = change.Id;
    public IReadOnlyList<DeltaAction> Options { get; internal set; } = options;
    public string Why { get; internal set; } = why;
    public DeltaAction Theirs => Options.FirstOrDefault(option => option is DeltaAction.Take or DeltaAction.Update or DeltaAction.Remove, Unnamed && !Known ? Options[0]
        : Options.FirstOrDefault(option => option == DeltaAction.Renumber, Options.Contains(DeltaAction.Merge) ? DeltaAction.Merge : Options[0]));
    public bool Choice => Options.Count > 1;
    public bool Asks => Choice && !(Options[0] == DeltaAction.Merge && Merge is { Conflicts: 0 }) && LeftOut == 0 && !KeptBefore;
    public bool Waits => Action == DeltaAction.Merge && Merge != null ? Open > 0 : Asks && !_picked;
    public IReadOnlyList<MergeProblem> Warnings => Action == DeltaAction.Merge && Merge is { Open: 0 } merge ? merge.Problems : [];
    public int LeftOut => Merge is { Again: true, News: false } merge ? merge.LeftBefore : 0;
    public DeltaKind Kind => Newer ? DeltaKind.Changed : Change.Kind;
    public string Detail => Merge is { Again: true, Whole: null, News: true } merge ? merge.Detail : Since ?? Change.Detail;
    public int Open => Action == DeltaAction.Merge && Merge is { } merge ? merge.Open : 0;
    public ItemMerge? Merge { get; internal set; }
    public bool Compares { get; internal init; }
    public int Match { get; internal init; }
    internal string? Replaces { get; init; }
    internal bool Known { get; init; }
    internal bool Newer { get; init; }
    internal string? Since { get; set; }
    internal bool Exact { get; set; }
    internal bool Unnamed { get; init; }
    internal int Place { get; set; } = int.MaxValue;
    internal string? Clash { get; set; }
    internal bool Stale { get; set; }
    internal bool Refused => Action == DeltaAction.Keep && _picked;
    internal bool Decided => _picked || KeptBefore;
    internal bool KeptBefore { get; private set; }

    private bool _picked;
    private Dictionary<string, MergeChoice>? _combined;

    public void Pick(DeltaAction action)
    {
        if (!Options.Contains(action)) return;
        bool merged = Action == DeltaAction.Merge;
        if (merged) _combined = Merge?.Choices;
        (Action, _picked) = (action, true);
        if (merged && action == DeltaAction.Merge) return;
        AlignPicks();
        if (action == DeltaAction.Merge && _combined != null) Merge?.Restore(_combined);
    }

    public void Pick(MergePick whole)
    {
        var action = whole switch { MergePick.Here => DeltaAction.Keep, MergePick.Delta => Theirs, _ => DeltaAction.Merge };
        if (action != DeltaAction.Merge && Options.Contains(action))
        {
            Pick(action);
            return;
        }
        Merge?.ChooseWhole(whole);
        (Action, _picked) = (DeltaAction.Merge, true);
    }

    public void AlignAction() => (Action, _picked) = (!Choice && Merge is { AllDelta: true } ? Options[0] : DeltaAction.Merge, true);

    internal void AlignPicks() => Merge?.ChooseWhole(
        Action == DeltaAction.Merge ? MergePick.Parts : Waits ? MergePick.None : Action == DeltaAction.Keep ? MergePick.Here : Action == Theirs ? MergePick.Delta : MergePick.None);

    internal ItemChoice Held => new(Action, _picked, Merge?.Choices, _combined);

    internal void Restore(ItemChoice choice)
    {
        (Action, _picked, _combined) = (choice.Action, choice.Picked, choice.Combined);
        if (choice.Merge != null) Merge?.Restore(choice.Merge);
        else AlignPicks();
    }

    internal bool Follow(DeltaItem shown)
    {
        bool offered = Options.SequenceEqual(shown.Options) || shown._picked && Options.Contains(shown.Action) ||
                       shown.Refused && Change.Part == DeltaChange.TreePart && Options is [DeltaAction.Remove];
        if (!offered || (Action, _picked) == (shown.Action, shown._picked)) return false;
        (Action, _picked) = (shown.Action, shown._picked);
        AlignPicks();
        return true;
    }

    internal void Offer(DeltaAction[] options, string why)
    {
        if (_picked && !options.Contains(Action)) return;
        (Options, Why) = (options, why);
        if (!_picked) Action = options[0];
    }

    internal bool Doubt(DeltaAction sure, string? why) => !KeptBefore && Turn(why == null ? [sure] : [sure, DeltaAction.Take, DeltaAction.Keep], why ?? "");

    internal void KeepAgain() =>
        (Action, Options, Why, Clash, KeptBefore) =
        (DeltaAction.Keep, [DeltaAction.Keep, .. Options.Where(option => option != DeltaAction.Keep)], "You kept this game's when you merged it before.", null, true);

    internal bool Turn(IReadOnlyList<DeltaAction> options, string why)
    {
        (Options, Why) = (options, why);
        if (_picked && options.Contains(Action)) return false;
        bool turned = Action != options[0];
        (Action, _picked) = (options[0], false);
        return turned;
    }
}
