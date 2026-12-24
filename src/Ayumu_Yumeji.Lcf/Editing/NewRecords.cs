namespace Ayumu_Yumeji.Lcf;

public sealed class NewRecords
{
    private sealed class Known(Database db, GameIndex index, IEnumerable<Map> unsaved)
    {
        private HashSet<int>? _switches, _variables;

        public GameIndex Index => index;
        public GameIndex Unsaved => field ??= GameIndex.Of(unsaved, db.CommonEvents, db.Encoding, db.Is2003, db.Raw.Get(DbSections.Troops.Chunk));
        public KnownWeather Weather => field ??= new(index.Weathers);

        public HashSet<int> Numbers(bool switches)
        {
            ref var numbers = ref _variables;
            if (switches) numbers = ref _switches;
            return numbers ??= [.. UsedNumbers.Of(index, db, switches), .. UsedNumbers.Of(Unsaved, db, switches)];
        }
    }

    private readonly Known _known;
    private readonly NumberRange? _range;
    private readonly Func<int, Map?> _open;
    private readonly Dictionary<int, MapChange?> _maps = [];
    private readonly HashSet<(bool Switch, int Id)> _named = [];

    public NewRecords(Database db, GameIndex index, IEnumerable<Map> unsaved, NumberRange? range, Func<int, Map?> maps) : this(db, new Known(db, index, unsaved), range, maps) { }

    private NewRecords(Database db, Known known, NumberRange? range, Func<int, Map?> open) => (Database, _known, _range, _open) = (db, known, range, open);

    public Database Database { get; }

    public bool Outside { get; private set; }

    public NewRecords Draft() => new(Database.Copy(), _known, _range, id => (_maps.GetValueOrDefault(id)?.Map ?? _open(id))?.Copy());

    internal MapChange? On(int id) => _maps.TryGetValue(id, out var known) ? known : _maps[id] = _open(id) is { } map ? new MapChange(map) : null;

    internal void Take(Map map) => _maps[map.Id] = new MapChange(map);

    public List<EventChange> Changes => [.. _maps.Values.OfType<MapChange>().SelectMany(change => change.Done())];

    internal IEnumerable<WeatherUse> Weathers => _known.Index.Weathers.Where(use => !_known.Unsaved.MapSizes.ContainsKey(use.At.Map)).Concat(_known.Unsaved.Weathers);

    internal KnownWeather KnownWeather => _known.Weather;

    private static DbSection Section(bool switches) => switches ? DbSections.Switches : DbSections.Variables;

    private bool Taken(bool switches, int id) => _named.Contains((switches, id)) || _known.Numbers(switches).Contains(id);

    private bool Open(bool switches, int id) => Database.Name(Section(switches), id).Length == 0 && !Taken(switches, id);

    public int Free(bool switches)
    {
        if (_range?.Of(switches) is var (from, to))
            for (int own = Math.Max(1, from); own <= to; own++)
                if (Open(switches, own)) return own;
        int free = 1;
        while (!Open(switches, free)) free++;
        return free;
    }

    public int Name(bool switches, int id, string name)
    {
        _named.Add((switches, id));
        Outside |= _range?.Holds(switches, id) == false;
        Database.SetName(Section(switches), id, name);
        return id;
    }

    public int Switch(string name) => Name(switches: true, Free(switches: true), name);

    public int Variable(string name) => Name(switches: false, Free(switches: false), name);

    public int SharedSwitch(string name) => Database.Find(DbSections.Switches, name) is > 0 and var known ? known : Switch(name);

    public int SharedVariable(string name) => Database.Find(DbSections.Variables, name) is > 0 and var known ? known : Variable(name);

    private int Own(bool switches, string name) =>
        Database.Find(Section(switches), name) is > 0 and var known && !Taken(switches, known) ? known : Name(switches, Free(switches), name);

    internal int OwnSwitch(string name) => Own(switches: true, name);

    internal int OwnVariable(string name) => Own(switches: false, name);

    internal IEnumerable<Use> Uses(Func<GameIndex, Dictionary<int, List<Use>>> kind, int id) =>
        ((GameIndex[])[_known.Index, _known.Unsaved]).SelectMany(part => kind(part).GetValueOrDefault(id) ?? []);

    public bool ShowsPicture(int number, int exceptIn = 0) =>
        _known.Index.MapPictures.Contains(number) || _known.Unsaved.MapPictures.Contains(number) ||
        Database.CommonEvents.Values.Any(common => common.Id != exceptIn && Array.Exists(common.Commands, c => c.Code == Cmd.ShowPicture && c.Arg(0) == number));

    public int[] FreePictures(int from, int count)
    {
        var above = Enumerable.InfiniteSequence(from + 1, 1);
        return [.. (Database.Is2003 ? above.Prepend(from) : Enumerable.Range(1, from).Reverse().Concat(above)).Where(number => !ShowsPicture(number)).Take(count)];
    }

    public int Item(string name, params ReadOnlySpan<(string Key, int Value)> facts) => Add(DbSections.Items, name, facts);

    public int Skill(string name, int @switch) => Add(DbSections.Skills, name, [("type", RecordUses.SwitchSkill), ("switch_id", @switch)]);

    public int Copy(DbSection section, int id, string key, int value)
    {
        int copy = Add(section, Database.Name(section, id), []);
        Database.Restore(section, [(copy, Database.Record(section, id))]);
        Database.Set(section, copy, key, value);
        return copy;
    }

    public int CommonEvent(string name, int trigger, int @switch, EventCommand[] commands)
    {
        int id = Add(DbSections.CommonEvents, name, @switch > 0 ? [("trigger", trigger), ("switch_flag", 1), ("switch_id", @switch)] : [("trigger", trigger)]);
        Database.SetCommands(id, commands);
        return id;
    }

    private int Add(DbSection section, string name, ReadOnlySpan<(string Key, int Value)> facts)
    {
        int count = Database.Count(section), id = count + 1;
        while (id > 1 && Blank(section, id - 1)) id--;
        if (id > count) Database.Resize(section, id);
        else Database.Clear(section, [id]);
        Database.SetName(section, id, name);
        foreach (var (key, value) in facts) Database.Set(section, id, key, value);
        return id;
    }

    private bool Blank(DbSection section, int id) =>
        Database.Table(section).TryGetValue(id, out var record) && (record.Count == 0 || section == DbSections.CommonEvents && Database.Name(section, id).Length == 0 && EventCommand.Body(Database.Commands(id)).Count == 0) &&
        !_known.Index.Table(section).ContainsKey(id) && !_known.Unsaved.Table(section).ContainsKey(id) && !RecordUses.Of(Database, section, id).Any();
}
