namespace Ayumu_Yumeji.Lcf;

public sealed partial class MapGraph
{
    public Guard[] Guards { get; private init; } = [Guard.None];
    public int[] Ids { get; private init; } = [];
    public string[] Names { get; private init; } = [];
    public (int Events, int Width, int Height)[] Sizes { get; private init; } = [];
    public int[] Chipsets { get; private init; } = [];
    public int[] Folders { get; private init; } = [];
    public int[] TreeOrder { get; private init; } = [];
    public int[] TreeDepth { get; private init; } = [];
    public (int X, int Y)[] Arrivals { get; private init; } = [];
    public int[] VariableTeleports { get; private init; } = [];
    public MapPair[] Pairs { get; private set; } = [];
    public int[] Distances { get; private set; } = [];
    public int[] Before { get; private set; } = [];
    public int[] Groups { get; private init; } = [];
    public int[] GroupSizes { get; private set; } = [];
    public int Start { get; private init; } = -1;
    public int Center { get; private set; } = -1;
    public int Farthest { get; private set; }
    public int Reached { get; private set; }
    public int Unlinked { get; private set; }
    private string[] _labels = [];
    private bool[] _debugRooms = [];
    private Dictionary<int, int> _nodes = [];
    private int[] _first = [], _near = [];
    private Lead[][] _leadsFrom = [], _leadsInto = [];

    public int Count => Ids.Length;

    public int NodeOf(int map) => _nodes.GetValueOrDefault(map, -1);

    public ReadOnlySpan<int> PairsOf(int node) => _near.AsSpan(_first[node], _first[node + 1] - _first[node]);

    public int Degree(int node) => _first[node + 1] - _first[node];

    public bool Linked(int node)
    {
        foreach (int p in PairsOf(node))
            if (Pairs[p].Any) return true;
        return false;
    }

    public string Label(int node) => _labels[node];

    public string Caption(int node) => Names[node].Length > 0 ? Names[node] : _labels[node];

    private static MapWay Grouped(WayTeleport[] teleports, Guard[] guards) =>
        teleports.Length == 0 ? default : new MapWay(teleports.Sum(t => t.Times), teleports.Min(t => t.Kind(guards)), teleports);

    public MapLeads LeadsOf(int map) => NodeOf(map) is >= 0 and int node ? MapLeads.Make(map, Guards, _leadsFrom[node], _leadsInto[node]) : MapLeads.None;

    public MapGraph Keeping(Func<WayTeleport, bool> keep)
    {
        MapWay Kept(MapWay way) => way.Any ? Grouped([.. way.Teleports.Where(keep)], Guards) : way;
        var kept = (MapGraph)MemberwiseClone();
        kept.Pairs = [.. Pairs.Select(pair => pair with { Forth = Kept(pair.Forth), Back = Kept(pair.Back) })];
        kept.SetCenter(Center);
        return kept;
    }

    public void SetCenter(int node)
    {
        if (node >= Count) node = -1;
        var (distances, before) = (new int[Count], new int[Count]);
        (Farthest, Reached) = Walk(node, distances, before);
        (Distances, Before, Center) = (distances, before, node);
    }

    public void SetMarks(IEnumerable<int> debugRooms, int center)
    {
        var rooms = new bool[Count];
        foreach (int map in debugRooms)
            if (NodeOf(map) is >= 0 and int node) rooms[node] = true;
        _debugRooms = rooms;
        SetCenter(center);
    }

    public (int Farthest, int Reached) Walk(int from, int[] distances, int[] before, bool[]? open = null)
    {
        Array.Fill(distances, -1);
        Array.Fill(before, -1);
        if (from < 0) return (0, 0);
        var queue = new Queue<int>();
        queue.Enqueue(from);
        distances[from] = 0;
        int farthest = 0, reached = 1;
        while (queue.Count > 0)
        {
            int node = queue.Dequeue();
            foreach (int p in PairsOf(node))
            {
                int other = Pairs[p].Other(node);
                if (distances[other] >= 0 || !Leads(p, node, open)) continue;
                distances[other] = distances[node] + 1;
                before[other] = node;
                farthest = distances[other];
                reached++;
                queue.Enqueue(other);
            }
        }
        return (farthest, reached);
    }

