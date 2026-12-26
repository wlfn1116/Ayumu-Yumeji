namespace Ayumu_Yumeji.Lcf;

public sealed partial class GameIndex
{
    private sealed partial class Part
    {
        private readonly record struct Surroundings(bool Along, bool Home, bool Gone, int? Map, int Event, bool Erases = false);

        private readonly Dictionary<(int Event, int Page), List<Scene>> _scenes = [];

        private Scene SceneOf(CommandList list, Surroundings around)
        {
            if (!_scenes.TryGetValue(list.Place.Owner, out var scenes)) _scenes[list.Place.Owner] = scenes = new(1);
            foreach (var known in scenes)
                if (known.Place == list.Place && known.Around == around) return known;
            var scene = new Scene(this, list.Commands, list.Place, around);
            scenes.Add(scene);
            return scene;
        }

        private sealed class Scene(Part part, EventCommand[] list, CommandPlace place, Surroundings around)
        {
            private readonly int _turns = Array.FindIndex(list, Paths.Turns);
            private Dictionary<Own, bool[]?>? _behind;
            private CommandWrites?[]? _writes;
            private List<int>? _writers, _leaves, _goes;
            private Flow? _flow;
            private Paths? _plain;
            private bool[]? _left, _home;
            private int[]? _leads;
            private Outcomes<Point, Way>? _ways;
            private Outcomes<Point, Value>? _values;
            private Outcomes<HashSet<Own>, Paths>? _alone, _beside;

            public EventCommand[] List => list;

            public CommandPlace Place => place;

            public Surroundings Around => around;

            public int Event => around.Event;

            public AnalysisLimits Limits => part.Limits;

            public Outcomes<Point, Way> Ways => _ways ??= new();

            public Outcomes<Point, Value> Values => _values ??= new();

            public Outcomes<HashSet<Own>, Paths> Alone => _alone ??= new(HashSet<Own>.CreateSetComparer());

            public Outcomes<HashSet<Own>, Paths> Beside => _beside ??= new(HashSet<Own>.CreateSetComparer());

            public int[] Leads => _leads ??= [.. Lines(c => c.PartyTarget != null || Carries(c))];

            public Paths Plain => _plain ??= Walk(new Ways(this, [], null), [], alone: true);

            private Flow Flow => _flow ??= list == part._list ? part.Flows() : new Flow(list, part.ManiacLoops);

            public Paths Walk(Ways ways, Own[] followed, bool alone, int[]? stations = null)
            {
                int last = Flow.Repeats ? int.MaxValue
                    : Array.FindLastIndex(list, c => followed.Length > 0 && (c.Code == Cmd.Branch ? OwnValues.Reads(c, followed) : Carries(c)));
                var spots = part._spots.TryPop(out var spare) ? spare : [];
                var paths = new Paths(list, Flow, new OwnValues(ways, followed, alone, last), spots, stations);
                part._spots.Push(spots);
                return paths;
            }

            public bool Turns(int line) => _turns >= 0 && line > _turns;

            public bool Carries(EventCommand c) => part.Carries(c, !around.Gone, around.Event);

            public bool Erases(EventCommand c) => around.Erases && c is { Code: Cmd.EraseEvent, Args.Length: < 3 };

            public int? Here(int line) => Left(line) ? null : around.Map;

            public Surroundings Into(CommandList called, int line) =>
                called.Place.Map > 0 ? new Surroundings(around.Along, true, false, called.Place.Map, called.Event)
                : new Surroundings(around.Along, Home(line), Gone(line), Here(line), called.Event);

            public bool Home(int line) => around.Home && !Left(line);

            public List<int> Exits => _leaves ??= Lines(Leaves);

            public bool Returns(int line) => Exits.FindAll(exit => exit > line) is { Count: > 0 } below && Plain.Behind(below)[Plain.Station(line + 1)];

            private bool Left(int line) => Exits.Count > 0 && (_left ??= Plain.Behind(Exits))[Plain.Station(line)];

            public bool Gone(int line)
            {
                _goes ??= Lines(Goes);
                return around.Gone || _goes.Count > 0 && !(_home ??= Plain.Until(_goes))[Plain.Station(line)];
            }

            private List<int> Lines(Predicate<EventCommand> which)
            {
                var lines = new List<int>();
                for (int line = 0; line < list.Length; line++)
                    if (which(list[line])) lines.Add(line);
                return lines;
            }

            private bool Leaves(EventCommand c) => c.PartyTarget is { } to ? to.Map != around.Map
                : c.PartyMapVariable > 0 || c.Code == Cmd.CallCommand || c.Code == Cmd.CallEvent && (c.Arg(0) is not (0 or 1) || part.CallWrites(c, around.Home, around.Event) is not { Transfers: false });

            private bool Goes(EventCommand c) => c.PartyTarget is { } to ? to.Map != part._map?.Id : c.PartyMapVariable > 0;

