namespace Ayumu_Yumeji.Lcf;

public sealed partial class MapGraph
{
    private sealed class Reaching
    {
        private readonly MapGraph _graph;
        private readonly GameIndex _index;
        private readonly Queue<int> _queue = new();
        private readonly HashSet<int> _running, _free;
        private int _found;

        public bool[] Reached { get; }
        public List<CommandPlace> Unsure { get; } = [];
        public Holdings Holdings { get; }

        public Reaching(MapGraph graph, GameSnapshot game, GameIndex index, int mostPointed)
        {
            (_graph, _index, Reached) = (graph, index, new bool[graph.Count]);
            _running = [.. game.Database.CommonEvents.Values.Where(e => e.Trigger is 3 or 4).Select(e => e.Id)];
            _free = [.. _running];
            FreeBattleCalls();
            _running.UnionWith(index.BattleCalls);
            Holdings = new Holdings(index, Runs, mostPointed);
            foreach (var teleport in index.VariableTeleports)
                if (teleport.Maps == null) Holdings.Of(teleport.Variable);
            foreach (var called in index.CalledTeleports)
                if (called.Maps == null) Holdings.Of(called.Variable);
        }

        private void FreeBattleCalls()
        {
            var callees = new Dictionary<int, List<int>>();
            foreach (var (common, calls) in _index.CommonEventCalls)
                foreach (var call in calls)
                    if (call.At.InCommonEvent)
                    {
                        if (!callees.TryGetValue(call.At.Event, out var list)) callees[call.At.Event] = list = [];
                        list.Add(common);
                    }
            var battle = new Stack<int>(_index.BattleCalls);
            while (battle.TryPop(out int common))
                if (_free.Add(common) && callees.TryGetValue(common, out var called))
                    foreach (int next in called) battle.Push(next);
        }

        private bool Runs(CommandPlace at) => at.Map switch
        {
            < 0 => true,
            0 => _running.Contains(at.Event),
            int map => _graph.NodeOf(map) is >= 0 and int node && Reached[node],
        };

        private void Reach(int map)
        {
            if (_graph.NodeOf(map) is not (>= 0 and int node) || Reached[node]) return;
            (Reached[node], _found) = (true, _found + 1);
            _queue.Enqueue(node);
        }

        private void Follow(CommandPlace at, Numbers? held, int variable)
        {
            var maps = held ?? Holdings.Of(variable);
            if (maps.Anything)
            {
                Unsure.Add(at);
                return;
            }
            foreach (var (from, to) in maps.Runs)
                if ((long)to - from < _graph.Count)
                    for (long map = Math.Max(from, 1); map <= to; map++) Reach((int)map);
                else
                    foreach (int map in _graph.Ids)
                        if (from <= map && map <= to) Reach(map);
        }

        private void RunCalled()
        {
            for (bool more = true; more;)
            {
                more = false;
                foreach (var (common, calls) in _index.CommonEventCalls)
                    if (!_running.Contains(common) && calls.Exists(call => Runs(call.At))) more |= _running.Add(common);
            }
        }

        public void Run(CancellationToken cancel)
        {
            var onMaps = _index.VariableTeleports.Where(teleport => teleport.At.Map > 0).ToLookup(teleport => teleport.At.Map);
            var inCommons = _index.VariableTeleports.Where(teleport => teleport.At.Map == 0 && _free.Contains(teleport.At.Event)).ToList();
            var links = _index.Links.Where(link => link.At.Map == 0).ToList();
            if (_graph.Start >= 0) Reach(_graph.Ids[_graph.Start]);
            foreach (int map in _index.PointMaps) Reach(map);
            for (int before = -1; before != _found + _running.Count;)
            {
                cancel.ThrowIfCancellationRequested();
                before = _found + _running.Count;
                RunCalled();
                Holdings.Settle();
                Unsure.Clear();
                foreach (var link in links)
                    if (_running.Contains(link.At.Event)) Reach(link.ToMap);
                foreach (var teleport in inCommons) Follow(teleport.At, teleport.Maps, teleport.Variable);
                foreach (var called in _index.CalledTeleports)
                    if (Runs(called.Call)) Follow(called.At, called.Maps, called.Variable);
                for (int node = 0; node < Reached.Length; node++)
                    if (Reached[node]) _queue.Enqueue(node);
                while (_queue.TryDequeue(out int node))
                {
                    foreach (int p in _graph.PairsOf(node))
                        if (_graph.Pairs[p].From(node).Any) Reach(_graph.Ids[_graph.Pairs[p].Other(node)]);
                    foreach (var teleport in onMaps[_graph.Ids[node]]) Follow(teleport.At, teleport.Maps, teleport.Variable);
                }
            }
        }
    }
}
