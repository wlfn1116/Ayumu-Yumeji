using System.Runtime.InteropServices;

namespace Ayumu_Yumeji.Lcf;

public sealed partial class GameIndex
{
    private sealed class Switched(int[] switches, CommandWrites[] own, IReadOnlyCollection<(int Event, int Page)> pages)
    {
        public readonly int[] Switches = switches;
        public readonly CommandWrites[] Own = own;
        public readonly IReadOnlyCollection<(int Event, int Page)> Pages = pages;
        public CommandWrites[]? Parts = pages.Count == 0 ? own : null;
    }

    private sealed partial class Part
    {
        private CommandWrites Writes(int first, int last)
        {
            var all = new CommandWrites();
            for (int i = first; i <= last; i++)
                if (_list[i].Code is Cmd.Label or Cmd.JumpToLabel)
                {
                    all.Any = true;
                    return all;
                }
            var own = CommandWrites.Of(_list.AsSpan(first, last - first + 1));
            all.Add(own);
            var pages = new Queue<(int Event, int Page)>(own.MapCalls);
            foreach (int common in own.Calls)
                if (shared.Commons.TryGetValue(common, out var called))
                {
                    all.Add(called);
                    foreach (var call in called.MapCalls) pages.Enqueue(call);
                }
            if (pages.Count > 0)
            {
                if (Home) Reach(_map!, all, pages, _event);
                else all.Any = true;
            }
            Start(all, keep: false);
            all.Any |= all.Transfers;
            return all;
        }

        private static readonly CommandWrites AnySwitch = new() { AnySwitch = true };

        private void Waited()
        {
            if (_held.Count == 0 && _runs.Count == 0) return;
            if (!_along)
            {
                Forget();
                return;
            }
            if (_player.Away != 0)
            {
                if (Arrived(_player.Away) is not { } there)
                {
                    Forget();
                    return;
                }
                Drop(shared.Every);
                Drop(there);
                if (!_player.Home) return;
            }
            foreach (var part in _always) Drop(part);
            for (int i = 0; i < _on.Length; i++)
                if (_on[i])
                    foreach (var part in PartsOf(_switched[i])) Drop(part);
        }

        private CommandWrites? Arrived(int id)
        {
            if (id <= 0) return null;
            (ArrivedIds ??= []).Add(id);
            return shared.Arrivals.TryGetValue(id, out var known) ? known : shared.Arrivals.GetOrAdd(id, shared.Arrive(id) is { } map ? Parallels(map) : null);
        }

        private CommandWrites Parallels(Map map)
        {
            var writes = new CommandWrites();
            var pages = new Queue<(int Event, int Page)>(shared.Every.MapCalls);
            foreach (var ev in map.Events.Values)
                foreach (var page in ev.Pages)
                    if (page.Trigger == 4) pages.Enqueue((ev.Id, page.Number));
            Reach(map, writes, pages);
            return writes;
        }

        private void Drop(CommandWrites writes)
        {
            if (writes.Any)
            {
                Forget();
                return;
            }
            if (_held.Count > 0)
            {
                foreach (int variable in _held.Keys)
                    if (writes.Has(variable)) _dropped.Add(variable);
                foreach (int variable in _dropped) RemoveHeld(variable);
                _dropped.Clear();
            }
            if (writes.Variables.Count > 0 || writes.Runs.Count > 0) _runs.Clear();
        }

        private readonly List<int> _dropped = [];

        private readonly List<CommandWrites> _always = [];
        private readonly List<Switched> _switched = [];
        private HashSet<int> _starters = [];
        private bool[] _on = [];
        private readonly Dictionary<CommandWrites, int[]> _starts = new(ReferenceEqualityComparer.Instance);

        private CommandWrites[] PartsOf(Switched item) => item.Parts ??= [.. item.Own, Reached(item.Pages)];

        private CommandWrites Reached(IReadOnlyCollection<(int Event, int Page)> pages)
        {
            if (pages.Count == 1 && pages.First() is var only && _map!.Events.TryGetValue(only.Event, out var ev) && ev.Page(only.Page) is { } page &&
                WritesOf(_map, only, page) is { Calls.Count: 0, MapCalls.Count: 0 } alone) return alone;
            var reached = new CommandWrites();
            Reach(_map!, reached, new Queue<(int, int)>(pages));
            return reached;
        }

