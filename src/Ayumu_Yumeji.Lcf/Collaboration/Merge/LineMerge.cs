namespace Ayumu_Yumeji.Lcf;

public readonly record struct MergePlace(MergePart Part, int Was, int WasEnd, int Here, int HereEnd, int There, int ThereEnd, int Row, int RowEnd);

public abstract class LineMerge
{
    public IReadOnlyList<DiffRow> Rows { get; private protected set; } = [];
    public IReadOnlyList<MergePlace> Places { get; private protected set; } = [];
    public IEnumerable<MergePart> Parts => Places.Select(place => place.Part).Distinct();

    private protected HashSet<(bool Here, int Line)> Stood { get; } = [];

    public bool Adds(MergePlace place, int line, bool here) =>
        place.Part.Side == MergeSide.Both ? !Stood.Contains((here, line)) : here == (place.Part.Side == MergeSide.Here);
}

public abstract class LineMerge<T> : LineMerge
{
    private protected readonly record struct Stretch(int Was, int WasEnd, int Here, int HereEnd, int There, int ThereEnd, MergeSide? Side)
    {
        public Stretch Upto(Stretch next) => new(Was, next.WasEnd, Here, next.HereEnd, There, next.ThereEnd, Side);
    }

    private protected readonly record struct Lists(T[]? Was, T[] Here, T[] There, T[] Made, T[] Named);

    private protected abstract bool Same(T a, T b);

    private protected abstract List<DiffRow> Diff(ReadOnlySpan<T> left, ReadOnlySpan<T> right);

    private protected abstract string Name(Lists of, IReadOnlyList<Stretch> tied);

    private protected virtual bool Stands(T[] list, int from, int to) => to > from;

    private protected virtual bool HasContent(T line) => true;

    private protected virtual int Owner(T[] list, int line) => line;

    private protected virtual List<Stretch> Cut(Lists of)
    {
        if (of.Was == null) return Apart(of);
        var stretches = Stretches(of, of.Was);
        if (!AddsTwice(of, stretches)) return stretches;
        var shared = WithShared(of, of.Was);
        T[] was = [.. shared.Select(line => line.Line)];
        int[] places = [.. shared.Select(line => line.At), of.Was.Length];
        return Stretches(of with { Was = was }, was).ConvertAll(stretch => stretch with { Was = places[stretch.Was], WasEnd = places[stretch.WasEnd] });
    }

    private protected void Merge(string key, Lists of)
    {
        var stretches = Cut(of);
        int[] ties = Ties(stretches, of);
        var parts = new Dictionary<int, MergePart>();
        var names = new HashSet<string>();
        foreach (var tied in Enumerable.Range(0, stretches.Count).GroupBy(at => ties[at]))
        {
            var held = tied.Select(at => stretches[at]).ToList();
            bool both = held is [{ Side: MergeSide.Both or MergeSide.Unknown } one] && one.Was == one.WasEnd && Stands(of.Here, one.Here, one.HereEnd) && Stands(of.There, one.There, one.ThereEnd);
            string name = $"{key} {Name(of, held)}", own = name;
            for (int n = 2; !names.Add(own); n++) own = $"{name} {n}";
            parts[tied.Key] = new MergePart(own, MergePart.SideOf(held.Select(stretch => stretch.Side!.Value))!.Value, both);
        }
        (Rows, Places) = Laid(stretches, [.. ties.Select(tie => parts[tie])], of);
    }

    private protected MergeSide? SideOf(Lists of, int was, int wasEnd, int here, int hereEnd, int there, int thereEnd)
    {
        ReadOnlySpan<T> old = of.Was.AsSpan(was..wasEnd), mine = of.Here.AsSpan(here..hereEnd);
        return Same(mine, of.There.AsSpan(there..thereEnd)) ? null : MergePart.SideOf(!Same(old, mine), !Same(old, of.Made.AsSpan(there..thereEnd)));
    }

    private bool Same(ReadOnlySpan<T> a, ReadOnlySpan<T> b)
    {
        if (a.Length != b.Length) return false;
        for (int at = 0; at < a.Length; at++)
            if (!Same(a[at], b[at])) return false;
        return true;
    }

    private List<Stretch> Apart(Lists of)
    {
        var stretches = new List<Stretch>();
        var (l, r) = (0, 0);
        foreach (var row in Diff(of.Here, of.There).Append(new DiffRow(of.Here.Length, of.There.Length, DiffKind.Same)))
        {
            if (row.Kind != DiffKind.Same) continue;
            if (row.Left > l || row.Right > r) stretches.Add(new Stretch(0, 0, l, row.Left, r, row.Right, MergeSide.Unknown));
            (l, r) = (row.Left + 1, row.Right + 1);
        }
        return stretches;
    }

