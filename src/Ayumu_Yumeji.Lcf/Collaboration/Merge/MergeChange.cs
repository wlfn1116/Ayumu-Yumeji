namespace Ayumu_Yumeji.Lcf;

public enum MergeSide { Here, Delta, Both, Unknown }

public enum MergePick { None, Here, Delta, Both, Parts }

public enum MergeStanding { None, Open, Rejected, LeftBefore, Accepted, Combined }

public readonly record struct MergeProblem(string Text, params int[] Events)
{
    public MergeChange? Change { get; init; }
    public PageSlot? Slot { get; init; }
}

internal readonly record struct MergeChoice(MergePick Pick, IReadOnlyDictionary<string, MergePick>? Parts = null)
{
    public bool Same(MergeChoice other) => Pick == other.Pick && (Parts ?? NoParts).ToHashSet().SetEquals(other.Parts ?? NoParts);

    private static readonly Dictionary<string, MergePick> NoParts = [];
}

public sealed class MergePart(string key, MergeSide side, bool offersBoth = false)
{
    public string Key { get; } = key;
    public MergeSide Side { get; } = side;
    public bool OffersBoth { get; } = offersBoth;
    public MergePick Pick { get; internal set; }

    internal MergePick Own => Side switch { MergeSide.Here => MergePick.Here, MergeSide.Delta => MergePick.Delta, _ => MergePick.None };

    internal bool Brings(MergePick by) => Brings(Side, Pick, by);

    internal static bool Brings(MergeSide side, MergePick pick, MergePick by) =>
        (pick == by || pick == MergePick.Both) && (side == MergeSide.Both || side == (by == MergePick.Here ? MergeSide.Here : MergeSide.Delta));

    internal static MergeSide? SideOf(bool byHere, bool byDelta) => byHere ? byDelta ? MergeSide.Both : MergeSide.Here : byDelta ? MergeSide.Delta : null;

    internal static MergeSide? SideOf(IEnumerable<MergeSide> sides) => sides.Distinct().ToList() switch { [] => null, [var one] => one, _ => MergeSide.Both };
}

public abstract class MergeChange(MergeSide side, bool conflict, string why)
{
    private readonly MergePick _first = First(side, conflict);
    private IReadOnlyList<MergePart>? _parts;

    public MergeSide Side { get; } = side;
    public bool Conflict { get; } = conflict;
    public string Why { get; } = why;
    public MergePick Pick { get; private set; } = First(side, conflict);
    public bool LeftBefore { get; private set; }
    public bool AsksAgain { get; init; }
    public virtual (int X, int Y)? Square => null;
    internal abstract string Key { get; }
    internal virtual string Trace => Key;
    internal virtual IEnumerable<string> Marks => [Key];
    internal virtual bool Verbatim => true;

    public IReadOnlyList<MergePart> Parts
    {
        get
        {
            if (_parts == null) Hold([.. Cut()]);
            return _parts!;
        }
    }

    private protected void Hold(IReadOnlyList<MergePart> parts)
    {
        _parts = parts;
        Spread();
    }

    private protected virtual IEnumerable<MergePart> Cut() => [];

    private static MergePick First(MergeSide side, bool conflict) =>
        conflict ? MergePick.None : side switch { MergeSide.Here => MergePick.Here, MergeSide.Both => MergePick.Parts, _ => MergePick.Delta };

    private IEnumerable<MergePart> Turned => Pick == MergePick.Parts ? Parts.Where(part => part.Pick != part.Own) : [];

    internal bool Chosen => Pick != Start || Turned.Any();

    internal MergePick Start => LeftBefore ? MergePick.Here : _first;

    internal bool Strays => Mixed || Start != MergePick.None && Pick != Start;

    public int OpenParts => Pick == MergePick.Parts ? Parts.Count(part => part.Pick == MergePick.None) : 0;

    public bool Open => Pick == MergePick.None || OpenParts > 0;

    public bool ByPart => Parts.Count > 1 || Parts is [{ OffersBoth: true }];

    internal bool Brings(MergePick by) => MergePart.Brings(Side, Pick, by);

    internal bool Clashes => Conflict || Side == MergeSide.Both && Parts.Any(part => part.Own == MergePick.None);

    public bool Combines => Side == MergeSide.Both && ByPart && Parts.Any(part => part.Own != MergePick.None);

    public bool Mixed => Pick == MergePick.Parts && (!Combines || Parts.Any(part => part.Own != MergePick.None && part.Pick != part.Own));

    public virtual bool Offers(MergePick pick) => pick is MergePick.Here or MergePick.Delta || pick == MergePick.Parts && Combines;

    public MergeStanding Standing => Open ? MergeStanding.Open : Pick switch
    {
        MergePick.Here => LeftBefore ? MergeStanding.LeftBefore : MergeStanding.Rejected,
        MergePick.Delta => MergeStanding.Accepted,
        _ => MergeStanding.Combined,
    };

    internal void Take(MergePick pick)
    {
        Pick = pick;
        if (_parts != null) Spread();
    }

    private void Spread()
    {
        foreach (var part in _parts!)
            part.Pick = Pick switch { MergePick.Here or MergePick.Delta => Pick, MergePick.Parts => part.Own, _ => MergePick.None };
    }

    internal void Take(IEnumerable<MergePart> parts, MergePick pick)
    {
        if (Pick is MergePick.None or MergePick.Both) Take(MergePick.Parts);
        foreach (var part in parts) part.Pick = pick;
        Settle();
    }

    internal void TakeRest(MergePick pick)
    {
        if (OpenParts > 0) Take(Parts.Where(part => part.Pick == MergePick.None).ToList(), pick);
        else Take(pick);
    }

    private void Settle() =>
        Pick = Parts.All(part => part.Pick == MergePick.Here) ? MergePick.Here : Parts.All(part => part.Pick == MergePick.Delta) ? MergePick.Delta : MergePick.Parts;

    internal virtual bool Like(MergeChange other) =>
        (Trace, Side, Conflict, Square) == (other.Trace, other.Side, other.Conflict, other.Square) &&
        (!Conflict || Parts.Select(part => (part.Key, part.Side)).SequenceEqual(other.Parts.Select(part => (part.Key, part.Side))));

    internal MergeChoice Choice => new(Pick, Pick == MergePick.Parts ? Turned.ToDictionary(part => part.Key, part => part.Pick) : null);

    internal void Restore(MergeChoice choice)
    {
        if (choice.Parts is not { } parts)
        {
            Take(choice.Pick);
            return;
        }
        if (Parts.Count == 0) return;
        Take(MergePick.Parts);
        foreach (var part in Parts)
            if (parts.TryGetValue(part.Key, out var pick)) part.Pick = pick;
        Settle();
    }

    internal void LeaveOut()
    {
        LeftBefore = true;
        Take(MergePick.Here);
    }
}
