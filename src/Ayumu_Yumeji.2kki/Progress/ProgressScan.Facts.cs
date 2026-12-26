using System.Runtime.InteropServices;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.Yume2kki;

public sealed partial class ProgressScan
{
    private enum Kind : byte { SwitchOn, SwitchOff, SwitchAsked, ItemAdd, ItemRemove, Learn, Forget, Teleport, Call }

    private readonly record struct Fact(Kind Kind, int A, int B, int[] Guard, CommandPlace At);

    private readonly record struct Pickup(int Item, int Switch, int Actor, CommandPlace At);

    private readonly record struct Tally(int Gained, int Lost, CommandPlace First)
    {
        public Tally Gain(CommandPlace at) => new(Gained + 1, Lost, Gained == 0 ? at : Earlier(First, at));

        public Tally Lose() => this with { Lost = Lost + 1 };
    }

    private sealed class FactBook
    {
        public readonly Dictionary<int, List<Fact>> ByMap = [], ByCommonEvent = [];
        public readonly List<Pickup> Pickups = [];

        public IEnumerable<List<Fact>> Lists => ByMap.Values.Concat(ByCommonEvent.Values);

        public FactBook(DatabaseView db, IReadOnlyCollection<Part> parts, bool[] scratch)
        {
            foreach (var part in parts)
            {
                Keep(CollectionsMarshal.AsSpan(part.Facts));
                Pickups.AddRange(part.Pickups);
            }
            AddTravels(parts, scratch);
            DropUncalled(db);
        }

        private void Keep(ReadOnlySpan<Fact> facts)
        {
            for (int from = 0, to; from < facts.Length; from = to)
            {
                var (lists, owner) = OwnerOf(facts[from].At);
                to = from + 1;
                while (to < facts.Length && OwnerOf(facts[to].At) == (lists, owner)) to++;
                if (!lists.TryGetValue(owner, out var list)) lists[owner] = list = [];
                list.AddRange(facts[from..to]);
            }
        }

        private (Dictionary<int, List<Fact>> Lists, int Owner) OwnerOf(CommandPlace at) => at.Map == 0 ? (ByCommonEvent, at.Event) : (ByMap, at.Map);

        private void AddTravels(IReadOnlyCollection<Part> parts, bool[] scratch)
        {
            int[] writes = new int[scratch.Length], uses = new int[scratch.Length];
            var events = new Dictionary<int, int>();
            foreach (var part in parts)
            {
                for (int id = 0; id < writes.Length; id++)
                {
                    writes[id] += part.Writes[id];
                    uses[id] += part.TravelUses[id];
                }
                foreach (var (map, count) in part.EventCounts) events[map] = count;
            }
            foreach (var part in parts)
            {
                foreach (var (map, byVariable) in part.Named)
                    foreach (var (variable, targets) in byVariable)
                        if (HoldsMaps(variable))
                            foreach (int target in targets)
                                if (target != map) Travel(map, target);
                foreach (var (map, byVariable) in part.Stepped)
                    foreach (var (variable, steps) in byVariable)
                        if (HoldsMaps(variable))
                            foreach (int step in steps) Travel(map, map + step);
            }

            bool HoldsMaps(int variable) => variable < scratch.Length && !scratch[variable] && uses[variable] >= 2 && uses[variable] * 20 >= writes[variable];

            void Travel(int map, int target)
            {
                if (events.GetValueOrDefault(target) > 0) Keep([new Fact(Kind.Teleport, target, 0, [], new CommandPlace(map, 0, 0, -1))]);
            }
        }

        private void DropUncalled(DatabaseView db)
        {
            var called = db.CommonEvents.Values.Where(ce => ce.Trigger != 5).Select(ce => ce.Id).ToHashSet();
            var queue = new Queue<int>(called);
            foreach (var facts in ByMap.Values) Call(facts);
            while (queue.Count > 0)
                if (ByCommonEvent.TryGetValue(queue.Dequeue(), out var facts)) Call(facts);
            foreach (int orphan in ByCommonEvent.Keys.Where(id => !called.Contains(id)).ToArray()) ByCommonEvent.Remove(orphan);
            Pickups.RemoveAll(p => p.At.Map == 0 && !called.Contains(p.At.Event));

            void Call(List<Fact> facts)
            {
                foreach (var fact in facts)
                    if (fact.Kind == Kind.Call && called.Add(fact.A)) queue.Enqueue(fact.A);
            }
        }
    }

    private sealed class Reach
    {
        public readonly HashSet<int> Maps, LedTo = [];
        private readonly DatabaseView _db;
        private readonly ScanOptions _options;
        private readonly IReadOnlySet<int> _mapIds;
        private readonly HashSet<int> _commonEvents;
        private readonly bool[] _settable, _asked, _obtainable;
        private readonly Dictionary<int, HashSet<int>> _askers = [];
        private bool _changed;

        public Reach(GameSnapshot game, ScanOptions options, IReadOnlySet<int> mapIds, List<int> seeds)
        {
            (_db, _options, _mapIds, Maps) = (game.Database, options, mapIds, [game.Tree.StartMap]);
            (_settable, _asked, _obtainable) = (new bool[_db.SwitchCount + 2], new bool[_db.SwitchCount + 2], new bool[_db.Items.Keys.DefaultIfEmpty(0).Max() + 2]);
            _commonEvents = _db.CommonEvents.Values.Where(ce => ce.Trigger != 5 && !options.Skips(ce)).Select(ce => ce.Id).ToHashSet();
            foreach (int map in seeds)
                if (Exists(map) && Maps.Add(map)) LedTo.Add(map);
        }

