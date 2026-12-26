namespace Ayumu_Yumeji.Lcf;

public sealed class NewRecords
{
    private sealed class Known(Database db, GameIndex index, IEnumerable<Map> unsaved)
    {
        private readonly Dictionary<(bool Switches, int From, int To), HashSet<int>> _numbers = [];

        public GameIndex Index => index;
        public GameIndex Unsaved => field ??= GameIndex.Of(unsaved, db.CommonEvents, db.Encoding, db.Is2003, db.Raw.Get(DbSections.Troops.Chunk), index);
        public KnownWeather Weather => field ??= new(index.Weathers);

        public int Count(bool switches) => switches ? db.SwitchCount : db.VariableCount;

        public HashSet<int> Numbers(bool switches, int from, int to) => _numbers.TryGetValue((switches, from, to), out var numbers) ? numbers
            : _numbers[(switches, from, to)] = [.. UsedNumbers.Of(index, db, switches, from, to), .. UsedNumbers.Of(Unsaved, db, switches, from, to)];

        public IEnumerable<T> Now<T>(Func<GameIndex, IEnumerable<T>> held, Func<T, CommandPlace> at) =>
            held(index).Where(one => !Unsaved.Reads(at(one).Map)).Concat(held(Unsaved));
    }

    private readonly Known _known;
    private readonly NumberRange? _range;
    private readonly List<NumberRange> _others;
    private readonly Func<int, Map?> _open;
    private readonly Dictionary<int, MapChange?> _maps = [];
    private readonly HashSet<(bool Switch, int Id)> _named = [];

    public NewRecords(Database db, GameIndex index, IEnumerable<Map> unsaved, NumberRange? range, Func<int, Map?> maps, List<NumberRange>? others = null) : this(db, new Known(db, index, unsaved), range, others ?? [], maps) { }

    private NewRecords(Database db, Known known, NumberRange? range, List<NumberRange> others, Func<int, Map?> open) => (Database, _known, _range, _others, _open) = (db, known, range, others, open);

    public Database Database { get; }

    public bool Outside { get; private set; }

    public NewRecords Draft() => new(Database.Copy(), _known, _range, _others, id => (_maps.GetValueOrDefault(id)?.Map ?? _open(id))?.Copy());

    internal MapChange? On(int id) => _maps.TryGetValue(id, out var known) ? known : _maps[id] = _open(id) is { } map ? new MapChange(map) : null;

    internal void Take(Map map) => _maps[map.Id] = new MapChange(map);

    public List<EventChange> Changes => [.. _maps.Values.OfType<MapChange>().SelectMany(change => change.Done())];

    internal IEnumerable<WeatherUse> Weathers => _known.Now(index => index.Weathers, use => use.At).OrderBy(use => use.At);

    internal KnownWeather KnownWeather => _known.Weather;

    private static DbSection Section(bool switches) => switches ? DbSections.Switches : DbSections.Variables;

    private bool Taken(bool switches, int id, int from = 0, int to = int.MaxValue) => _named.Contains((switches, id)) || _known.Numbers(switches, from, to).Contains(id);

    private bool Open(bool switches, int id, int from, int to = int.MaxValue) => Database.Name(Section(switches), id).Length == 0 && !Taken(switches, id, from, to);

    public int Free(bool switches)
    {
        if (_range?.Of(switches) is var (from, to))
            for (int own = Math.Max(1, from); own <= to; own++)
                if (Open(switches, own, from, to)) return own;
        int free = NumberRange.Past(_others, switches, 1), end = _known.Count(switches);
        while (!Open(switches, free, free <= end ? 0 : end + 1)) free = NumberRange.Past(_others, switches, free + 1);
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

    internal IEnumerable<Use> Uses(DbSection section, int id) => _known.Now(index => index.Uses(section, id), use => use.At);

    public bool ShowsPicture(int number, int exceptIn = 0) =>
        _known.Index.MapPictures.Contains(number) || _known.Unsaved.MapPictures.Contains(number) ||
        Database.CommonEvents.Values.Any(common => common.Id != exceptIn && Array.Exists(common.Commands, c => c.ShownPictureNumber == number));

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
        while (Used(section, id)) id++;
        if (id > count) Database.Resize(section, id);
        else Database.Clear(section, [id]);
        Database.SetName(section, id, name);
        foreach (var (key, value) in facts) Database.Set(section, id, key, value);
        return id;
    }

    private bool Blank(DbSection section, int id) =>
        Database.Table(section).TryGetValue(id, out var record) && (record.Count == 0 || section == DbSections.CommonEvents && Database.Name(section, id).Length == 0 && EventCommand.Body(Database.Commands(id)).Count == 0) &&
        !Used(section, id);

    private bool Used(DbSection section, int id) =>
        _known.Index.Table(section).ContainsKey(id) || _known.Unsaved.Table(section).ContainsKey(id) || RecordUses.Of(Database, section, id).Any();
}