    public bool Leads(int pair, int node, bool[]? open) =>
        !_debugRooms[Pairs[pair].Other(node)] && (open == null ? Pairs[pair].From(node).Any : open[2 * pair + (node == Pairs[pair].A ? 0 : 1)]);

    public int[]? Route(int from, int to, bool[]? open = null)
    {
        if (from < 0 || to < 0 || from >= Count || to >= Count) return null;
        int[] distances = Distances, before = Before;
        if (from != Center || open != null)
        {
            (distances, before) = (new int[Count], new int[Count]);
            Walk(from, distances, before, open);
        }
        if (distances[to] < 0) return null;
        var route = new int[distances[to] + 1];
        for (int node = to, i = route.Length - 1; i >= 0; node = before[node], i--) route[i] = node;
        return route;
    }

    public MapWay Way(int from, int to)
    {
        foreach (int p in PairsOf(from))
            if (Pairs[p].Other(from) == to) return Pairs[p].From(from);
        return default;
    }

    public bool Holds(WayTeleport teleport, IPageState state) =>
        !teleport.Several && (teleport.Guard == 0 || Guards[teleport.Guard].Checkable && Guards[teleport.Guard].Holds(state));

    public bool[] Open(IPageState state)
    {
        var open = new bool[Pairs.Length * 2];
        var holds = new Dictionary<int, bool>();
        bool Known(WayTeleport teleport)
        {
            if (teleport.Several) return false;
            if (!holds.TryGetValue(teleport.Guard, out bool known))
                holds[teleport.Guard] = known = Holds(teleport, state);
            return known;
        }
        for (int p = 0; p < Pairs.Length; p++)
        {
            if (Pairs[p].Forth.Any) open[2 * p] = Array.Exists(Pairs[p].Forth.Teleports, Known);
            if (Pairs[p].Back.Any) open[2 * p + 1] = Array.Exists(Pairs[p].Back.Teleports, Known);
        }
        return open;
    }

    public WayTeleport Easiest(MapWay way, IPageState? state) => Ranked(way, state).First();

    public IEnumerable<WayTeleport> Ranked(MapWay way, IPageState? state) => way.Teleports.OrderBy(teleport => Cost(Guards, teleport.Guard, teleport.Several, state));

    internal static long Cost(Guard[] guards, int guardNumber, bool several, IPageState? state)
    {
        var guard = guards[guardNumber];
        return guard.Size + (guard.Checkable ? 0 : 1L << 20) + (several ? 1L << 30 : 0)
             + (guard.Never || state != null && (several || !guard.Checkable || !guard.Holds(state)) ? 1L << 40 : 0);
    }

    private void Group()
    {
        int count = Count;
        var group = new int[count];
        Array.Fill(group, -1);
        var members = new List<List<int>>();
        var stack = new Stack<int>();
        int unlinked = 0;
        for (int seed = 0; seed < count; seed++)
        {
            if (group[seed] >= 0) continue;
            if (Degree(seed) == 0)
            {
                unlinked++;
                continue;
            }
            var found = new List<int>();
            group[seed] = members.Count;
            stack.Push(seed);
            while (stack.Count > 0)
            {
                int node = stack.Pop();
                found.Add(node);
                foreach (int p in PairsOf(node))
                {
                    int other = Pairs[p].Other(node);
                    if (group[other] >= 0) continue;
                    group[other] = members.Count;
                    stack.Push(other);
                }
            }
            members.Add(found);
        }
        int[] order = [.. Enumerable.Range(0, members.Count).OrderByDescending(g => members[g].Count).ThenBy(g => members[g].Min())];
        var sizes = new int[order.Length];
        for (int rank = 0; rank < order.Length; rank++)
        {
            sizes[rank] = members[order[rank]].Count;
            foreach (int node in members[order[rank]]) Groups[node] = rank;
        }
        for (int node = 0; node < count; node++)
            if (group[node] < 0) Groups[node] = -1;
        (GroupSizes, Unlinked) = (sizes, unlinked);
    }
}