        private void Alongside(Map map)
        {
            _always.Clear();
            _switched.Clear();
            _starts.Clear();
            _startsBy.Clear();
            _changing.Clear();
            _steady.Clear();
            _switchesBeside = null;
            _always.Add(shared.Parallel);
            var pages = new List<(int Event, int Page)>(shared.Parallel.MapCalls);
            _switched.EnsureCapacity(shared.Switched.Length);
            foreach (var item in shared.Switched) _switched.Add(item.Parts != null ? item : new Switched(item.Switches, item.Own, item.Pages));
            var routes = new CommandWrites();
            foreach (var ev in map.Events.Values)
                foreach (var page in ev.Pages)
                {
                    routes.TurnOn(page.RouteSwitches);
                    if (page.Trigger != 4) continue;
                    int[] switches = page.Condition.Switches;
                    if (switches.Length == 0) pages.Add((ev.Id, page.Number));
                    else _switched.Add(new Switched(switches, [], [(ev.Id, page.Number)]));
                }
            _starters = _switched.Count == shared.Switched.Length ? shared.Starters
                : [.. shared.Starters, .. _switched.Skip(shared.Switched.Length).SelectMany(item => item.Switches)];
            if (routes.SwitchesOn.Count > 0) _always.Add(routes);
            if (pages.Count > 0) _always.Add(Reached(pages));
            for (int at = 0; at < _always.Count; at++)
                for (int i = _switched.Count - 1; i >= 0; i--)
                    if (TurnsOnAny([_always[at]], _switched[i].Switches))
                    {
                        _always.AddRange(PartsOf(_switched[i]));
                        _switched.RemoveAt(i);
                    }
            _on = new bool[_switched.Count];
        }

        private void Start(EventCommand c)
        {
            if (!_along || _starters.Count == 0 || c.Arg(3) == 1) return;
            int first = c.Arg(1), last = c.Arg(2);
            if (c.Arg(0) == 0) Start(first);
            else foreach (int i in Starts(sw => c.Arg(0) != 1 || (Math.Min(first, last) <= sw && sw <= Math.Max(first, last)))) _on[i] = true;
        }

        private void Start(int turned)
        {
            if (!_along || !_starters.Contains(turned)) return;
            if (!_startsBy.TryGetValue(turned, out var items)) _startsBy[turned] = items = Starts(sw => sw == turned);
            foreach (int i in items) _on[i] = true;
        }

        private void Start(CommandWrites writes, bool keep = true)
        {
            if (!_along || _starters.Count == 0) return;
            if (!keep || !_starts.TryGetValue(writes, out var items))
            {
                bool any = writes.AnySwitch || writes.SwitchesOn.Count > 0 &&
                           (writes.SwitchesOn.Count <= _starters.Count ? _starters.Overlaps(writes.SwitchesOn) : writes.SwitchesOn.Overlaps(_starters));
                items = any ? Starts(writes.TurnsOn) : [];
                if (keep) _starts[writes] = items;
            }
            foreach (int i in items) _on[i] = true;
        }

        private readonly Dictionary<int, int[]> _startsBy = [];

        private int[] Starts(Func<int, bool> turnsOn)
        {
            var found = new List<int>();
            for (bool more = true; more; )
            {
                more = false;
                for (int i = 0; i < _switched.Count; i++)
                    if (!found.Contains(i) && Starts(_switched[i].Switches, turnsOn, found))
                    {
                        found.Add(i);
                        more = true;
                    }
            }
            return [.. found];
        }

        private bool Starts(int[] switches, Func<int, bool> turnsOn, List<int> found)
        {
            foreach (int sw in switches)
                if (turnsOn(sw)) return true;
            foreach (int j in found)
                if (TurnsOnAny(PartsOf(_switched[j]), switches)) return true;
            return false;
        }

        private static bool TurnsOnAny(ReadOnlySpan<CommandWrites> parts, int[] switches)
        {
            foreach (var part in parts)
                foreach (int sw in switches)
                    if (part.TurnsOn(sw)) return true;
            return false;
        }

