using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;

namespace Ayumu_Yumeji.Lcf;

public sealed partial class MapGraph
{
    private sealed class Links
    {
        private readonly GameSnapshot _game;
        private readonly GameIndex _index;
        private readonly Dictionary<int, int> _nodes;
        private readonly int _mostTargets = AnalysisLimits.Current.Targets;
        private readonly GuardTable _guards = new();
        private readonly Dictionary<(int, int), int> _joined = [];
        private readonly Dictionary<int, (int Variable, CommandPlace Set)[]> _setOnce = [];
        private readonly Dictionary<int, (int Low, int High)?> _rolls = [];
        private readonly Dictionary<int, Callers> _callers = [];
        private readonly Dictionary<(int From, int To), List<WayTeleport>> _ways = [];
        private readonly Dictionary<(int Node, int X, int Y), int> _landings = [];
        public readonly List<Lead>?[] From, Into;

        private sealed record Callers(List<(CommandPlace Call, int Guard)> OncePerMap, List<(CommandPlace Call, int Guard)> All);

        public Guard[] Guards => _guards.ToArray();

        public Links(GameSnapshot game, GameIndex index, Dictionary<int, int> nodes)
        {
            (_game, _index, _nodes, From, Into) = (game, index, nodes, new List<Lead>?[nodes.Count], new List<Lead>?[nodes.Count]);
            foreach (var guard in index.Guards.AsSpan(1)) _guards.Id(guard);
            foreach (var link in index.Links)
                if (link.At.Map > 0 && nodes.TryGetValue(link.At.Map, out int from)) AddOnMap(link, from);
            foreach (var teleport in index.VariableTeleports)
                if (!teleport.At.InCommonEvent && Drawn(teleport.Maps)) Spread(teleport.At, 0, teleport.Maps, teleport.Guard, teleport.X, teleport.Y);
            foreach (var link in index.Links)
                if (link.At.Map == 0 && nodes.TryGetValue(link.ToMap, out int to)) AddCalled(link, to);
            foreach (var called in index.CalledTeleports)
                if (called.Call.Map > 0 && Drawn(called.Maps))
                    Spread(called.Call, called.At.InCommonEvent ? called.At.Event : 0, called.Maps, called.Guard, called.X, called.Y);
        }

        private bool Drawn([NotNullWhen(true)] Numbers? maps) => maps is { Anything: false } && maps.Size <= _mostTargets;

        private void AddOnMap(MapLink link, int from)
        {
            int to = _nodes.GetValueOrDefault(link.ToMap, -1), guard = Visit(link.Guard, link.At.Map);
            AddLead(to, new Lead(link.At, link.ToMap, link.ToX, link.ToY, guard, false, link.X, link.Y));
            if (link.At.Map != link.ToMap && to >= 0) Add(from, to, new WayTeleport(link.At, link.X, link.Y, 0, guard, false), link.ToX, link.ToY);
        }

        private void AddCalled(MapLink link, int to)
        {
            var callers = CallersOf(link.At.Event);
            foreach (var (call, guard) in callers.OncePerMap)
                if (call.Map != link.ToMap) Add(_nodes[call.Map], to, new WayTeleport(call, -1, -1, link.At.Event, Visit(Join(guard, link.Guard), call.Map), false), link.ToX, link.ToY);
            foreach (var (call, guard) in callers.All)
                AddLead(to, new Lead(call, link.ToMap, link.ToX, link.ToY, Visit(Join(guard, link.Guard), call.Map), false));
        }

        private void Spread(CommandPlace at, int through, Numbers maps, int way, int toX, int toY)
        {
            if (!_nodes.TryGetValue(at.Map, out int from)) return;
            int guard = Visit(way, at.Map);
            bool several = maps.Size - (maps.Contains(at.Map) ? 1 : 0) > 1 && !_guards[guard].Odds.Chance;
            foreach (var (first, last) in maps.Runs)
                for (int map = first; map <= last; map++)
                {
                    if (map == at.Map || !_nodes.TryGetValue(map, out int to)) continue;
                    Add(from, to, new WayTeleport(at, -1, -1, through, guard, several), toX, toY);
                    AddLead(to, new Lead(at, map, toX, toY, guard, several));
                }
        }

        private void AddLead(int to, Lead lead)
        {
            if (_nodes.TryGetValue(lead.At.Map, out int from)) (From[from] ??= []).Add(lead);
            if (to >= 0) (Into[to] ??= []).Add(lead);
        }

        private void Add(int from, int to, WayTeleport teleport, int toX, int toY)
        {
            if (toX >= 0 && toY >= 0) _landings[(to, toX, toY)] = _landings.GetValueOrDefault((to, toX, toY)) + 1;
            if (!_ways.TryGetValue((from, to), out var way)) _ways[(from, to)] = way = [];
            foreach (ref var known in CollectionsMarshal.AsSpan(way))
            {
                if (known.Guard != teleport.Guard || known.Several != teleport.Several) continue;
                known = known with { Times = known.Times + 1 };
                return;
            }
            way.Add(teleport);
        }

        private int Join(int a, int b) =>
            a == 0 ? b : b == 0 || a == b ? a
            : _joined.TryGetValue((a, b), out int id) ? id : _joined[(a, b)] = _guards.Id(Guard.Both(_guards[a], _guards[b]));

