using System.Text;

namespace Ayumu_Yumeji.Lcf;

internal sealed record MergeContext(string Theirs, Encoding Encoding, bool Is2003)
{
    public string Ours { get; init; } = "this game";
    public bool ManiacLoops { get; init; }
    public Func<string, int, string> NameOf { get; init; } = (_, _) => "";
    public Func<IEnumerable<(string Who, EventCommand[] Commands)>> Outside { get; init; } = () => [];

    public string Whose(MergePick by) => $"{(by == MergePick.Here ? Ours : Theirs)}'s";

    public string Tileset(int id) => NameOf(DbSections.Tilesets.Struct, id);
}

internal sealed record Tally(int Taken, int Back, int Unclear);

public abstract class ItemMerge
{
    private readonly List<MergeChange> _changes = [];
    private string? _detail;
    private (int Version, IReadOnlyList<MergeProblem> Found)? _problems;

    private protected ItemMerge(MergeContext context, bool again) => (Context, Again) = (context, again);

    private protected MergeContext Context { get; }

    public IReadOnlyList<MergeChange> Changes => _changes;
    public abstract bool Known { get; }
    public virtual string? Whole => null;
    public bool Again { get; }
    public string Ours => Context.Ours;
    public string Theirs => Context.Theirs;
    public int Version { get; private set; }

    public int Conflicts => Changes.Count(change => change.Conflict);
    public int Open => Changes.Count(change => change.Open);
    public int LeftBefore => Changes.Count(change => change.LeftBefore);
    public bool News => Changes.Any(New);

    internal static bool New(MergeChange change) => change.Side != MergeSide.Here && !change.LeftBefore;

    internal string Detail => _detail ??= Said();

    public IReadOnlyList<MergeProblem> Problems
    {
        get
        {
            if (_problems is not { } kept || kept.Version != Version) _problems = kept = (Version, LcfIO.Readable(Found) ?? []);
            return kept.Found;
        }
    }

    private protected abstract string Said();

    private protected abstract IReadOnlyList<MergeProblem> Found();

    internal Tally Held(bool added)
    {
        var found = Standings().Select(here => added ? here == true : here).ToList();
        return new(found.Count(here => here == true), found.Count(here => here == false), found.Count(here => here == null));
    }

    private protected abstract IEnumerable<bool?> Standings();

    private protected static bool? Stands(IEnumerable<MergeChange> changes, Predicate<MergeChange> mostly)
    {
        var missing = changes.Where(change => change.Side != MergeSide.Here).ToList();
        if (missing.Count == 0) return true;
        missing.RemoveAll(change => change.LeftBefore);
        if (missing.Count == 0) return null;
        return missing.Exists(mostly) ? true : missing.Exists(change => change.Side == MergeSide.Delta || change.Parts.Any(part => part.Side == MergeSide.Delta)) ? false : null;
    }

    private protected static int Kept(EventCommand[] here, EventCommand[] there, EventCommand[] made, EventCommand[] was)
    {
        var added = LineDiff.Holds(made, was).Zip(LineDiff.Holds(there, here)).Where(line => !line.First).ToList();
        int kept = added.Count(line => line.Second);
        return kept * 4 > added.Count * 3 ? kept : 0;
    }

    public abstract byte[] ToBytes();

    private protected string Why(string clash, bool left) =>
        !left ? clash : Again ? $"You left this out when you merged before, and {Theirs} has changed it since." : $"{clash} You left this out when you merged before.";

    private protected static bool Conflicting(MergeSide side) => side is MergeSide.Both or MergeSide.Unknown;

    private protected MergeSide LeftAs => Again ? MergeSide.Here : MergeSide.Delta;

    private protected HashSet<string> Left { get; } = [];

    private protected void Add(Func<MergeSide, MergeChange> change, MergeSide side, bool left = false)
    {
        var made = change(side);
        left |= side == LeftAs && Left.Contains(made.Key);
        if (left && side == MergeSide.Here) made = change(MergeSide.Delta);
        if (left) made.LeaveOut();
        _changes.Add(made);
    }

    private protected void Sort()
    {
        MergeChange[] sorted = [.. _changes.OrderBy(change => change.Conflict ? 0 : change.Side == MergeSide.Here ? 2 : 1)];
        _changes.Clear();
        _changes.AddRange(sorted);
    }

