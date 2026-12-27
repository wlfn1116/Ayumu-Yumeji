namespace Ayumu_Yumeji.Lcf;

public sealed partial class SaveFile
{
    public const int MostParty = 4;

    private const int ClassField = 0x5A, Fps = 60, ShownX = 20, ShownY = 15, LeftOfParty = 9, AboveParty = 7, SquareSize = 256;

    private bool _systemDirty, _inventoryDirty, _locationDirty, _actorsDirty, _mapStateDropped;
    private int _panX, _panY;
    private Arrival? _arrival;
    private readonly SortedDictionary<int, int> _timers = [];

    private bool[] _fileSwitches = [false];
    private int[] _fileVariables = [0];
    private SortedDictionary<int, int> _fileItems = [];
    private Dictionary<int, byte> _fileUses = [];
    private int _fileGold;
    private int[] _fileParty = [];
    private (int Map, int X, int Y) _filePlace;
    private (string Name, int Level, int Hp) _hero = ("", 0, 0), _fileHero;
    private (ReadOnlyMemory<byte> Name, int Index)[]? _faces;
    private readonly Dictionary<int, (string? Name, int Level, int Exp, int HpBonus, int Hp, short[] Skills, short[] Equipment)> _fileActors = [];

    public bool Dirty => _systemDirty || _inventoryDirty || _locationDirty || _actorsDirty || _mapStateDropped;

    private void Keep()
    {
        (_fileSwitches, _fileVariables) = ([.. Switches], [.. Variables]);
        (_fileItems, _fileUses, _fileGold, _fileParty) = (new(Items), new(_itemUses), Gold, [.. Party]);
        (_filePlace, _fileHero, _faces) = ((MapId, X, Y), _hero, null);
        _timers.Clear();
        _fileActors.Clear();
        foreach (var (id, actor) in Actors) _fileActors[id] = (actor.Name, actor.Level, actor.Exp, actor.HpBonus, actor.Hp, [.. actor.Skills], actor.Equipment);
    }

    private static bool Same<T>(T[] now, T[] file) where T : struct, IEquatable<T>
    {
        int shared = Math.Min(now.Length, file.Length);
        if (!now.AsSpan(0, shared).SequenceEqual(file.AsSpan(0, shared))) return false;
        foreach (var past in now.AsSpan(shared))
            if (!past.Equals(default)) return false;
        foreach (var past in file.AsSpan(shared))
            if (!past.Equals(default)) return false;
        return true;
    }

    private void SystemChanged()
    {
        _systemDirty = !Same(Switches, _fileSwitches) || !Same(Variables, _fileVariables);
        if (_systemDirty) return;
        if (Switches.Length != _fileSwitches.Length) Switches = [.. _fileSwitches];
        if (Variables.Length != _fileVariables.Length) Variables = [.. _fileVariables];
    }

    private void InventoryChanged() =>
        _inventoryDirty = Gold != _fileGold || _timers.Count > 0 || !Items.SequenceEqual(_fileItems) || !Party.SequenceEqual(_fileParty) ||
                          Items.Keys.Any(id => _itemUses.GetValueOrDefault(id) != _fileUses.GetValueOrDefault(id));

    private void ActorsChanged()
    {
        _actorsDirty = Actors.Any(a => !_fileActors.TryGetValue(a.Key, out var file) || a.Value.Name != file.Name ||
                                       a.Value.Level != file.Level || a.Value.HpBonus != file.HpBonus || a.Value.Hp != file.Hp ||
                                       !a.Value.Skills.SequenceEqual(file.Skills) || !a.Value.Equipment.AsSpan().SequenceEqual(file.Equipment));
        if (!_actorsDirty && SameLeader) _hero = _fileHero;
    }

    private bool SameLeader => Party.FirstOrDefault() == _fileParty.FirstOrDefault();

    private bool Leads(int actor) => Party.Count > 0 && Party[0] == actor;

    public bool SetInParty(Database db, int actor, bool on)
    {
        if (actor <= 0 || InParty(actor) == on) return true;
        if (on && Party.Count >= MostParty) return false;
        int led = Party.FirstOrDefault();
        if (on) Party.Add(actor);
        else Party.Remove(actor);
        if (Party.FirstOrDefault() is var leader && leader != led)
            _hero = SameLeader && !_actorsDirty ? _fileHero
                : Actors.TryGetValue(leader, out var hero) ? (hero.Name ?? db.ActorName(leader), hero.Level, hero.Hp)
                : ("", 0, 0);
        _faces = Party.SequenceEqual(_fileParty) ? null : [.. Party.Select(id => Face(db, id))];
        InventoryChanged();
        return true;
    }

    private (ReadOnlyMemory<byte> Name, int Index) Face(Database db, int actor)
    {
        if (_parts.Actors.GetValueOrDefault(actor) is { } own && own.Get(0x15) is { Length: > 0 } face) return (face, own.Int(0x16));
        var def = LcfSchema.Struct(DbSections.Actors.Struct);
        return db.Table(DbSections.Actors).GetValueOrDefault(actor) is { } record
            ? (record.Get(def.Field("face_name")!.Id) ?? default, LcfValue.Int(record, def.Field("face_index")!, db.Is2003))
            : default;
    }

    private static T[] Grown<T>(T[] values, int id)
    {
        if (id < values.Length) return values;
        var grown = new T[id + 1];
        values.CopyTo(grown, 0);
        return grown;
    }

    public void SetSwitch(int id, bool on)
    {
        if (id <= 0 || Switch(id) == on) return;
        Switches = Grown(Switches, id);
        Switches[id] = on;
        SystemChanged();
    }