        private int Visit(int guard, int map)
        {
            var found = _guards[guard];
            if (!_setOnce.TryGetValue(guard, out var variables)) _setOnce[guard] = variables = SetOnce(found);
            foreach (var (variable, at) in variables)
            {
                if (at.Map != map) continue;
                if (!_rolls.TryGetValue(variable, out var roll)) _rolls[variable] = roll = VisitRoll(at, variable);
                if (roll is var (low, high) && found.PerVisit(variable, low, high) is { } rolled) found = rolled;
            }
            return found == _guards[guard] ? guard : _guards.Id(found);
        }

        private (int Variable, CommandPlace Set)[] SetOnce(Guard guard)
        {
            var found = new List<(int Variable, CommandPlace Set)>();
            foreach (var need in guard.Needs)
                if (need.Kind == NeedKind.Variable && !found.Exists(known => known.Variable == need.Id) && _index.OnlySet(need.Id) is { } set) found.Add((need.Id, set));
            return [.. found];
        }

        private (int Low, int High)? VisitRoll(CommandPlace set, int variable) =>
            LcfIO.Readable(() => _game.LoadMap(set.Map))?.Events.GetValueOrDefault(set.Event) is { Pages: [{ Trigger: EventPage.Parallel, Condition.Flags: 0 } page] }
            && page.Commands is [{ Code: Cmd.Variable } roll, .. var others]
            && Array.Find(others, c => !c.TurnsOrTests) is { Code: Cmd.EraseEvent, Indent: 0 }
            && roll.Arg(0) == 0 && roll.Arg(1) == variable && roll.Arg(3) == 0 && roll.Arg(4) == 3 && roll.Arg(6) > roll.Arg(5)
                ? (roll.Arg(5), roll.Arg(6)) : null;

        private Callers CallersOf(int commonEvent)
        {
            if (_callers.TryGetValue(commonEvent, out var known)) return known;
            var calls = new Dictionary<CommandPlace, List<int>>();
            var reached = new Dictionary<int, List<int>> { [commonEvent] = [0] };
            var queue = new Queue<(int Common, int Guard)>([(commonEvent, 0)]);
            while (queue.TryDequeue(out var next))
            {
                if (!_index.CommonEventCalls.TryGetValue(next.Common, out var uses)) continue;
                foreach (var use in uses)
                {
                    int guard = Join(Math.Max(0, use.Value), next.Guard);
                    if (use.At.InCommonEvent)
                    {
                        if (Adds(reached, use.At.Event, guard)) queue.Enqueue((use.At.Event, guard));
                    }
                    else if (_nodes.ContainsKey(use.At.Map)) Adds(calls, use.At, guard);
                }
            }
            List<(CommandPlace Call, int Guard)> all = [.. calls.SelectMany(call => call.Value, (call, guard) => (call.Key, guard))];
            return _callers[commonEvent] = new Callers([.. all.DistinctBy(way => (way.Call.Map, way.Guard)).OrderBy(way => way.Call)], all);
        }

        private bool Adds<T>(Dictionary<T, List<int>> ways, T to, int guard) where T : notnull
        {
            if (!ways.TryGetValue(to, out var known)) ways[to] = known = [];
            if (known.Exists(way => _guards[way].Covers(_guards[guard]))) return false;
            known.RemoveAll(way => _guards[guard].Covers(_guards[way]));
            known.Add(guard);
            return true;
        }

        public MapPair[] Pairs(Guard[] guards)
        {
            var pairs = new Dictionary<(int A, int B), MapPair>();
            foreach (var ((from, to), teleports) in _ways)
            {
                var way = Grouped([.. teleports], guards);
                var key = from < to ? (from, to) : (to, from);
                var pair = pairs.GetValueOrDefault(key, new MapPair(key.Item1, key.Item2, default, default));
                pairs[key] = from < to ? pair with { Forth = way } : pair with { Back = way };
            }
            return [.. pairs.Values.OrderBy(p => p.A).ThenBy(p => p.B)];
        }

        public int[] Undrawn()
        {
            int[] counts = new int[_nodes.Count];
            foreach (var teleport in _index.VariableTeleports)
                if (!teleport.At.InCommonEvent && !Drawn(teleport.Maps)) Count(teleport.At.Map);
            foreach (var called in _index.CalledTeleports)
                if (called.Call.Map > 0 && !Drawn(called.Maps)) Count(called.Call.Map);
            return counts;

            void Count(int map)
            {
                if (_nodes.TryGetValue(map, out int node)) counts[node]++;
            }
        }

        public (int X, int Y)[] Arrivals(TreeView tree, int start)
        {
            var arrivals = new (int X, int Y)[_nodes.Count];
            Array.Fill(arrivals, (-1, -1));
            int[] most = new int[_nodes.Count];
            TakeMost(_landings);
            var own = new Dictionary<(int Node, int X, int Y), int>();
            foreach (var link in _index.Links)
                if (link.At.Map == link.ToMap && _nodes.TryGetValue(link.ToMap, out int node) && most[node] == 0)
                    own[(node, link.ToX, link.ToY)] = own.GetValueOrDefault((node, link.ToX, link.ToY)) + 1;
            TakeMost(own);
            if (start >= 0) arrivals[start] = (tree.StartX, tree.StartY);
            return arrivals;

            void TakeMost(Dictionary<(int Node, int X, int Y), int> landings)
            {
                foreach (var ((node, x, y), landed) in landings.OrderBy(l => l.Key))
                    if (landed > most[node]) (most[node], arrivals[node]) = (landed, (x, y));
            }
        }
    }
}
