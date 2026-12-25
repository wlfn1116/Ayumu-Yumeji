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
            if (section == DbSections.Tilesets)
                foreach (short terrain in LcfIO.Numbers<short>(record.Get(3)))
                    if (terrain > 0) Record(game, DbSections.Terrain, terrain, found);
        }
        Newer(newer, found);
        Add(found, lacks);
    }

    public static void Event(Game game, MapEvent ev, SortedSet<string> found)
    {
        ResourceUses.InEvent(ev, 0, game.Encoding, use => File(game, use.Folder, use.Name, found));
        foreach (var page in ev.Pages) References(game, page.Commands, found);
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
        foreach (var ev in map.Events.Values)
            foreach (var page in ev.Pages) References(game, page.Commands, found);
    }

    public static void Fields(Game game, ChunkList record, StructDef def, SortedSet<string> found, SortedSet<string> newer)
    {
        bool is2003 = game.Database.Is2003;
        foreach (var field in def.Fields)
        {
            if (record.Get(field.Id) is not { } data) continue;
            if (field.Only2003 && !is2003 &&
                (field.Kind is FieldKind.Number or FieldKind.Flag or FieldKind.Choice or FieldKind.Reference ? LcfValue.Int(record, field, true) != field.Default2003 : data.Length > 0))
                newer.Add(field.Label2003);
            else if (field.Kind == FieldKind.Reference && DbSections.Of(field.Of) is { } table && LcfValue.Int(record, field, is2003) is > 0 and var id) Record(game, table, id, found);
            else if (field.Kind == FieldKind.Records)
                foreach (var (_, item) in LcfIO.ReadItems(data)) Fields(game, item, LcfSchema.Struct(field.Of), found, newer);
            else if (field.Kind == FieldKind.Struct) Fields(game, LcfIO.ReadStruct(data), LcfSchema.Struct(field.Of), found, newer);
            else if (field.Kind == FieldKind.Commands) Commands(game, EventCommand.ReadList(data), found);
        }
    }

    public static void Newer(SortedSet<string> newer, SortedSet<string> found)
    {
        if (newer.Count > 0) found.Add($"RPG Maker 2003 settings ({string.Join(", ", newer.Select(label => $"\"{label}\""))})");
    }

    public static void Record(Game game, DbSection section, int id, SortedSet<string> found)
    {
        if (!DbSections.Grows(section) && !game.Database.Table(section).ContainsKey(id)) found.Add($"{section.Label} {id:0000}");
    }

    private static void File(Game game, string folder, string name, SortedSet<string> found)
    {
        if (folder != ResourceUses.FontFolder && !ResourceUses.IsNone(name) && game.FilePath(folder, name) == null) found.Add($"{folder}\\{name}");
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
