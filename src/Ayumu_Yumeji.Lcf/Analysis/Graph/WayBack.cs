namespace Ayumu_Yumeji.Lcf;

internal sealed class WayBack
{
    private const int Ends = 1, HeldTeleport = 2, PickedEvent = 4, PickedCommand = 8;

    private readonly record struct Strand(int Map, int Does, int Others);

    private readonly MapGraph _graph;
    private readonly GameIndex _index;
    private readonly Func<int, Map?> _load;
    private readonly CommonEffects _effects;
    private readonly string? _fromAnywhere;
    private readonly bool[] _debug;
    private readonly int?[] _does;
    private readonly string?[] _cause;
    private readonly int[] _outFirst, _out, _anywhere, _component, _mark, _first, _queue;
    private readonly int _hub;
    private readonly Dictionary<int, Strand?> _stranded = [];
    private readonly Dictionary<int, int> _reachable = [];
    private int _stamp;

    public WayBack(GameSnapshot game, GameIndex index, MapGraph graph, IEnumerable<int> debugRooms, Func<int, Map?> load)
    {
        (_graph, _index, _load) = (graph, index, load);
        int count = graph.Count;
        _hub = count;
        _debug = new bool[count];
        foreach (int map in debugRooms)
            if (graph.NodeOf(map) is >= 0 and int node) _debug[node] = true;
        _does = new int?[count];
        (_mark, _first, _queue) = (new int[count], new int[count], new int[count]);
        var commons = game.Database.CommonEvents;
        _effects = new CommonEffects(commons, Effect);

        _outFirst = new int[count + 1];
        var to = new List<int>();
        for (int node = 0; node < count; node++)
        {
            _outFirst[node] = to.Count;
            foreach (int p in graph.PairsOf(node))
            {
                var pair = graph.Pairs[p];
                if (pair.From(node).Any && !_debug[pair.Other(node)]) to.Add(pair.Other(node));
            }
        }
        _outFirst[count] = to.Count;
        _out = [.. to];

        _cause = new string?[count];
        var anywhere = new List<int>();
        void Anywhere(int map, string how)
        {
            if (graph.NodeOf(map) is not (>= 0 and int node) || _debug[node] || _cause[node] != null) return;
            _cause[node] = how;
            anywhere.Add(node);
        }
        foreach (var (common, maps) in graph.FromAnywhere)
            foreach (int map in graph.MapsIn(maps)) Anywhere(map, _effects.Label(common));
        foreach (int map in index.PointMaps) Anywhere(map, "Teleport or Escape");
        _anywhere = [.. anywhere];
        _component = Components();

        string? Which(int effect, int common) => common > 0 ? $"{_effects.Label(common)} {Text(effect)}" : null;
        string? Doing(int effect) => Which(effect, Array.Find(graph.RunsAnywhere, id => commons.TryGetValue(id, out var common) && Array.Exists(common.Commands, command => Effect(command) == effect)));
        _fromAnywhere = Doing(Ends) ?? Which(HeldTeleport, graph.FromAnywhere.Find(way => way.Maps.Anything).Common) ?? Doing(PickedEvent) ?? Doing(PickedCommand);
    }

    private static int Effect(EventCommand command) =>
        command.Code is Cmd.GameOver or Cmd.ReturnToTitle or Cmd.ExitGame ? Ends
        : PickedCall.Of(command, default) is not { } call ? 0
        : command.Code == Cmd.CallEvent ? PickedEvent
        : call.RunsEvents || call.Teleports ? PickedCommand : 0;

    private static string Text(int does) =>
        (does & Ends) != 0 ? "can end the game"
        : (does & HeldTeleport) != 0 ? "has a teleport to a place held in variables"
        : (does & PickedEvent) != 0 ? "calls an event picked by a variable"
        : "calls a command whose numbers come from variables";

    private int Degree(int node) => node == _hub ? _anywhere.Length : _outFirst[node + 1] - _outFirst[node] + 1;

    private int Neighbor(int node, int at) =>
        node == _hub ? _anywhere[at] : at < _outFirst[node + 1] - _outFirst[node] ? _out[_outFirst[node] + at] : _hub;

    private int[] Components()
    {
        int total = _hub + 1, counter = 0, made = 0;
        var (order, low, component, next) = (new int[total], new int[total], new int[total], new int[total]);
        Array.Fill(order, -1);
        Array.Fill(component, -1);
        var (open, calls) = (new Stack<int>(), new Stack<int>());
        for (int root = 0; root < total; root++)
        {
            if (order[root] >= 0) continue;
            order[root] = low[root] = counter++;
            open.Push(root);
            calls.Push(root);
            while (calls.Count > 0)
            {
                int node = calls.Peek();
                if (next[node] < Degree(node))
                {
                    int other = Neighbor(node, next[node]++);
                    if (order[other] < 0)
                    {
                        order[other] = low[other] = counter++;
                        open.Push(other);
                        calls.Push(other);
                    }
                    else if (component[other] < 0) low[node] = Math.Min(low[node], order[other]);
                    continue;
                }
                calls.Pop();
                if (calls.Count > 0) low[calls.Peek()] = Math.Min(low[calls.Peek()], low[node]);
                if (low[node] != order[node]) continue;
                for (int member = -1; member != node; )
                {
                    member = open.Pop();
                    component[member] = made;
                }
                made++;
            }
        }
        return component;
    }

