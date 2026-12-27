namespace Ayumu_Yumeji.Lcf;

internal sealed record PageSide(string Print, IReadOnlyList<(string Key, object Value)> Facts, int Conditions, EventCommand[]? Commands)
{
    private const double Identical = 2, BothEmpty = 0.2;

    public EventCommand[]? Named { get; init; } = Commands;

    public static PageSide Known(string print) => new(print, [], 0, null);

    public static PageSide Of(EventPage page) => new(DeltaFolder.Hash(page.Contents()), PageFacts.Of(page), PageFacts.Conditions, EventCommand.Ended(page.Commands));

    public double Likeness(PageSide other)
    {
        if (Print == other.Print) return Identical;
        if (Commands == null || other.Commands == null) return 0;
        int lines = Commands.Length + other.Commands.Length - 2, shared = Shared(other);
        double facts = Facts.Zip(other.Facts).Count(pair => pair.First.Equals(pair.Second)) / (double)Facts.Count;
        return 0.3 * facts + (lines > 0 ? 0.7 * 2 * shared / lines : BothEmpty);
    }

    private int Shared(PageSide other) => LineDiff.Holds(Commands!, other.Commands!).Count(held => held) - 1;

    public bool HasConditionsOf(PageSide other) => Facts.Take(Conditions).SequenceEqual(other.Facts.Take(Conditions));

    public bool Replaces(PageSide was) => Commands is { Length: > 1 } && was.Commands is { Length: > 1 } && !HasConditionsOf(was) && Shared(was) == 0;
}

public sealed class PageSlot
{
    internal PageSlot(int here, int there, MergePart? whole = null, IReadOnlyDictionary<string, MergePart>? facts = null, CommandMerge? commands = null)
    {
        (Here, There, Whole, Facts, Commands) = (here, there, whole, facts ?? new Dictionary<string, MergePart>(), commands);
        Parts = whole != null ? [whole] : [.. Facts.Values, .. commands?.Parts ?? []];
    }

    public int Here { get; }
    public int There { get; }
    public MergePart? Whole { get; }
    public IReadOnlyDictionary<string, MergePart> Facts { get; }
    public CommandMerge? Commands { get; }
    public IReadOnlyList<MergePart> Parts { get; }

    internal static PageSlot Of(string key, int h, int t, PageSide? was, PageSide here, PageSide there, PageSide made, MergeSide unclear)
    {
        if (here.Print == there.Print) return new PageSlot(h, t);
        if (was is { Commands: null }) was = null;
        var facts = new Dictionary<string, MergePart>();
        for (int at = 0; at < here.Facts.Count; at++)
        {
            var (fact, mine) = here.Facts[at];
            if (mine.Equals(there.Facts[at].Value)) continue;
            var side = was == null ? unclear : MergePart.SideOf(!was.Facts[at].Value.Equals(mine), !was.Facts[at].Value.Equals(made.Facts[at].Value));
            if (side is { } by) facts[fact] = new MergePart($"{key} {fact}", by);
        }
        return new PageSlot(h, t, null, facts, new CommandMerge(key, was?.Commands, here.Commands!, there.Commands!, made.Commands!, made.Named!));
    }

    internal (T Own, T Other) Pages<T>(IReadOnlyList<T> here, IReadOnlyList<T> there, MergePick by) =>
        by == MergePick.Here ? (here[Here], there[There]) : (there[There], here[Here]);

    internal EventPage Mixed(EventPage page, EventPage theirs)
    {
        foreach (var (fact, part) in Facts)
            if (part.Pick == MergePick.Delta) PageFacts.Copy(theirs, page, Enum.Parse<PageFact>(fact));
        page.Commands = Commands!.Result(EventCommand.Ended(page.Commands), EventCommand.Ended(theirs.Commands));
        return page;
    }
}

public sealed class PageMerge
{
    private const double AlikeEnough = 0.5;

    private readonly record struct Together(PageSide? Was, int Here, int There);

    private readonly IReadOnlyList<PageSide> _here, _there, _made;
    private readonly MergeSide _unclear;
    private readonly Dictionary<(string, string), double> _likeness = [];

    public IReadOnlyList<PageSlot> Slots { get; }

    internal PageMerge(IReadOnlyList<PageSide>? was, IReadOnlyList<PageSide> here, IReadOnlyList<PageSide> there, IReadOnlyList<PageSide> made)
    {
        (_here, _there, _made, _unclear) = (here, there, made, was == null ? MergeSide.Unknown : MergeSide.Both);
        var seen = here.Concat(made).DistinctBy(page => page.Print).ToDictionary(page => page.Print);
        Slots = [.. (was == null ? Added(0..here.Count, 0..there.Count, byBoth: false)
            : Laid([.. was.Select(page => seen.GetValueOrDefault(page.Print, page))], 0..was.Count, 0..here.Count, 0..there.Count)).Select(Slot)];
    }

