namespace Ayumu_Yumeji.Lcf;

public static class Lacking
{
    public static SortedSet<string> Set() => new(StringComparer.Ordinal);

    public static void Add(SortedSet<string> found, ICollection<string> lacks)
    {
        foreach (string lack in found) lacks.Add(lack);
    }

    public static void Records(Game game, DbSection section, IReadOnlyList<ChunkList> records, ICollection<string> lacks)
    {
        var db = game.Database;
        var (found, newer) = (Set(), Set());
        var parts = new Dictionary<int, ReadOnlyMemory<byte>?> { [section.Chunk] = LcfIO.ArrayBytes(records) };
        foreach (var use in ResourceUses.InDatabase(parts, db.Encoding, db.Is2003)) File(game, use.Folder, use.Name, found);
        foreach (var record in records)
        {
            Fields(game, record, LcfSchema.Struct(section.Struct), found, newer);
            if (section == DbSections.Tilesets) Numbers(game, DbSections.Terrain, record.Get(3), found);
        }
        Newer(newer, found);
        Add(found, lacks);
    }

    public static void Event(Game game, MapEvent ev, SortedSet<string> found)
    {
        ResourceUses.InEvent(ev, 0, game.Encoding, use => File(game, use.Folder, use.Name, found));
        Pages(game, ev, found);
    }

    public static void Commands(Game game, EventCommand[] commands, SortedSet<string> found)
    {
        ResourceUses.InCommands(commands, game.Encoding, default, use => File(game, use.Folder, use.Name, found));
        References(game, commands, found);
    }

    public static void Map(Game game, Map map, MapInfo info, SortedSet<string> found)
    {
        Record(game, DbSections.Tilesets, map.ChipsetId, found);
        ResourceUses.InMap(map, game.Encoding, use => File(game, use.Folder, use.Name, found));
        foreach (var use in ResourceUses.InMapSettings(map.Id, info.MusicType, info.Music, info.BackgroundType, info.Background)) File(game, use.Folder, use.Name, found);
        foreach (int troop in info.Encounters) Record(game, DbSections.Troops, troop, found);
        foreach (var ev in map.Events.Values) Pages(game, ev, found);
    }

    public static void Fields(Game game, ChunkList record, StructDef def, SortedSet<string> found, SortedSet<string> newer)
    {
        bool is2003 = game.Database.Is2003;
        foreach (var field in def.Fields)
        {
            if (record.Get(field.Id) is not { } data || !IsUsed(record, def, field, is2003)) continue;
            if (field.Only2003 && !is2003 &&
                (field.Kind is FieldKind.Number or FieldKind.Flag or FieldKind.Choice or FieldKind.Reference ? LcfValue.Int(record, field, true) != field.Default2003 : data.Length > 0))
                newer.Add(field.Label2003);
            else if (field.Kind == FieldKind.Reference && DbSections.Of(field.Of) is { } table && LcfValue.Int(record, field, is2003) is > 0 and var id) Record(game, table, id, found);
            else if (field.Kind == FieldKind.Equipment) Numbers(game, DbSections.Items, data, found);
            else if (field.Kind == FieldKind.Records)
                foreach (var (_, item) in LcfIO.ReadItems(data)) Fields(game, item, LcfSchema.Struct(field.Of), found, newer);
            else if (field.Kind == FieldKind.Struct) Fields(game, LcfIO.ReadStruct(data), LcfSchema.Struct(field.Of), found, newer);
            else if (field.Kind == FieldKind.Commands) Commands(game, EventCommand.ReadList(data), found);
        }
    }

    private static bool IsUsed(ChunkList record, StructDef def, FieldDef field, bool is2003)
    {
        int Of(string key) => LcfValue.Int(record, def.Field(key)!, is2003);
        return (def.Name, field.Of) switch
        {
            _ when OnlyForTheEditor(def, field) => false,
            ("Item", "Skill") when Of("type") <= ActorStats.Slots && Of("use_skill") == 0 => false,
            ("Item" or "Skill", _) => RecordFields.Used(DbSections.Of(def.Name)!, field.Key, Of("type")),
            ("EnemyAction", "Skill") => Of("kind") == 1,
            ("EnemyAction", "Enemy") => Of("kind") == 2,
            ("BattlerAnimationPose", "Animation") => Of("animation_type") == 1,
            ("BattlerAnimationItemSkill", "Animation") => Of("type") == 1,
            ("TroopPageCondition", "Actor") => GameIndex.TroopNeeds(LcfIO.StructBytes(record), is2003).Any(need => need.Kind == NeedKind.Actor && need.Id == Of(field.Key)),
            _ => true,
        };
    }

    private static bool OnlyForTheEditor(StructDef def, FieldDef field) => def.Name is "Item" or "Skill" && field.Of == "Actor";

    public static void Newer(SortedSet<string> newer, SortedSet<string> found)
    {
        if (newer.Count > 0) found.Add($"RPG Maker 2003 settings ({string.Join(", ", newer.Select(label => $"\"{label}\""))})");
    }

    public static void Record(Game game, DbSection section, int id, SortedSet<string> found)
    {
        if (!DbSections.Grows(section) && !game.Database.Table(section).ContainsKey(id)) found.Add($"{section.Label} {id:0000}");
    }

    private static void Numbers(Game game, DbSection section, ReadOnlyMemory<byte>? ids, SortedSet<string> found)
    {
        foreach (short id in LcfIO.Numbers<short>(ids))
            if (id > 0) Record(game, section, id, found);
    }

    private static void Pages(Game game, MapEvent ev, SortedSet<string> found)
    {
        foreach (var page in ev.Pages)
        {
            foreach (var need in Need.Of(page.Condition, game.Database.Is2003))
                if (need is { Kind: NeedKind.Item or NeedKind.Actor, Id: > 0 }) Record(game, need.Kind == NeedKind.Item ? DbSections.Items : DbSections.Actors, need.Id, found);
            References(game, page.Commands, found);
        }
    }

    private static void File(Game game, string folder, string name, SortedSet<string> found)
    {
        if (folder != ResourceUses.FontFolder && !ResourceUses.IsNone(name) && !ResourceUses.SilentWithoutFile(folder, name) && game.FilePath(folder, name) == null)
            found.Add($"{folder}\\{name}");
    }

    private static void References(Game game, IEnumerable<EventCommand> commands, SortedSet<string> found)
    {
        bool is2003 = game.Runtime.Commands2003;
        foreach (var command in commands)
            foreach (var (kind, id) in CommandRules.References(command, is2003))
                if (kind != ParamKind.Place) Record(game, CommandRules.Table(kind)!, id, found);
                else if (!game.Tree.Maps.ContainsKey(id)) found.Add($"Map {id:0000}");
    }
}