    public (ProblemKind Kind, Func<Func<int, string>, string> What)? Judge(int fromMap, int toMap)
    {
        int from = _graph.NodeOf(fromMap), to = _graph.NodeOf(toMap);
        if (from < 0 || to < 0 || _debug[from] || _debug[to] || !_index.Reads(toMap) || _graph.Way(to, from).Any) return null;
        return _component[from] == _component[to] ? Another(from, to) : Stranded(from, to);
    }

    private (ProblemKind, Func<Func<int, string>, string>)? Another(int from, int to)
    {
        int step = Find(to, from, false);
        bool anywhere = step < 0;
        if (anywhere) step = Find(to, from, true);
        if (step < 0) return null;
        var (a, b, via) = (_graph.Ids[from], _graph.Ids[to], _graph.Ids[step]);
        string cause = _cause[step] ?? "";
        return (ProblemKind.OneWay, label => $"Leads to {label(b)}, which has no teleport back to {label(a)}, but the player can " +
            (anywhere ? $"get from anywhere to {label(via)} with {cause}." : $"return through {label(via)}."));
    }

    private int Find(int start, int goal, bool anywhere)
    {
        _stamp++;
        int head = 0, tail = 0;
        void Seed(int node, int first)
        {
            if (_mark[node] == _stamp) return;
            (_mark[node], _first[node], _queue[tail++]) = (_stamp, first, node);
        }
        if (anywhere)
            foreach (int node in _anywhere) Seed(node, node);
        else
        {
            _mark[start] = _stamp;
            for (int at = _outFirst[start]; at < _outFirst[start + 1]; at++) Seed(_out[at], _out[at]);
        }
        while (head < tail)
        {
            int node = _queue[head++];
            if (node == goal) return _first[node];
            for (int at = _outFirst[node]; at < _outFirst[node + 1]; at++) Seed(_out[at], _first[node]);
        }
        return -1;
    }

    private List<int> Reach(int start)
    {
        _stamp++;
        var order = new List<int>();
        void Visit(int node)
        {
            if (_mark[node] == _stamp) return;
            _mark[node] = _stamp;
            order.Add(node);
        }
        Visit(start);
        foreach (int node in _anywhere) Visit(node);
        for (int i = 0; i < order.Count; i++)
            for (int at = _outFirst[order[i]]; at < _outFirst[order[i] + 1]; at++) Visit(_out[at]);
        return order;
    }

    private int Does(int node)
    {
        if (_does[node] is { } known) return known;
        var pages = _load(_graph.Ids[node])?.Events.Values.SelectMany(ev => ev.Pages) ?? [];
        int does = pages.SelectMany(page => _effects.In(page.Commands)).Aggregate(0, (all, found) => all | found.Flags);
        _does[node] = does;
        return does;
    }

    private Strand? Stranding(int start)
    {
        var reached = Reach(start);
        if (reached.Exists(node => !_index.Reads(_graph.Ids[node]))) return null;
        foreach (int node in reached)
            if (_graph.VariableTeleports[node] > 0) return new Strand(node, HeldTeleport, 0);
        var strand = new Strand(-1, 0, reached.Count - 1);
        foreach (int node in reached)
        {
            int does = Does(node);
            if ((does & Ends) != 0) return new Strand(node, Ends, 0);
            if (does != 0 && strand.Map < 0) strand = new Strand(node, does, 0);
        }
        return strand;
    }

    private int Reachable(int node)
    {
        if (!_reachable.TryGetValue(node, out int count)) _reachable[node] = count = Reach(node).Count;
        return count;
    }

    private (ProblemKind, Func<Func<int, string>, string>)? Stranded(int from, int to)
    {
        if (!_stranded.TryGetValue(to, out var known)) _stranded[to] = known = Stranding(to);
        if (known is not { } strand) return null;
        var (a, b) = (_graph.Ids[from], _graph.Ids[to]);
        (ProblemKind, Func<Func<int, string>, string>) But(Func<Func<int, string>, string> text) =>
            (ProblemKind.OneWay, label => $"Leads to {label(b)}, which has no way back to {label(a)}, but {text(label)}.");
        if (strand.Map >= 0)
        {
            int where = _graph.Ids[strand.Map];
            return But(label => strand.Does == Ends ? $"the game ends on {label(where)}" : $"{label(where)} {Text(strand.Does)}");
        }
        if (strand.Others > 0 && (strand.Others + 1) * 2 >= Reachable(from)) return But(_ => $"from there the player can still reach {Words.Counted(strand.Others, "other map")}");
        if (_fromAnywhere != null) return But(_ => _fromAnywhere);
        return (ProblemKind.DeadEnd, label => $"Leads to {label(b)}, and from there no way leads back to {label(a)} or ends the game" +
            (strand.Others > 0 ? $"; the player can only reach {Words.Counted(strand.Others, "other map")} from there." : "."));
    }
}