    private Together[] Laid(IReadOnlyList<PageSide> was, Range old, Range here, Range there)
    {
        int[] inHere = Partners(was, _here, old, here, added: false), inThere = Partners(was, _made, old, there, added: false);
        Together[] order = [.. InOrder(was, old, here, there, inHere, inThere)];
        return OnBoth(was, old, here, there, inHere, inThere, order) is not var (at, h, t) ? order
            : [.. Laid(was, old.Start..at, here.Start..h, there.Start..t), new(null, h, t), .. Laid(was, at..old.End, (h + 1)..here.End, (t + 1)..there.End)];
    }

    private IEnumerable<Together> InOrder(IReadOnlyList<PageSide> was, Range old, Range mine, Range theirs, int[] inHere, int[] inThere)
    {
        int h = mine.Start.Value, t = theirs.Start.Value;
        for (int at = 0; at <= inHere.Length; at++)
        {
            var (here, there) = at == inHere.Length ? (mine.End.Value, theirs.End.Value) : (inHere[at], inThere[at]);
            foreach (var pages in Added(h..Math.Max(h, here), t..Math.Max(t, there), byBoth: true)) yield return pages;
            if (at == inHere.Length) yield break;
            if (here >= 0 || there >= 0)
                foreach (var pages in Matched(was[old.Start.Value + at], here, there)) yield return pages;
            (h, t) = (Math.Max(h, here + 1), Math.Max(t, there + 1));
        }
    }

    private Together[] Matched(PageSide was, int here, int there)
    {
        if (here < 0 || there < 0 || was.Print == _here[here].Print || was.Print == _made[there].Print) return [new(was, here, there)];
        return (_here[here].Replaces(was), _made[there].Replaces(was)) switch
        {
            (true, false) => [new(null, here, -1), new(was, -1, there)],
            (false, true) => [new(was, here, -1), new(null, -1, there)],
            _ => [new(was, here, there)],
        };
    }

    private (int At, int Here, int There)? OnBoth(IReadOnlyList<PageSide> was, Range old, Range here, Range there, int[] inHere, int[] inThere, Together[] order)
    {
        var known = was.Select(page => page.Print).ToHashSet();
        int[] theirNew = New(_made, there);
        var apart = New(_here, here).SelectMany(h => theirNew.Where(t => Place(inHere, h) != Place(inThere, t) && IsLike(_here[h], _there[t])), (h, t) => (h, t)).ToList();
        if (apart.Count == 0) return null;
        PageSide[] before = [.. was.Take(old)], mine = [.. _here.Take(here)], theirs = [.. _made.Take(there)];
        var (hereAround, thereAround) = (Around(before, mine), Around(before, theirs));
        var met = order.Where(pages => pages is { Here: >= 0, There: >= 0 } && !known.Contains(_here[pages.Here].Print) && !known.Contains(_made[pages.There].Print)).ToList();
        double most = hereAround(0, -1) + thereAround(0, -1) + met.Sum(Alike);
        (int, int, int)? found = null;
        foreach (var (h, t) in apart)
        {
            double likeness = Likeness(_here[h], _there[t]) + met.Where(pages => (pages.Here - h) * (pages.There - t) > 0).Sum(Alike);
            for (int at = 0; at <= inHere.Length; at++)
            {
                double worth = likeness + hereAround(at, h - here.Start.Value) + thereAround(at, t - there.Start.Value);
                if (worth > most) (most, found) = (worth, (old.Start.Value + at, h, t));
            }
        }
        return found;

        double Alike(Together pages) => Likeness(_here[pages.Here], _there[pages.There]);

        int[] New(IReadOnlyList<PageSide> pages, Range among) => [.. Enumerable.Range(among.Start.Value, among.End.Value - among.Start.Value).Where(page => !known.Contains(pages[page].Print))];
    }

    private Func<int, int, double> Around(PageSide[] was, PageSide[] pages)
    {
        double[,] front = Worth([.. was.Reverse()], [.. pages.Reverse()], added: false).Best, back = Worth(was, pages, added: false).Best;
        return (at, page) => (page < 0 ? 0 : front[was.Length - at, pages.Length - page]) + back[at, page + 1];
    }

    private double Likeness(PageSide one, PageSide other)
    {
        if (!_likeness.TryGetValue((one.Print, other.Print), out double likeness)) _likeness[(one.Print, other.Print)] = likeness = one.Likeness(other);
        return likeness;
    }

