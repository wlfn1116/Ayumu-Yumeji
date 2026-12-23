namespace Ayumu_Yumeji.Lcf;

internal sealed class GuardTable
{
    private readonly List<Guard> _guards = [Guard.None];
    private readonly Dictionary<Guard, int> _ids = new(Same.Instance) { [Guard.None] = 0 };

    public Guard this[int id] => _guards[id];

    public int Id(Guard guard)
    {
        if (!guard.Any && !guard.Odds.Chance) return 0;
        if (_ids.TryGetValue(guard, out int id)) return id;
        _ids[guard] = id = _guards.Count;
        _guards.Add(guard);
        return id;
    }

    public Guard[] ToArray() => [.. _guards];

    private sealed class Same : IEqualityComparer<Guard>
    {
        public static readonly Same Instance = new();

        public bool Equals(Guard? a, Guard? b) => a == null || b == null ? a == b : a.Same(b);

        public int GetHashCode(Guard guard)
        {
            var hash = new HashCode();
            hash.Add(guard.Odds);
            foreach (var need in guard.Needs) hash.Add(need);
            foreach (var page in guard.Unless)
            {
                hash.Add(page.Length);
                foreach (var need in page) hash.Add(need);
            }
            return hash.ToHashCode();
        }
    }
}
