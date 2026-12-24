namespace Ayumu_Yumeji.Lcf;

public sealed class NewRecords(Database db, GameIndex index, IEnumerable<Map> unsaved, NumberRange? range)
{
    private readonly Lazy<GameIndex> _unsaved =
        new(() => GameIndex.Of(unsaved, db.CommonEvents, db.Encoding, db.Is2003, db.Raw.Get(DbSections.Troops.Chunk)));
    private HashSet<int>? _switches, _variables;

    public Database Database => db;

    public bool Outside { get; private set; }

    private static DbSection Section(bool switches) => switches ? DbSections.Switches : DbSections.Variables;

    private HashSet<int> Taken(bool switches)
    {
        ref var taken = ref _variables;
        if (switches) taken = ref _switches;
        return taken ??= [.. UsedNumbers.Of(index, db, switches), .. UsedNumbers.Of(_unsaved.Value, db, switches)];
    }

    private bool Open(bool switches, int id) => db.Name(Section(switches), id).Length == 0 && !Taken(switches).Contains(id);

    public int Free(bool switches)
    {
        if (range?.Of(switches) is var (from, to))
            for (int own = Math.Max(1, from); own <= to; own++)
                if (Open(switches, own)) return own;
        int free = 1;
        while (!Open(switches, free)) free++;
        return free;
    }

    public int Name(bool switches, int id, string name)
    {
        Taken(switches).Add(id);
        Outside |= range?.Holds(switches, id) == false;
        db.SetName(Section(switches), id, name);
        return id;
    }

    public int Switch(string name) => Name(switches: true, Free(switches: true), name);

    public int Variable(string name) => Name(switches: false, Free(switches: false), name);

    public int SharedSwitch(string name) => db.Find(DbSections.Switches, name) is > 0 and var known ? known : Switch(name);

    public int SharedVariable(string name) => db.Find(DbSections.Variables, name) is > 0 and var known ? known : Variable(name);

    internal IEnumerable<Use> Uses(Func<GameIndex, Dictionary<int, List<Use>>> kind, int id) =>
        ((GameIndex[])[index, _unsaved.Value]).SelectMany(part => kind(part).GetValueOrDefault(id) ?? []);

    public bool ShowsPicture(int number, int exceptIn = 0) =>
        index.MapPictures.Contains(number) || _unsaved.Value.MapPictures.Contains(number) ||
        db.CommonEvents.Values.Any(common => common.Id != exceptIn && Array.Exists(common.Commands, c => c.Code == Cmd.ShowPicture && c.Arg(0) == number));

    public int[] FreePictures(int from, int count)
    {
        var above = Enumerable.InfiniteSequence(from + 1, 1);
        return [.. (db.Is2003 ? above.Prepend(from) : Enumerable.Range(1, from).Reverse().Concat(above)).Where(number => !ShowsPicture(number)).Take(count)];
    }

    public int Item(string name, params ReadOnlySpan<(string Key, int Value)> facts) => Add(DbSections.Items, name, facts);

    public int Skill(string name, int @switch) => Add(DbSections.Skills, name, [("type", RecordUses.SwitchSkill), ("switch_id", @switch)]);

    public int Copy(DbSection section, int id, string key, int value)
    {
        int copy = Add(section, db.Name(section, id), []);
        db.Restore(section, [(copy, db.Record(section, id))]);
        db.Set(section, copy, key, value);
        return copy;
    }

    public int CommonEvent(string name, int trigger, int @switch, EventCommand[] commands)
    {
        int id = Add(DbSections.CommonEvents, name, @switch > 0 ? [("trigger", trigger), ("switch_flag", 1), ("switch_id", @switch)] : [("trigger", trigger)]);
        db.SetCommands(id, commands);
        return id;
    }

    private int Add(DbSection section, string name, ReadOnlySpan<(string Key, int Value)> facts)
    {
        int count = db.Count(section), id = count + 1;
        while (id > 1 && Blank(section, id - 1)) id--;
        if (id > count) db.Resize(section, id);
        else db.Clear(section, [id]);
        db.SetName(section, id, name);
        foreach (var (key, value) in facts) db.Set(section, id, key, value);
        return id;
    }

    private bool Blank(DbSection section, int id) =>
        db.Table(section).TryGetValue(id, out var record) && (record.Count == 0 || section == DbSections.CommonEvents && db.Name(section, id).Length == 0 && EventCommand.Body(db.Commands(id)).Count == 0) &&
        !index.Table(section).ContainsKey(id) && !_unsaved.Value.Table(section).ContainsKey(id) && !RecordUses.Of(db, section, id).Any();
}