    private bool IsLike(PageSide one, PageSide other) => one.HasConditionsOf(other) && Likeness(one, other) >= AlikeEnough;

    private static (int At, bool Paired) Place(int[] partners, int page) => Array.IndexOf(partners, page) is >= 0 and var at ? (at, true)
        : (Array.FindIndex(partners, partner => partner > page) is >= 0 and var next ? next : partners.Length, false);

    private IEnumerable<Together> Added(Range here, Range there, bool byBoth)
    {
        int[] pairs = Partners(_here, _there, here, there, byBoth);
        int t = there.Start.Value;
        for (int h = here.Start.Value; h <= here.End.Value; h++)
        {
            bool end = h == here.End.Value;
            int to = end ? there.End.Value : pairs[h - here.Start.Value];
            if (to < 0)
            {
                yield return new(null, h, -1);
                continue;
            }
            while (t < to) yield return new(null, -1, t++);
            if (!end) yield return new(null, h, t++);
        }
    }

    private int[] Partners(IReadOnlyList<PageSide> left, IReadOnlyList<PageSide> right, Range lefts, Range rights, bool added)
    {
        int from = lefts.Start.Value, l = from, lEnd = lefts.End.Value, r = rights.Start.Value, rEnd = rights.End.Value;
        var pairs = new int[lEnd - l];
        Array.Fill(pairs, -1);
        while (l < lEnd && r < rEnd && left[l].Print == right[r].Print) pairs[l++ - from] = r++;
        while (l < lEnd && r < rEnd && left[lEnd - 1].Print == right[rEnd - 1].Print) pairs[--lEnd - from] = --rEnd;
        foreach (var (a, b) in Best([.. left.Skip(l).Take(lEnd - l)], [.. right.Skip(r).Take(rEnd - r)], added)) pairs[l - from + a] = r + b;
        return pairs;
    }

    private IEnumerable<(int Left, int Right)> Best(PageSide[] left, PageSide[] right, bool added)
    {
        var (alike, best) = Worth(left, right, added);
        for (int l = 0, r = 0; l < left.Length && r < right.Length;)
            if (alike[l, r] + best[l + 1, r + 1] >= best[l, r]) yield return (l++, r++);
            else if (best[l + 1, r] >= best[l, r]) l++;
            else r++;
    }

    private (double[,] Alike, double[,] Best) Worth(PageSide[] left, PageSide[] right, bool added)
    {
        const double paired = 0.01;
        var alike = new double[left.Length, right.Length];
        var best = new double[left.Length + 1, right.Length + 1];
        for (int l = left.Length - 1; l >= 0; l--)
            for (int r = right.Length - 1; r >= 0; r--)
            {
                alike[l, r] = added && !IsLike(left[l], right[r]) ? double.NegativeInfinity : Likeness(left[l], right[r]) + paired;
                best[l, r] = Math.Max(alike[l, r] + best[l + 1, r + 1], Math.Max(best[l + 1, r], best[l, r + 1]));
            }
        return (alike, best);
    }

    private PageSlot Slot(Together pages)
    {
        var (was, h, t) = pages;
        string key = $"page {(h < 0 ? "" : h + 1)}/{(t < 0 ? "" : t + 1)}";
        if (h < 0 || t < 0)
        {
            bool byHere = was == null ? h >= 0 : h < 0 || was.Print != _here[h].Print, byDelta = was == null ? t >= 0 : t < 0 || was.Print != _made[t].Print;
            return new PageSlot(h, t, new MergePart(key, _unclear == MergeSide.Unknown ? _unclear : MergePart.SideOf(byHere, byDelta)!.Value));
        }
        return PageSlot.Of(key, h, t, was, _here[h], _there[t], _made[t], _unclear);
    }

    internal IEnumerable<(PageSlot Slot, MergePick From)> Kept()
    {
        foreach (var slot in Slots)
        {
            bool delta = slot.Parts.Count > 0 && slot.Parts.All(part => part.Pick == MergePick.Delta);
            if ((delta ? slot.There : slot.Here) >= 0)
                yield return (slot, delta ? MergePick.Delta : slot.Parts.Any(part => part.Pick is MergePick.Delta or MergePick.Both) ? MergePick.Parts : MergePick.Here);
        }
    }

    internal IEnumerable<T> Result<T>(Func<int, T> mine, Func<int, T> theirs, Func<PageSlot, T, T, T> mixed) => Kept().Select(kept => kept.From switch
    {
        MergePick.Delta => theirs(kept.Slot.There),
        MergePick.Parts => mixed(kept.Slot, mine(kept.Slot.Here), theirs(kept.Slot.There)),
        _ => mine(kept.Slot.Here),
    });
}