    private List<Stretch> Stretches(Lists of, T[] was)
    {
        var (inHere, inThere) = (Partners(was, of.Here), Partners(was, of.Made));
        var stretches = new List<Stretch>();
        int w = 0, h = 0, t = 0;
        for (int at = 0; at <= was.Length; at++)
        {
            bool end = at == was.Length;
            if (!end && !(inHere[at].Same && inThere[at].Same)) continue;
            var (here, there) = end ? (of.Here.Length, of.Made.Length) : (inHere[at].Line, inThere[at].Line);
            var whole = new Stretch(w, at, h, here, t, there, SideOf(of, w, at, h, here, t, there));
            if (whole.Side == MergeSide.Both && Pieces(of, whole, inHere, inThere) is { } pieces) stretches.AddRange(pieces);
            else if (whole.Side != null) stretches.Add(whole);
            (w, h, t) = (at + 1, here + 1, there + 1);
        }
        return stretches;
    }

    private bool AddsTwice(Lists of, List<Stretch> stretches)
    {
        var theirs = stretches.Where(stretch => stretch.Side != MergeSide.Here).SelectMany(stretch => of.There[stretch.There..stretch.ThereEnd], (stretch, line) => (stretch, line)).ToList();
        return stretches.Exists(stretch => stretch.Side != MergeSide.Delta && Array.Exists(of.Here[stretch.Here..stretch.HereEnd], line => HasContent(line) &&
            theirs.Exists(other => other.stretch != stretch && Same(other.line, line)) && Times(of.Here, line) == 1 && Times(of.There, line) == 1));
    }

    private int Times(T[] list, T line) => list.Count(other => Same(other, line));

    private List<(T Line, int At)> WithShared(Lists of, T[] was)
    {
        var shared = Diff(of.Here, of.There).FindAll(row => row.Kind == DiffKind.Same);
        T[] both = [.. shared.Select(row => of.Made[row.Right])];
        var (inHere, inThere, inBoth) = (Partners(was, of.Here), Partners(was, of.Made), Partners(was, both));
        var lines = new List<(T, int)>();
        int next = 0;
        for (int at = 0; at <= was.Length; at++)
        {
            int kept = Array.FindIndex(inBoth, at, partner => partner.Same), to = kept < 0 ? both.Length : inBoth[kept].Line;
            for (; next < to && (at == was.Length || kept == at || IsAfter(inHere[at], shared[next].Left) || IsAfter(inThere[at], shared[next].Right)); next++)
                if (Times(was, both[next]) == 0) lines.Add((both[next], at));
            if (at < was.Length) lines.Add((was[at], at));
            if (kept == at) next++;
        }
        return lines;

        static bool IsAfter((int Line, bool Same) partner, int line) => partner.Same && partner.Line > line;
    }

    private (int Line, bool Same)[] Partners(T[] was, T[] now)
    {
        var partners = new (int Line, bool Same)[was.Length];
        Array.Fill(partners, (-1, false));
        foreach (var row in Diff(was, now))
            if (row.Kind != DiffKind.Apart) partners[row.Left] = (row.Right, row.Kind == DiffKind.Same);
        return partners;
    }

    private List<Stretch>? Pieces(Lists of, Stretch whole, (int Line, bool Same)[] inHere, (int Line, bool Same)[] inThere)
    {
        var pieces = new List<Stretch>();
        var (w, h, t) = (whole.Was, whole.Here, whole.There);
        for (int at = whole.Was; at <= whole.WasEnd; at++)
        {
            bool end = at == whole.WasEnd;
            if (!end && (inHere[at].Line < 0 || inThere[at].Line < 0)) continue;
            var (here, there) = end ? (whole.HereEnd, whole.ThereEnd) : (inHere[at].Line, inThere[at].Line);
            if (!Add(w, at, h, here, t, there) || !end && !Add(at, at + 1, here, here + 1, there, there + 1)) return null;
            (w, h, t) = (at + 1, here + 1, there + 1);
        }
        return pieces;

        bool Add(int was, int wasEnd, int here, int hereEnd, int there, int thereEnd)
        {
            if (was == wasEnd && here == hereEnd && there == thereEnd) return true;
            var piece = new Stretch(was, wasEnd, here, hereEnd, there, thereEnd, SideOf(of, was, wasEnd, here, hereEnd, there, thereEnd));
            if (piece.Side == MergeSide.Both) return false;
            if (piece.Side == null) return true;
            if (pieces is [.., var last] && last.Side == piece.Side && last.WasEnd == was && last.HereEnd == here && last.ThereEnd == there) pieces[^1] = last.Upto(piece);
            else pieces.Add(piece);
            return true;
        }
    }

