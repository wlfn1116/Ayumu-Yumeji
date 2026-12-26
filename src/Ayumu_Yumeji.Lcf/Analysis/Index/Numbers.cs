namespace Ayumu_Yumeji.Lcf;

public class Numbers
{
    internal static int MostRuns { get; set; } = AnalysisLimits.Default.NumberRuns;
    private (int From, int To)[] _runs = [];
    private bool _perhaps;

    public bool Anything { get; private set; }
    public IReadOnlyList<(int From, int To)> Runs => _runs;

    public long Size
    {
        get
        {
            long size = 0;
            foreach (var (from, to) in _runs) size += (long)to - from + 1;
            return size;
        }
    }

    public IEnumerable<int> All()
    {
        foreach (var (from, to) in _runs)
            for (long number = from; number <= to; number++) yield return (int)number;
    }

    public static Numbers Any() => new() { Anything = true };

    public static Numbers Of(int from, int to) => new() { _runs = [(Math.Min(from, to), Math.Max(from, to))] };

    public static Numbers Perhaps(int number) => new() { _runs = [(number, number)], _perhaps = true };

    internal sealed class Rolled : Numbers
    {
        public CommandPlace At { get; }

        public int Variable { get; }

        public Rolled(int from, int to, CommandPlace at, int variable)
        {
            (At, Variable) = (at, variable);
            Add(from, to);
        }
    }

    public Numbers Copy() => new() { Anything = Anything, _runs = _runs, _perhaps = _perhaps };

    public bool Single(out int number)
    {
        bool single = !Anything && !_perhaps && _runs.Length == 1 && _runs[0].From == _runs[0].To;
        number = single ? _runs[0].From : 0;
        return single;
    }

    public bool Contains(int number)
    {
        if (Anything) return true;
        foreach (var (from, to) in _runs)
            if (number <= to) return from <= number;
        return false;
    }

    public bool Add(int from, int to)
    {
        if (Anything) return false;
        if (from > to) (from, to) = (to, from);
        int first = 0;
        while (first < _runs.Length && (long)_runs[first].To + 1 < from) first++;
        if (first < _runs.Length && _runs[first].From <= from && to <= _runs[first].To) return false;
        int last = first;
        while (last < _runs.Length && _runs[last].From <= (long)to + 1)
        {
            (from, to) = (Math.Min(from, _runs[last].From), Math.Max(to, _runs[last].To));
            last++;
        }
        _runs = [.. _runs.AsSpan(0, first), (from, to), .. _runs.AsSpan(last)];
        if (_runs.Length > MostRuns) _runs = [(_runs[0].From, _runs[^1].To)];
        return true;
    }

    public bool Add(Numbers other)
    {
        if (Anything || ReferenceEquals(other, this)) return false;
        if (other.Anything)
        {
            (Anything, _runs) = (true, []);
            return true;
        }
        bool added = false;
        _perhaps |= other._perhaps;
        foreach (var (from, to) in other._runs) added |= Add(from, to);
        return added;
    }
}