        public void Play(FactBook facts)
        {
            do
            {
                _changed = false;
                foreach (int map in Maps.ToArray())
                    if (facts.ByMap.TryGetValue(map, out var found)) Apply(found);
                foreach (int ce in _commonEvents.ToArray())
                    if (facts.ByCommonEvent.TryGetValue(ce, out var found)) Apply(found);
            }
            while (_changed);
        }

        public bool Live(Fact fact) => (fact.At.Map == 0 ? _commonEvents.Contains(fact.At.Event) : Maps.Contains(fact.At.Map)) && Holds(fact.Guard);

        public bool TurnsOn(int id) => id < _settable.Length && (_settable[id] || _asked[id]);

        public bool Obtains(int item) => item < _obtainable.Length && _obtainable[item];

        public bool AskedElsewhere(int id, IReadOnlySet<int> setters) => _askers.TryGetValue(id, out var maps) && maps.Any(map => !setters.Contains(map));

        private bool Exists(int map) => _mapIds.Contains(map) && !_options.SkipMaps.Contains(map);

        private bool Holds(int[] guard)
        {
            foreach (int atom in guard)
                if (atom > 0 ? atom >= _settable.Length || !_settable[atom] : -atom >= _obtainable.Length || !_obtainable[-atom]) return false;
            return true;
        }

        private void Apply(List<Fact> facts)
        {
            foreach (var fact in facts)
            {
                if (fact.Kind is not (Kind.SwitchOn or Kind.SwitchAsked or Kind.ItemAdd or Kind.Teleport or Kind.Call) || !Holds(fact.Guard)) continue;
                switch (fact.Kind)
                {
                    case Kind.SwitchOn:
                        for (int id = fact.A; id <= fact.B && id < _settable.Length; id++)
                            if (!_settable[id]) _settable[id] = _changed = true;
                        break;
                    case Kind.SwitchAsked:
                        if (fact.A <= 0 || fact.A >= _asked.Length) break;
                        _asked[fact.A] = true;
                        if (!_askers.TryGetValue(fact.A, out var maps)) _askers[fact.A] = maps = [];
                        if (maps.Count < 8) maps.Add(fact.At.Map);
                        break;
                    case Kind.ItemAdd:
                        if (fact.A > 0 && fact.A < _obtainable.Length && !_obtainable[fact.A]) _obtainable[fact.A] = _changed = true;
                        break;
                    case Kind.Teleport:
                        if (!Exists(fact.A)) break;
                        if (fact.At.Line >= 0 || fact.At.Map == 0) LedTo.Add(fact.A);
                        if (Maps.Add(fact.A)) _changed = true;
                        break;
                    case Kind.Call:
                        if (_db.CommonEvents.TryGetValue(fact.A, out var callee) && !_options.Skips(callee) && _commonEvents.Add(fact.A)) _changed = true;
                        break;
                }
            }
        }
    }

    private sealed class Uses
    {
        private const int WidestReset = 400;

        public readonly Dictionary<int, Tally> Switches = [], Items = [];
        public readonly Dictionary<int, HashSet<int>> Setters = [];
        public readonly Dictionary<int, (CommandPlace First, bool Live)> Learned = [];
        public readonly HashSet<int> Forgotten = [];
        private readonly List<(int First, int Last)> _rangesOff = [];

        public Uses(FactBook facts, Reach reach, int recorder)
        {
            foreach (var fact in facts.Lists.SelectMany(list => list))
                switch (fact.Kind)
                {
                    case Kind.SwitchOn:
                        for (int id = fact.A; id > 0 && id <= fact.B && id - fact.A < 64; id++)
                        {
                            Switches[id] = Switches.GetValueOrDefault(id).Gain(fact.At);
                            if (!Setters.TryGetValue(id, out var maps)) Setters[id] = maps = [];
                            maps.Add(fact.At.Map);
                        }
                        break;
                    case Kind.SwitchOff when fact.A == fact.B:
                        Switches[fact.A] = Switches.GetValueOrDefault(fact.A).Lose();
                        break;
                    case Kind.SwitchOff when fact.B - fact.A < WidestReset:
                        _rangesOff.Add((fact.A, fact.B));
                        break;
                    case Kind.ItemAdd:
                        Items[fact.A] = Items.GetValueOrDefault(fact.A).Gain(fact.At);
                        break;
                    case Kind.ItemRemove:
                        Items[fact.A] = Items.GetValueOrDefault(fact.A).Lose();
                        break;
                    case Kind.Learn when fact.A == recorder && recorder > 0:
                        bool live = reach.Live(fact);
                        Learned[fact.B] = Learned.TryGetValue(fact.B, out var known) ? (Earlier(known.First, fact.At), known.Live || live) : (fact.At, live);
                        break;
                    case Kind.Forget when fact.A == recorder || fact.A == 0:
                        Forgotten.Add(fact.B);
                        break;
                }
        }

        public bool Resets(int id) => _rangesOff.Exists(range => id >= range.First && id <= range.Last);
    }
}