    private int[] Ties(List<Stretch> stretches, Lists of)
    {
        int[] root = [.. Enumerable.Range(0, stretches.Count)], hereOf = HereOf(stretches, of);
        var shared = new Dictionary<int, int>();
        Join(of.Was ?? [], stretch => (stretch.Was, stretch.WasEnd), line => line, []);
        Join(of.Here, stretch => (stretch.Here, stretch.HereEnd), line => line, shared);
        Join(of.There, stretch => (stretch.There, stretch.ThereEnd), line => hereOf[line], shared);
        return [.. root.Select((_, at) => Root(at))];

        int Root(int at) => root[at] == at ? at : root[at] = Root(root[at]);

        void Join(T[] list, Func<Stretch, (int From, int To)> range, Func<int, int> shown, Dictionary<int, int> owners)
        {
            for (int at = 0; at < stretches.Count; at++)
                for (var (line, to) = range(stretches[at]); line < to; line++)
                    if (shown(Owner(list, line)) is var owner && !owners.TryAdd(owner, at)) root[Root(owners[owner])] = Root(at);
        }
    }

    private static int[] HereOf(List<Stretch> stretches, Lists of)
    {
        var lines = new int[of.There.Length];
        int h = 0, t = 0;
        foreach (var stretch in stretches)
        {
            while (t < stretch.There) lines[t++] = h++;
            for (; t < stretch.ThereEnd; t++) lines[t] = ~t;
            h = stretch.HereEnd;
        }
        while (t < lines.Length) lines[t++] = h++;
        return lines;
    }

    private (List<DiffRow>, List<MergePlace>) Laid(List<Stretch> stretches, MergePart[] parts, Lists of)
    {
        var (rows, places) = (new List<DiffRow>(), new List<MergePlace>());
        int h = 0, t = 0;
        for (int at = 0; at <= stretches.Count; at++)
        {
            var (hereFrom, thereFrom) = at < stretches.Count ? (stretches[at].Here, stretches[at].There) : (of.Here.Length, of.There.Length);
            while (h < hereFrom && t < thereFrom) rows.Add(new(h++, t++, DiffKind.Same));
            if (at == stretches.Count) break;
            var stretch = stretches[at];
            int row = rows.Count;
            foreach (var (left, right, kind) in Diff(of.Here.AsSpan(stretch.Here..stretch.HereEnd), of.There.AsSpan(stretch.There..stretch.ThereEnd)))
                rows.Add(new(left < 0 ? -1 : stretch.Here + left, right < 0 ? -1 : stretch.There + right, kind));
            if (parts[at].Side == MergeSide.Both)
            {
                var was = of.Was![stretch.Was..stretch.WasEnd];
                Stood.UnionWith(Enumerable.Range(stretch.Here, stretch.HereEnd - stretch.Here).Where(line => Array.Exists(was, held => Same(held, of.Here[line]))).Select(line => (true, line)));
                Stood.UnionWith(Enumerable.Range(stretch.There, stretch.ThereEnd - stretch.There).Where(line => Array.Exists(was, held => Same(held, of.Made[line]))).Select(line => (false, line)));
            }
            places.Add(new(parts[at], stretch.Was, stretch.WasEnd, stretch.Here, stretch.HereEnd, stretch.There, stretch.ThereEnd, row, rows.Count));
            (h, t) = (stretch.HereEnd, stretch.ThereEnd);
        }
        return (rows, places);
    }

    internal T[] Result(T[] here, T[] there)
    {
        var result = new List<T>();
        int at = 0;
        foreach (var place in Places)
        {
            T[] mine = here[place.Here..place.HereEnd], theirs = there[place.There..place.ThereEnd];
            result.AddRange([.. here[at..place.Here], .. place.Part.Pick switch { MergePick.Delta => theirs, MergePick.Both => Joined(mine, theirs), _ => mine }]);
            at = place.HereEnd;
        }
        return [.. result, .. here[at..]];
    }

    private T[] Joined(T[] mine, T[] theirs)
    {
        int start = 0, end = 0, most = Math.Min(mine.Length, theirs.Length);
        for (int at = 1; at <= most && Same(mine[at - 1], theirs[at - 1]); at++)
            if (Splits(mine, at) && Splits(theirs, at)) start = at;
        for (int at = 1; at <= most - start && Same(mine[^at], theirs[^at]); at++)
            if (Splits(mine[start..], mine.Length - start - at) && Splits(theirs[start..], theirs.Length - start - at)) end = at;
        return [.. mine[..^end], .. theirs[start..]];
    }

    private bool Splits(T[] list, int at) => (at == 0 || Stands(list, 0, at)) && (at == list.Length || Stands(list, at, list.Length));
}