            public bool Written(Own own, int line)
            {
                _behind ??= [];
                if (!_behind.TryGetValue(own, out var lines)) _behind[own] = lines = WritersOf(own) is { Count: > 0 } writers ? Plain.Behind(writers) : null;
                return lines?[Plain.Station(line)] == true;
            }

            private List<int> WritersOf(Own own)
            {
                _writers ??= Lines(MayWrite);
                var found = new List<int>();
                foreach (int line in _writers)
                    if (Writes(list[line], line, own)) found.Add(line);
                return found;
            }

            private static bool MayWrite(EventCommand c) => c.Code is Cmd.Switch or Cmd.Variable or Cmd.MoveEvent or Cmd.CallEvent or Cmd.EnemyEncounter
                or Cmd.MemorizeLocation or Cmd.StoreTerrainId or Cmd.StoreEventId or Cmd.InputNumber or Cmd.KeyInput or Cmd.SimulatedAttack || Works(c);

            private static bool Works(EventCommand c) =>
                CommandEdit.Extended(c.Code) || c.Code == Cmd.Loop && EndsByItself(c) || c.Code is Cmd.Variable or Cmd.Branch && CommandExpressions.Of(c).Length > 0;

            public bool Writes(EventCommand c, int line, Own own) => own == Own.Any ? MayWrite(c) : c.Code switch
            {
                Cmd.Switch => own.IsSwitch && Covers(c, own.Id),
                Cmd.Variable when !own.IsSwitch && Covers(c, own.Id) => true,
                Cmd.MoveEvent => own.IsSwitch && SwitchChanges.Moves(c, own.Id),
                Cmd.CallEvent or Cmd.EnemyEncounter => WritesOf(c, line) is var called && (called is { Transfers: true, MapCalls.Count: > 0 } || (own.IsSwitch ? called.TurnsOn(own.Id) || part.SwitchesBy(c, around.Event).Has(own.Id) : called.Has(own.Id))),
                Cmd.CallCommand => true,
                Cmd.MemorizeLocation or Cmd.StoreTerrainId or Cmd.StoreEventId or Cmd.InputNumber or Cmd.KeyInput or Cmd.SimulatedAttack => !own.IsSwitch && WritesOf(c, line).Has(own.Id),
                _ => Works(c) && WritesOf(c, line) is var writes && (own.IsSwitch ? writes.TurnsOn(own.Id) : writes.Has(own.Id)),
            };

            private static readonly CommandWrites Anything = new() { Any = true, AnySwitch = true };

            private CommandWrites WritesOf(EventCommand c, int line) => (_writes ??= new CommandWrites?[list.Length])[line] ??=
                c.Code is not (Cmd.CallEvent or Cmd.EnemyEncounter) ? CommandWrites.Of(list.AsSpan(line, 1))
                : c.Arg(0) is 0 or 1 && part.CallWrites(c, Home(line), around.Event) is { } called ? called : Anything;

            public static bool Reaches(EventCommand c, Own own) => c.Code == (own.IsSwitch ? Cmd.Switch : Cmd.Variable) && c.Arg(0) > 1;

            public bool MayChange(EventCommand c, int line, Own own)
            {
                switch (c.Code)
                {
                    case Cmd.Variable or Cmd.MemorizeLocation or Cmd.StoreTerrainId or Cmd.StoreEventId: return false;
                    case Cmd.CallEvent: return WritesOf(c, line) is var called && (called.Transfers || called.Yields && Alongside(own));
                    case var code when CommandWrites.Still(code) || CommandEdit.Continues(code): return false;
                    case var code when CommandWrites.Unknown(code) && !CommandEdit.Extended(code): return true;
                }
                if (Alongside(own) || c.PartyMapVariable > 0) return true;
                return c.PartyTarget is { } to && (own.IsSwitch || part.Arrived(to.Map)?.Has(own.Id) != false);
            }

            private bool Alongside(Own own) => !around.Along || part.ChangesAlongside(own);

            public int? Arithmetic(byte op, long left, long right) => part.Arithmetic(op, left, right);
        }

        private AnalysisLimits Limits => shared.Limits;

        private bool Is2003 => is2003;

        private bool ManiacLoops => shared.ManiacLoops;

        private static bool Covers(EventCommand c, int id) =>
            c.Arg(0) == 0 ? c.Arg(1) == id : c.Arg(0) == 1 && Math.Min(c.Arg(1), c.Arg(2)) <= id && id <= Math.Max(c.Arg(1), c.Arg(2));

        private readonly HashSet<Own> _changing = [], _steady = [];

        private bool ChangesAlongside(Own own)
        {
            if (_map == null || _changing.Contains(own)) return true;
            if (_steady.Contains(own)) return false;
            bool Writes(CommandWrites part) => own.IsSwitch ? part.TurnsOn(own.Id) : part.Has(own.Id);
            bool changes = _always.Exists(Writes) || _switched.Exists(item => Array.Exists(PartsOf(item), Writes)) || own.IsSwitch && SwitchedBeside(_map, own.Id);
            (changes ? _changing : _steady).Add(own);
            return changes;
        }
    }
}
