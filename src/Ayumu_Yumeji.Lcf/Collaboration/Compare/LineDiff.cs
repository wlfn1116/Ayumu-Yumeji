namespace Ayumu_Yumeji.Lcf;

public enum DiffKind { Same, Changed, Apart }

public readonly record struct DiffRow(int Left, int Right, DiffKind Kind);

public static class LineDiff
{
    private sealed class SameLine : IEqualityComparer<EventCommand>
    {
        public bool Equals(EventCommand? a, EventCommand? b) => a != null && b != null && a.Same(b);

        public int GetHashCode(EventCommand c)
        {
            var hash = new HashCode();
            hash.Add(c.Code);
            hash.Add(c.Indent);
            hash.AddBytes(c.RawText);
            foreach (int arg in c.Args) hash.Add(arg);
            return hash.ToHashCode();
        }
    }

    private static readonly SameLine Lines = new();

    public static List<DiffRow> Commands(ReadOnlySpan<EventCommand> left, ReadOnlySpan<EventCommand> right)
    {
        var rows = new List<DiffRow>();
        EventCommand[] mine = left.ToArray(), theirs = right.ToArray();
        int[] pairs = Pairs(mine, theirs, Lines);
        SettleOnCommands(mine, theirs, pairs);
        foreach (var (l, at, r, to, paired) in Stretches(pairs, theirs.Length))
        {
            Between(rows, l, r, [.. mine[l..at].Select(Kind)], [.. theirs[r..to].Select(Kind)]);
            if (paired) rows.Add(new(at, to, DiffKind.Same));
        }
        return rows;

        static (int, int) Kind(EventCommand c) => (c.Code, c.Indent);
    }

    internal static List<DiffRow> Rows(string[] left, string[] right)
    {
        var rows = new List<DiffRow>();
        foreach (var (l, at, r, to, paired) in Stretches(Pairs(left, right), right.Length))
        {
            var kind = at - l == to - r ? DiffKind.Changed : DiffKind.Apart;
            for (int k = 0; k < Math.Max(at - l, to - r); k++) rows.Add(new(l + k < at ? l + k : -1, r + k < to ? r + k : -1, kind));
            if (paired) rows.Add(new(at, to, DiffKind.Same));
        }
        return rows;
    }

    public static bool[] Holds(EventCommand[] lines, EventCommand[] other) => [.. Pairs(lines, other, Lines).Select(pair => pair >= 0)];

    internal static int[] Hashes(EventCommand[] lines) => [.. lines.Select(Lines.GetHashCode).Order()];

    internal static bool MayHold(int[] many, int[] few)
    {
        int at = 0, missing = 0;
        foreach (int hash in few)
        {
            while (at < many.Length && many[at] < hash) at++;
            if (at < many.Length && many[at] == hash) at++;
            else if (++missing * 4 >= few.Length) return false;
        }
        return true;
    }

    internal static int[] Pairs(string[] left, string[] right) => Pairs(left, right, StringComparer.Ordinal);

    private static void Between(List<DiffRow> rows, int leftFrom, int rightFrom, (int, int)[] left, (int, int)[] right)
    {
        foreach (var (l, at, r, to, paired) in Stretches(Pairs(left, right, EqualityComparer<(int, int)>.Default), right.Length))
        {
            for (int k = 0; k < Math.Max(at - l, to - r); k++)
                rows.Add(new(l + k < at ? leftFrom + l + k : -1, r + k < to ? rightFrom + r + k : -1, DiffKind.Apart));
            if (paired) rows.Add(new(leftFrom + at, rightFrom + to, DiffKind.Changed));
        }
    }

    private static IEnumerable<(int Left, int LeftEnd, int Right, int RightEnd, bool Paired)> Stretches(int[] pairs, int right)
    {
        int l = 0, r = 0;
        for (int at = 0; at <= pairs.Length; at++)
        {
            bool paired = at < pairs.Length;
            if (paired && pairs[at] < 0) continue;
            int to = paired ? pairs[at] : right;
            yield return (l, at, r, to, paired);
            (l, r) = (at + 1, to + 1);
        }
    }

    private static void SettleOnCommands(EventCommand[] left, EventCommand[] right, int[] pairs)
    {
        var back = new int[right.Length];
        Array.Fill(back, -1);
        for (int at = 0; at < pairs.Length; at++)
            if (pairs[at] >= 0) back[pairs[at]] = at;
        SettleOnCommands(right, back, pairs);
        SettleOnCommands(left, pairs, back);
    }

    private static void SettleOnCommands(EventCommand[] list, int[] pairs, int[] back)
    {
        for (int from = 0, end; from < list.Length; from = end + 1)
        {
            end = from;
            while (end < list.Length && pairs[end] < 0) end++;
            bool alone = end > from && (from == 0 ? 0 : pairs[from - 1] + 1) == (end == list.Length ? back.Length : pairs[end]);
            if (!alone) continue;
            int by = Slide(list, pairs, back.Length, from, end);
            for (int step = 0; step < Math.Abs(by); step++)
            {
                var (give, take) = by > 0 ? (end + step, from + step) : (from - 1 - step, end - 1 - step);
                (pairs[take], pairs[give]) = (pairs[give], -1);
                back[pairs[take]] = take;
            }
            end += Math.Max(by, 0);
        }
    }

