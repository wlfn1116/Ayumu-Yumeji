namespace Ayumu_Yumeji.Lcf;

public sealed partial class MapGraph
{
    private sealed class Reaching
    {
        private readonly MapGraph _graph;
        private readonly GameIndex _index;
        private readonly Queue<int> _queue = new();
        private readonly HashSet<int> _running, _free;
        private readonly int[] _commons;
        private readonly MapLink[] _links;
        private readonly VariableTeleport[] _teleports;
        private readonly int _onDefeat, _afterDefeat;
        private int _found;

        public bool[] Reached { get; }
        public List<CommandPlace> Unsure { get; } = [];
        public int[] RunsAnywhere { get; private set; } = [];
        public Holdings Holdings { get; }

        public Reaching(MapGraph graph, GameSnapshot game, GameIndex index, int mostPointed)
        {
            (_graph, _index, Reached) = (graph, index, new bool[graph.Count]);
            _links = [.. index.Links.Where(link => link.At.Map == 0 && Happens(link.Guard))];
            _teleports = [.. index.VariableTeleports.Where(teleport => teleport.At.Map == 0 && Happens(teleport.Guard))];
            _commons = [.. game.Database.CommonEvents.Keys];
            _running = [.. game.Database.CommonEvents.Values.Where(e => e.Trigger is 3 or 4).Select(e => e.Id)];
            _free = [.. _running];
            (_onDefeat, _afterDefeat) = Defeat(game.Database);
            FreeBattleCalls([.. index.BattleCalls, _onDefeat]);
            _running.UnionWith(index.BattleCalls);
            Holdings = new Holdings(index, Runs, mostPointed);
            foreach (var teleport in index.VariableTeleports)
                if (teleport.Maps == null) Holdings.Of(teleport.Variable);
            foreach (var called in index.CalledTeleports)
                if (called.Maps == null) Holdings.Of(called.Variable);
        }

        private static (int Common, int Map) Defeat(DatabaseView db)
        {
            var def = LcfSchema.Struct(DbSections.Battle.Struct);
            if (!db.Is2003 || LcfIO.Readable(() => LcfIO.ReadStruct(db.Parts.GetValueOrDefault(DbSections.Battle.Chunk))) is not { } battle) return default;
            int Of(string key) => LcfValue.Int(battle, def.Field(key)!, true);
            return Of("death_handler") == 0 ? default : (Of("death_event"), Of("death_teleport") != 0 ? Of("death_teleport_id") : 0);
        }

        private void FreeBattleCalls(IEnumerable<int> first)
        {
            var callees = new Dictionary<int, List<int>>();
            foreach (var (common, calls) in _index.CommonEventCalls)
                foreach (var call in calls)
                    if (call.At.InCommonEvent)
                    {
                        if (!callees.TryGetValue(call.At.Event, out var list)) callees[call.At.Event] = list = [];
                        list.Add(common);
                    }
            var battle = new Stack<int>(first);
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

        private bool Happens(int guard) => !_index.Guards[guard].Never;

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
            foreach (int map in _graph.MapsIn(maps)) Reach(map);
        }

        private void RunCalled()
        {
            for (bool more = true; more;)
            {
                more = false;
                foreach (var (common, calls) in _index.CommonEventCalls)
                    if (!_running.Contains(common) && calls.Exists(call => Runs(call.At) && call.Op != Use.Skipped)) more |= _running.Add(common);
            }
        }

        private void RunPicked()
        {
            if (!_index.PickedCalls.Exists(call => call.RunsEvents && Runs(call.At))) return;
            _running.UnionWith(_commons);
            _free.UnionWith(_commons);
        }

        private bool Free(CommandPlace at) => at.Map != 0 || _free.Contains(at.Event);

        public List<(int Common, Numbers Maps)> FromAnywhere()
        {
            var found = new List<(int Common, Numbers Maps)>();
            foreach (var link in _links)
                if (RunsAnywhere.Contains(link.At.Event)) found.Add((link.At.Event, Numbers.Of(link.ToMap, link.ToMap)));
            foreach (var teleport in _teleports)
                if (RunsAnywhere.Contains(teleport.At.Event) && Free(teleport.At)) found.Add((teleport.At.Event, teleport.Maps ?? Holdings.Of(teleport.Variable)));
            foreach (var called in _index.CalledTeleports)
                if (called.Call.Map == 0 && RunsAnywhere.Contains(called.Call.Event) && Free(called.Call) && Happens(called.Guard))
                    found.Add((called.Through > 0 ? called.Through : called.Call.Event, called.Maps ?? Holdings.Of(called.Variable)));
            return found;
        }

        public void Run(CancellationToken cancel)
        {
            var onMaps = _index.VariableTeleports.Where(teleport => teleport.At.Map > 0 && Happens(teleport.Guard)).ToLookup(teleport => teleport.At.Map);
            RunCalled();
            RunsAnywhere = [.. _running.Order()];
            _running.Add(_onDefeat);
            if (_graph.Start >= 0) Reach(_graph.Ids[_graph.Start]);
            foreach (int map in _index.PointMaps) Reach(map);
            Reach(_afterDefeat);
            for (int before = -1; before != _found + _running.Count;)
            {
                cancel.ThrowIfCancellationRequested();
                before = _found + _running.Count;
                RunCalled();
                RunPicked();
                Holdings.Settle();
                Unsure.Clear();
                foreach (var call in _index.PickedCalls)
                    if (call.Teleports && Runs(call.At)) Unsure.Add(call.At);
                foreach (var link in _links)
                    if (_running.Contains(link.At.Event)) Reach(link.ToMap);
                foreach (var teleport in _teleports)
                    if (Free(teleport.At)) Follow(teleport.At, teleport.Maps, teleport.Variable);
                foreach (var called in _index.CalledTeleports)
                    if (Runs(called.Call) && Free(called.Call) && Happens(called.Guard)) Follow(called.At, called.Maps, called.Variable);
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