        private void Reach(Map map, CommandWrites into, Queue<(int Event, int Page)> pages, int self = 0)
        {
            var (seen, commons) = (new HashSet<(int, int)>(), new HashSet<int>());
            while (pages.TryDequeue(out var next))
            {
                if (next.Event == MapEvent.This)
                {
                    if (self <= 0)
                    {
                        into.Any = true;
                        continue;
                    }
                    next = (self, next.Page);
                }
                if (!seen.Add(next) || !map.Events.TryGetValue(next.Event, out var ev) || ev.Page(next.Page) is not { } page) continue;
                var writes = WritesOf(map, next, page);
                into.Add(writes);
                foreach (int common in writes.Calls)
                    if (shared.Commons.TryGetValue(common, out var called))
                    {
                        if (commons.Add(common)) into.Add(called);
                        foreach (var call in called.MapCalls) pages.Enqueue(call.Event == MapEvent.This ? (ev.Id, call.Page) : call);
                    }
                foreach (var call in writes.MapCalls) pages.Enqueue(call.Event == MapEvent.This ? (ev.Id, call.Page) : call);
            }
        }

        private CommandWrites WritesOf(Map map, (int Event, int Page) at, EventPage page)
        {
            if (map != _map) return CommandWrites.Of(page.Commands);
            return _pageWrites.TryGetValue(at, out var known) ? known : _pageWrites[at] = CommandWrites.Of(page.Commands);
        }

        private Map? _map;
        private int _event;
        private Whereabouts _player;
        private readonly Dictionary<(int Event, int Page), CommandWrites> _pageWrites = [];
        private readonly Dictionary<(int Kind, int Id, int Page, int Caller), CommandWrites?> _callWrites = [];

        private readonly record struct Whereabouts(bool Home, int Away)
        {
            public const int Anywhere = -1;

            public static Whereabouts AtHome { get; } = new(true, 0);

            public Whereabouts OrAnywhere => this with { Away = Anywhere };

            public Whereabouts Or(Whereabouts other) =>
                new(Home || other.Home, Away == other.Away || other.Away == 0 ? Away : Away == 0 ? other.Away : Anywhere);
        }

        private bool Home => _map != null && _player.Away == 0;

        private void Lose(int line)
        {
            var scene = Current.Scene;
            if (scene.Exits.Count == 0) return;
            _player = scene.Home(line + 1) ? Whereabouts.AtHome : new Whereabouts(!scene.Gone(line + 1), Whereabouts.Anywhere);
        }

        private void Return(int line)
        {
            if (_stopped || Current.Scene.Returns(line)) Lose(line);
        }

        private (int Kind, int Id, int Page, int Caller) KeyOf(EventCommand call, bool here, int ev)
        {
            if (call.Code == Cmd.EnemyEncounter) return (-1, call.Arg(0) == 0 ? call.Arg(1) : 0, 0, 0);
            int kind = call.Arg(0), id = kind == 1 && call.Arg(1) == MapEvent.This ? ev : call.Arg(1);
            return (kind, id, here ? call.Arg(2) : -1, kind == 0 && shared.CallSelf.Contains(id) ? ev : 0);
        }

        private CommandWrites? CallWrites(EventCommand c, bool here, int ev)
        {
            var key = KeyOf(c, here, ev);
            var (kind, id, _, _) = key;
            if (kind == 1 && (!here || id > MapEvent.MostId)) return null;
            if (_callWrites.TryGetValue(key, out var known)) return known;
            CommandWrites? writes = null;
            if (kind == 1) writes = Reached([(id, c.Arg(2))]);
            else if (kind < 0) writes = BattleWrites(c);
            else if (shared.Commons.TryGetValue(id, out var called))
            {
                if (called.MapCalls.Count == 0) writes = called;
                else if (here)
                {
                    writes = new CommandWrites();
                    writes.Add(called);
                    Reach(_map!, writes, new Queue<(int, int)>(called.MapCalls), ev);
                }
            }
            return _callWrites[key] = writes;
        }

        private CommandWrites BattleWrites(EventCommand battle)
        {
            var writes = new CommandWrites();
            foreach (var page in shared.Fought(battle))
            {
                writes.Add(CommandWrites.Of(Array.FindAll(page.Commands, c => c.Code != Cmd.BattleCallCommonEvent)));
                foreach (var c in page.Commands)
                    if (c.Code == Cmd.BattleCallCommonEvent && shared.Commons.TryGetValue(c.Arg(0), out var called)) writes.Add(called);
            }
            if (writes.MapCalls.Count > 0) (writes.Any, writes.AnySwitch) = (true, true);
            return writes;
        }
    }
}