    private static int Slide(EventCommand[] list, int[] pairs, int others, int from, int end)
    {
        int whole = IsWhole(list, from, end) ? 0 : int.MaxValue;
        bool forth = true, back = true;
        for (int by = 1; forth || back; by++)
        {
            forth = forth && end + by <= list.Length && pairs[end + by - 1] == pairs[end] + by - 1 && list[end + by - 1].Same(list[from + by - 1]);
            back = back && from - by >= 0 && pairs[from - by] >= 0 && pairs[from - by] == pairs[from - 1] - by + 1 && list[from - by].Same(list[end - by]);
            if (forth && IsWhole(list, from + by, end + by))
            {
                if (pairs[end + by - 1] + 1 != (end + by == list.Length ? others : pairs[end + by])) return by;
                if (whole == int.MaxValue) whole = by;
            }
            if (back && IsWhole(list, from - by, end - by))
            {
                if (pairs[from - by] != (from == by ? 0 : pairs[from - by - 1] + 1)) return -by;
                if (whole == int.MaxValue) whole = -by;
            }
        }
        return whole == int.MaxValue ? 0 : whole;
    }

    internal static bool IsWhole(EventCommand[] list, int from, int to)
    {
        if (CommandEdit.Continues(list[from].Code)) return false;
        int depth = list[from].Indent;
        for (int at = from; at < to; at++)
            if (list[at].Indent < depth) return false;
        return to == list.Length || list[to].Indent < depth || list[to].Indent == depth && !CommandEdit.Continues(list[to].Code) || CommandEdit.Head(list, to) < from;
    }

    private static int[] Pairs<T>(T[] left, T[] right, IEqualityComparer<T> same) where T : notnull
    {
        var ids = new Dictionary<T, int>(same);
        int Id(T line) => ids.TryGetValue(line, out int id) ? id : ids[line] = ids.Count;
        int[] a = [.. left.Select(Id)], b = [.. right.Select(Id)];
        var (inLeft, inRight) = (a.ToHashSet(), b.ToHashSet());
        int[] fromLeft = [.. Enumerable.Range(0, a.Length).Where(at => inRight.Contains(a[at]))], fromRight = [.. Enumerable.Range(0, b.Length).Where(at => inLeft.Contains(b[at]))];
        var pairs = new int[a.Length];
        Array.Fill(pairs, -1);
        Match([.. fromLeft.Select(at => a[at])], 0, [.. fromRight.Select(at => b[at])], 0, (l, r) => pairs[fromLeft[l]] = fromRight[r]);
        return pairs;
    }

    private static void Match(ReadOnlySpan<int> a, int from, ReadOnlySpan<int> b, int to, Action<int, int> pair)
    {
        while (a.Length > 0 && b.Length > 0 && a[0] == b[0])
        {
            pair(from++, to++);
            a = a[1..];
            b = b[1..];
        }
        while (a.Length > 0 && b.Length > 0 && a[^1] == b[^1])
        {
            pair(from + a.Length - 1, to + b.Length - 1);
            a = a[..^1];
            b = b[..^1];
        }
        if (a.Length == 0 || b.Length == 0) return;
        var (x, y) = MyersMiddle(a, b);
        Match(a[..x], from, b[..y], to, pair);
        Match(a[x..], from + x, b[y..], to + y, pair);
    }

    private static (int X, int Y) MyersMiddle(ReadOnlySpan<int> a, ReadOnlySpan<int> b)
    {
        int n = a.Length, m = b.Length, skew = n - m, most = (n + m + 1) / 2;
        bool odd = (skew & 1) != 0;
        int[] forth = new int[2 * most + 2], back = new int[2 * most + 2];
        for (int d = 0; ; d++)
        {
            for (int k = -d; k <= d; k += 2)
            {
                int x = Step(forth, most, d, k), y = x - k;
                while (x < n && y < m && a[x] == b[y]) (x, y) = (x + 1, y + 1);
                forth[most + k] = x;
                if (odd && Math.Abs(skew - k) < d && x + back[most + skew - k] >= n) return (x, y);
            }
            for (int k = -d; k <= d; k += 2)
            {
                int x = Step(back, most, d, k), y = x - k;
                while (x < n && y < m && a[n - 1 - x] == b[m - 1 - y]) (x, y) = (x + 1, y + 1);
                back[most + k] = x;
                if (!odd && Math.Abs(skew - k) <= d && x + forth[most + skew - k] >= n) return (n - x, m - y);
            }
        }
    }

    private static int Step(int[] furthest, int middle, int d, int k) =>
        k == -d || k != d && furthest[middle + k - 1] < furthest[middle + k + 1] ? d == 0 ? 0 : furthest[middle + k + 1] : furthest[middle + k - 1] + 1;
}
