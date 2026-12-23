using System.Diagnostics;

namespace Ayumu_Yumeji.Lcf;

public sealed class RouteSearch
{
    public const int DryRounds = 100, MostEver = 10000;

    private readonly MapGraph _graph;
    private readonly int _from, _to;
    private readonly bool[]? _open;
    private readonly int[] _used, _cost, _before;
    private readonly PriorityQueue<int, long> _queue = new();
    private int _dry;

    public List<int[]> Found { get; } = [];
    public int Wanted { get; set; }
    public bool Dry { get; private set; }
    public bool Done => Dry || Found.Count >= (Wanted > 0 ? Math.Min(Wanted, MostEver) : MostEver);

    public RouteSearch(MapGraph graph, int from, int to, int wanted, bool[]? open = null)
    {
        (_graph, _from, _to, Wanted, _open) = (graph, from, to, wanted, open);
        (_used, _cost, _before) = (new int[graph.Count], new int[graph.Count], new int[graph.Count]);
        if (from != to && graph.Route(from, to, open) is { } shortest)
        {
            Found.Add(shortest);
            Use(shortest);
        }
        else Dry = true;
    }

    public bool Step(TimeSpan time)
    {
        int had = Found.Count;
        long end = Stopwatch.GetTimestamp() + (long)(time.TotalSeconds * Stopwatch.Frequency);
        while (!Done && Stopwatch.GetTimestamp() < end) Round();
        return Found.Count > had;
    }

    private void Use(int[] route)
    {
        for (int i = 1; i + 1 < route.Length; i++) _used[route[i]]++;
    }

    private void Round()
    {
        int count = _graph.Count;
        Array.Fill(_cost, int.MaxValue);
        _cost[_from] = 0;
        _queue.Clear();
        _queue.Enqueue(_from, _from);
        while (_queue.TryDequeue(out int node, out long key))
        {
            if (key != (long)_cost[node] * count + node) continue;
            if (node == _to) break;
            foreach (int p in _graph.PairsOf(node))
            {
                int other = _graph.Pairs[p].Other(node);
                if (!_graph.Leads(p, node, _open)) continue;
                int reach = _cost[node] + 1 + (other == _to ? 0 : _used[other]);
                if (reach >= _cost[other]) continue;
                _cost[other] = reach;
                _before[other] = node;
                _queue.Enqueue(other, (long)reach * count + other);
            }
        }
        if (_cost[_to] == int.MaxValue)
        {
            Dry = true;
            return;
        }
        int length = 1;
        for (int node = _to; node != _from; node = _before[node]) length++;
        var route = new int[length];
        for (int node = _to, i = length - 1; i >= 0; i--)
        {
            route[i] = node;
            if (i > 0) node = _before[node];
        }
        Use(route);
        if (Found.Exists(known => Within(known, route)))
        {
            if (++_dry >= DryRounds) Dry = true;
            return;
        }
        Found.Add(route);
        _dry = 0;
    }

    private static bool Within(int[] known, int[] route)
    {
        int at = 0;
        foreach (int node in route)
            if (at < known.Length && known[at] == node) at++;
        return at == known.Length;
    }
}
