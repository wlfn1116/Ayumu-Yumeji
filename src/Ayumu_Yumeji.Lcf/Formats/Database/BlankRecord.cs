using System.Collections.Concurrent;

namespace Ayumu_Yumeji.Lcf;

public static class BlankRecord
{
    public const int Fallen = 1;
    private const int Frames = 20, MostStoredCurves = PlayerLimits.MostShort;

    private static readonly (string Key, int Value)[] FallenDefaults = [("type", 1), ("color", 5), ("priority", 100), ("restriction", 1)];

    private static readonly short[][] Growth =
    [
        [40, 43, 49, 55, 60, 66, 72, 79, 85, 92, 98, 105, 112, 120, 127, 135, 143, 151, 160, 168, 177, 186, 195, 205, 215,
         225, 236, 247, 258, 269, 281, 293, 305, 318, 331, 345, 359, 373, 388, 404, 419, 436, 453, 471, 489, 508, 527, 547, 568, 600],
        [15, 16, 18, 19, 20, 22, 23, 25, 26, 28, 30, 31, 33, 35, 37, 38, 40, 42, 44, 47, 49, 51, 53, 55, 58,
         60, 63, 65, 68, 71, 74, 77, 80, 83, 86, 89, 93, 96, 100, 103, 107, 111, 115, 119, 124, 128, 133, 138, 143, 150],
        [20, 22, 25, 28, 31, 34, 37, 40, 43, 46, 50, 53, 57, 61, 64, 68, 72, 76, 81, 85, 89, 94, 98, 103, 108,
         113, 119, 124, 129, 135, 141, 147, 153, 160, 166, 173, 180, 187, 194, 202, 210, 218, 227, 236, 245, 254, 264, 274, 284, 300],
    ];

    private static readonly ConcurrentDictionary<(int Chunk, bool Is2003, int Id), ChunkList> Made = new();

    public static short[] Curves(bool is2003) => is2003
        ? [.. RuntimeLimits.Curves.SelectMany(curve => Enumerable.Repeat((short)(curve == Measure.Mp ? 0 : 1), Experience.Levels(true)))]
        : [.. Growth.SelectMany(curve => curve.Concat(curve))];

    public static ChunkList Of(DbSection section, bool is2003, int id = 0)
    {
        int like = id == Fallen || id > MostStoredCurves ? Math.Min(id, MostStoredCurves + 1) : 0;
        return new(Made.GetOrAdd((section.Chunk, is2003, like), static (kind, section) => Make(section, kind.Is2003, kind.Id), section));
    }

    public static void StoreUsualDefaults(ChunkList fallen)
    {
        foreach (var (key, _) in FallenDefaults)
            if (LcfSchema.Struct(DbSections.States.Struct).Field(key) is { } field && !fallen.Has(field.Id)) fallen.SetInt(field.Id, field.Default);
    }

    private static ChunkList Make(DbSection section, bool is2003, int id)
    {
        var record = new ChunkList();
        var def = LcfSchema.Struct(section.Struct);
        int Field(string key) => def.Field(key)!.Id;

        if (section == DbSections.Actors || section == DbSections.Classes)
        {
            if (id <= MostStoredCurves) record.Set(Field("parameters"), LcfIO.NumberBytes<short>(Curves(is2003)));
            if (section == DbSections.Actors) record.Set(Field("initial_equipment"), LcfIO.NumberBytes<short>(new short[ActorStats.Slots]));
            record.Set(Field("skills"), Rows(0));
            record.Set(Field("state_ranks"), []);
            record.Set(Field("attribute_ranks"), []);
            if (is2003) record.Set(Field("battle_commands"), LcfIO.NumberBytes<int>(Commands(section)));
        }
        else if (section == DbSections.Enemies)
        {
            var attack = new ChunkList();
            attack.SetInt(LcfSchema.Struct("EnemyAction").Field("basic")!.Id, 0);
            record.Set(Field("actions"), LcfIO.ArrayBytes([attack]));
        }
        else if (section == DbSections.States && id == Fallen)
            foreach (var (key, value) in FallenDefaults) record.SetInt(Field(key), value);
        else if (section == DbSections.Animations) record.Set(Field("frames"), Rows(Frames));
        else if (section == DbSections.Troops) record.Set(Field("pages"), Rows(1));
        return record;
    }

    private static int[] Commands(DbSection section) => section == DbSections.Classes
        ? Game.BattleCommandList(LcfSchema.Struct(section.Struct).Field("battle_commands")!, [])
        : [.. Enumerable.Repeat(-1, Game.BattleCommandSlots + 1)];

    private static byte[] Rows(int count) => LcfIO.ArrayBytes(Enumerable.Repeat(new ChunkList(), count).ToList());
}
