namespace Ayumu_Yumeji.Lcf;

internal sealed record SideChange(MergePick By, EventCommand[] Added, EventCommand[] Removed)
{
    public (NeedKind Kind, int Id)[] Needs { get; init; } = [];
    public string Trigger { get; init; } = "";
    public bool Triggers { get; init; }
    public bool Any => Added.Length + Removed.Length + Needs.Length > 0;
}

internal static class MergeClashes
{
    private sealed record Kind(string Name, DbSection Section, NeedKind? Need, Func<GameIndex, Dictionary<int, List<Use>>> Uses, Func<GameIndex, List<RangeUse>> Ranges, string Does, string Do);

    private static readonly Kind[] Kinds =
    [
        new("switch", DbSections.Switches, NeedKind.Switch, index => index.Switches, index => index.SwitchRanges, "sets", "set"),
        new("variable", DbSections.Variables, NeedKind.Variable, index => index.Variables, index => index.VariableRanges, "sets", "set"),
        new("string variable", DbSections.StringVariables, null, index => index.Strings, index => index.StringRanges, "sets", "set"),
        new("item", DbSections.Items, NeedKind.Item, index => index.Items, _ => [], "adds or removes", "add or remove"),
    ];

    private sealed class Held(IEnumerable<int> numbers, IEnumerable<RangeUse> ranges)
    {
        private readonly HashSet<int> _numbers = [.. numbers];
        private readonly List<(int First, int Last)> _runs = [.. ranges.Select(range => (Math.Min(range.First, range.Last), Math.Max(range.First, range.Last)))];

        public bool Has(int id) => _numbers.Contains(id) || _runs.Exists(run => run.First <= id && id <= run.Last);

        public List<(int First, int Last)> Shared(Held other, params ReadOnlySpan<Held> but)
        {
            var shared = new List<(int First, int Last)>();
            foreach (var mine in _runs)
                foreach (var theirs in other._runs)
                    if (Math.Max(mine.First, theirs.First) is var first && Math.Min(mine.Last, theirs.Last) is var last && first <= last) shared.Add((first, last));
            var alone = _numbers.Where(other.Has).Union(other._numbers.Where(Has)).Where(id => !shared.Exists(run => run.First <= id && id <= run.Last)).Order();
            shared.InsertRange(0, [.. alone.Select(id => (id, id))]);
            foreach (var without in but) shared.RemoveAll(run => without.Has(run.First) && without.Has(run.Last));
            return shared;
        }
    }

    private sealed class Side(MergeContext context, SideChange change)
    {
        private readonly GameIndex _added = Index(change.Added, context), _removed = Index(change.Removed, context);

        public string Whose { get; } = context.Whose(change.By);

        public Held Sets(Kind kind) => In(_added, kind, set: true);

        public Held Drops(Kind kind) => In(_removed, kind, set: true);

        public Held Uses(Kind kind) => In(_added, kind, set: false, change.Needs.Where(need => need.Kind == kind.Need).Select(need => need.Id));

        private static Held In(GameIndex index, Kind kind, bool set, params IEnumerable<int> more) => new(
            kind.Uses(index).Where(uses => uses.Value.Exists(use => use.Kind == UseKind.Write == set)).Select(uses => uses.Key).Concat(more),
            kind.Ranges(index).Where(range => range.Kind == UseKind.Write == set));

        private static GameIndex Index(EventCommand[] commands, MergeContext context) =>
            GameIndex.Of([], new Dictionary<int, CommonEvent> { [1] = new() { Id = 1, Commands = commands } }, context.Encoding, context.Is2003);
    }

    public static IEnumerable<string> Of(MergeContext context, CommandMerge commands, SideChange here, SideChange there) =>
        [.. Shared(context, here, there), .. Triggers(context, here, there), .. Triggers(context, there, here), .. Broken(context, commands)];

    private static IEnumerable<string> Shared(MergeContext context, SideChange here, SideChange there)
    {
        if (!here.Any || !there.Any) yield break;
        var (mine, theirs) = (new Side(context, here), new Side(context, there));
        foreach (var kind in Kinds)
        {
            var (sets, also) = (mine.Sets(kind), theirs.Sets(kind));
            if (sets.Shared(also) is { Count: > 0 } both) yield return $"both changes {kind.Do} {Named(context, kind, both)}.";
            foreach (var (one, own, other, others) in new[] { (mine, sets, theirs, also), (theirs, also, mine, sets) })
            {
                var uses = other.Uses(kind);
                if (own.Shared(uses, others) is { Count: > 0 } used) yield return $"{one.Whose} change {kind.Does} {Named(context, kind, used)}, which {other.Whose} change uses.";
                if (one.Drops(kind).Shared(uses, own, others) is { Count: > 0 } lost)
                    yield return $"{one.Whose} change removes {(lost.Count == 1 ? $"a command that {kind.Does}" : $"commands that {kind.Do}")} {Named(context, kind, lost)}, which {other.Whose} change uses.";
            }
        }
    }

    private static string Named(MergeContext context, Kind kind, List<(int First, int Last)> runs) => Words.Listed(runs.Select(run => run.First == run.Last
        ? Need.Named(null, kind.Name, run.First, context.NameOf(kind.Section.Struct, run.First))
        : $"{Words.Plural(kind.Name)} {run.First:0000} to {run.Last:0000}"));

    private static IEnumerable<string> Triggers(MergeContext context, SideChange one, SideChange other)
    {
        if (one.Triggers && other.Added.Length + other.Removed.Length > 0)
            yield return $"{context.Whose(one.By)} change made the trigger {one.Trigger}, and {context.Whose(other.By)} commands were written for {other.Trigger}.";
    }

    private static IEnumerable<string> Broken(MergeContext context, CommandMerge commands)
    {
        var (made, here, there) = (commands.Result(), commands.Here, commands.There);
        foreach (var (label, gone) in Labels(made).Except(Labels(here)).Except(Labels(there)))
            yield return gone ? $"Jump to label {label} has no Label {label} any more." : $"Label {label} is there twice, so Jump to label {label} only reaches the first one.";
        var missed = new HashSet<EventCommand>([.. Missed(here).Select(miss => miss.Break), .. Missed(there).Select(miss => miss.Break)], ReferenceEqualityComparer.Instance);
        foreach (var (command, exit) in Missed(made))
            if (!missed.Contains(command)) yield return CommandRules.BreakText(exit, context.ManiacLoops);

        IEnumerable<(EventCommand Break, LoopExit Exit)> Missed(EventCommand[] list) =>
            list.Index().Where(line => line.Item.Code == Cmd.BreakLoop).Select(line => (line.Item, CommandRules.BreakExit(list, line.Index))).Where(line => line.Item2.Misses(context.ManiacLoops));
    }

    private static List<(int Label, bool Gone)> Labels(EventCommand[] list)
    {
        var labels = list.Where(command => command.Code == Cmd.Label).CountBy(command => command.Arg(0)).ToDictionary();
        return [.. labels.Where(label => label.Value > 1).Select(label => (label.Key, false)),
                .. list.Where(command => command.Code == Cmd.JumpToLabel && !labels.ContainsKey(command.Arg(0))).Select(command => (command.Arg(0), true)).Distinct()];
    }
}