    private protected List<string>? LeftOut() =>
        _changes.Where(change => change.Side != MergeSide.Here && change.Pick == MergePick.Here).SelectMany(change => change.Marks).ToList() is { Count: > 0 } left ? left : null;

    public MergePick Pick => Shared(change => change.Pick);

    private bool Combines => Shared(change => change.Start) == MergePick.Parts;

    public bool Mixed => Pick == MergePick.Parts && (!Combines || _changes.Exists(change => change.Strays));

    public bool Offers(MergePick pick) => pick is MergePick.Here or MergePick.Delta || pick == MergePick.Parts && Combines;

    private MergePick Shared(Func<MergeChange, MergePick> pick) =>
        _changes.Select(pick).Distinct().ToList() is [(MergePick.None or MergePick.Here or MergePick.Delta) and var same] ? same : MergePick.Parts;

    internal void ChooseWhole(MergePick pick)
    {
        foreach (var change in _changes) change.Take(pick == MergePick.Parts ? change.Start : pick);
        Version++;
    }

    private void Begin(params IReadOnlyList<MergeChange> with)
    {
        if (Pick != MergePick.None) return;
        foreach (var change in _changes.Except(with)) change.Take(change.Start);
    }

    public void Choose(MergeChange change, MergePick pick)
    {
        if (pick != MergePick.None && !change.Offers(pick)) return;
        Begin(change);
        change.Take(pick);
        Version++;
    }

    public void Choose(MergeChange change, IReadOnlyCollection<MergePart> parts, MergePick pick)
    {
        if (!change.ByPart || parts.Count == 0) return;
        Begin(change);
        change.Take(parts, pick);
        Version++;
    }

    public static (MergeStanding Standing, IReadOnlyList<MergeChange> Changes) Next(IEnumerable<MergeChange> among, bool accept)
    {
        var asked = among.Where(change => change.Conflict || change.Side != MergeSide.Here).ToLookup(change => change.Standing);
        foreach (var standing in accept ? (ReadOnlySpan<MergeStanding>)[MergeStanding.Open, MergeStanding.Rejected, MergeStanding.LeftBefore]
                                        : [MergeStanding.Open, MergeStanding.Accepted, MergeStanding.Combined])
            if (asked.Contains(standing)) return (standing, [.. asked[standing]]);
        return (MergeStanding.None, []);
    }

    public void ChooseAll(IReadOnlyList<MergeChange> changes, bool accept)
    {
        Begin(changes);
        foreach (var change in changes) change.TakeRest(accept ? MergePick.Delta : MergePick.Here);
        Version++;
    }

    internal Dictionary<string, MergeChoice> Choices => Changes.DistinctBy(change => change.Trace).ToDictionary(change => change.Trace, change => change.Choice);

    internal void Restore(IReadOnlyDictionary<string, MergeChoice> choices)
    {
        foreach (var change in Changes)
            if (choices.TryGetValue(change.Trace, out var choice)) change.Restore(choice);
        Version++;
    }

    public MergeChange? Find(MergeChange like) => Changes.FirstOrDefault(change => change.Trace == like.Trace);

    internal bool Follow(ItemMerge other)
    {
        var before = other.Changes.ToLookup(change => change.Trace);
        var refused = Among([.. other.Changes.Where(change => change.Side != MergeSide.Here && change.Pick == MergePick.Here)]);
        foreach (var change in Changes)
            if (before[change.Trace].FirstOrDefault(was => was.Chosen && (was.Pick == MergePick.Parts || change.Like(was))) is { } chosen) change.Restore(chosen.Choice);
            else if (change is { Conflict: false, Side: MergeSide.Delta } && refused(change)) change.Take(MergePick.Here);
        Version++;
        return Changes.Count == other.Changes.Count && Changes.Zip(other.Changes).All(pair => pair.First.Like(pair.Second));
    }

    private protected virtual Func<MergeChange, bool> Among(IReadOnlyList<MergeChange> refused)
    {
        var traces = refused.Select(change => change.Trace).ToHashSet();
        return change => traces.Contains(change.Trace);
    }

    private protected bool AllHere => _changes.TrueForAll(change => change.Pick is MergePick.Here or MergePick.None);

    internal bool AllDelta => _changes.TrueForAll(change => change.Pick == MergePick.Delta && change.Verbatim);
}