    public void SetVariable(int id, int value)
    {
        if (id <= 0 || Variable(id) == value) return;
        Variables = Grown(Variables, id);
        Variables[id] = value;
        SystemChanged();
    }

    public void SetItem(int id, int count)
    {
        count = Math.Clamp(count, 0, PlayerLimits.MostByte);
        if (id <= 0 || ItemCount(id) == count) return;
        if (count == 0)
        {
            Items.Remove(id);
            _itemUses.Remove(id);
        }
        else
        {
            if (!Items.ContainsKey(id) && _fileUses.TryGetValue(id, out byte uses)) _itemUses[id] = uses;
            Items[id] = count;
        }
        InventoryChanged();
    }

    public void SetGold(int gold)
    {
        gold = Math.Max(0, gold);
        if (gold == Gold) return;
        Gold = gold;
        InventoryChanged();
    }

    public void SetActorLevel(DatabaseLists db, int id, int level)
    {
        if (!Actors.TryGetValue(id, out var actor) || actor.Level == level) return;
        var file = _fileActors[id];
        foreach (short skill in Learned(db, id, file.Level, actor.Level))
            if (!file.Skills.Contains(skill)) actor.Skills.Remove(skill);
        foreach (short skill in Learned(db, id, file.Level, level)) Learn(actor, skill);
        (actor.Level, actor.Exp) = (level, file.Exp);
        if (level > file.Level) actor.Exp = Math.Max(file.Exp, ExpFor(db, id, level));
        else if (level < file.Level && file.Exp >= ExpFor(db, id, level + 1)) actor.Exp = ExpFor(db, id, level);
        if (Leads(id)) _hero.Level = level;
        ActorsChanged();
    }

    private ChunkList? Growth(DatabaseLists db, int actor, out StructDef def)
    {
        bool byClass = db.Table(DbSections.Classes).TryGetValue(_parts.Actors[actor].Int(ClassField), out var record);
        def = LcfSchema.Struct((byClass ? DbSections.Classes : DbSections.Actors).Struct);
        return byClass ? record : db.Table(DbSections.Actors).GetValueOrDefault(actor);
    }

    private int ExpFor(DatabaseLists db, int actor, int level)
    {
        if (Growth(db, actor, out var def) is not { } record) return 0;
        int Of(string key) => LcfValue.Int(record, def.Field(key)!, db.Is2003);
        return Experience.Total(level, Of("exp_base"), Of("exp_inflation"), Of("exp_correction"), Experience.Rules(db));
    }

    private List<short> Learned(DatabaseLists db, int actor, int after, int upTo)
    {
        var skills = new List<short>();
        if (Growth(db, actor, out var def) is not { } record) return skills;
        var learning = LcfSchema.Struct("Learning");
        foreach (var taught in LcfIO.ReadArray(record.Get(def.Field("skills")!.Id)).Values)
        {
            int level = LcfValue.Int(taught, learning.Field("level")!, db.Is2003), skill = LcfValue.Int(taught, learning.Field("skill_id")!, db.Is2003);
            if (level > after && level <= upTo && db.Skills.ContainsKey(skill)) skills.Add((short)skill);
        }
        return skills;
    }

    private static void Learn(SaveActor actor, short skill)
    {
        if (actor.Skills.Contains(skill)) return;
        int next = actor.Skills.FindIndex(known => known > skill);
        actor.Skills.Insert(next < 0 ? actor.Skills.Count : next, skill);
    }

    public void SetActorName(int id, string? own, string shown)
    {
        if (!Actors.TryGetValue(id, out var actor) || actor.Name == own) return;
        actor.Name = own;
        if (Leads(id)) _hero.Name = shown;
        ActorsChanged();
    }

    public void SetActorHp(int id, int bonus, int hp)
    {
        if (!Actors.TryGetValue(id, out var actor) || (actor.HpBonus, actor.Hp) == (bonus, hp)) return;
        (actor.HpBonus, actor.Hp) = (bonus, hp);
        if (Leads(id)) _hero.Hp = hp;
        ActorsChanged();
    }

    public void SetSkill(int actorId, int skill, bool learned)
    {
        if (!Actors.TryGetValue(actorId, out var actor) || actor.Skills.Contains((short)skill) == learned) return;
        if (learned) Learn(actor, (short)skill);
        else actor.Skills.Remove((short)skill);
        ActorsChanged();
    }

    private void SetTimer(int timer, int seconds)
    {
        _timers[timer] = seconds;
        InventoryChanged();
    }

    private void Unequip(int item)
    {
        foreach (int id in Party)
            if (Actors.TryGetValue(id, out var actor)) actor.Equipment = [.. actor.Equipment.Select(equipped => equipped == item ? (short)0 : equipped)];
        ActorsChanged();
    }

    public void MoveParty(MapTree tree, Map map, int x, int y)
    {
        (MapId, X, Y) = (map.Id, x, y);
        _locationDirty = _mapStateDropped = (MapId, X, Y) != _filePlace;
        _arrival = map.Id == _filePlace.Map ? null : new Arrival(tree.MusicOf(map.Id), tree.Allows(map.Id, static info => info.Teleport),
                                                                           tree.Allows(map.Id, static info => info.Escape), tree.Allows(map.Id, static info => info.Save));
        _panX = Camera(x - LeftOfParty, map.Width, ShownX, map.LoopsHorizontally);
        _panY = Camera(y - AboveParty, map.Height, ShownY, map.LoopsVertically);
    }

    private static int Camera(int at, int size, int shown, bool loops) => (loops ? (at % size + size) % size : Math.Clamp(at, 0, Math.Max(0, size - shown))) * SquareSize;
}
