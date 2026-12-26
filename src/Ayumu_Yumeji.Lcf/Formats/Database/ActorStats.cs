namespace Ayumu_Yumeji.Lcf;

public static class ActorStats
{
    public const int Slots = 5;

    public static int[] Of(Game game, int actor, int level, ReadOnlySpan<int> worn) =>
        game.Database.Table(DbSections.Actors).TryGetValue(actor, out var record)
            ? Of(game, LcfIO.Numbers<short>(record.Get(LcfSchema.Struct("Actor").Field("parameters")!.Id)), level, worn)
            : new int[RuntimeLimits.Curves.Length];

    public static int[] Of(Game game, ReadOnlySpan<short> curves, int level, ReadOnlySpan<int> worn)
    {
        var db = game.Database;
        var stats = new int[RuntimeLimits.Curves.Length];
        int levels = curves.Length / stats.Length;
        if (levels == 0) return stats;
        for (int stat = 0; stat < stats.Length; stat++) stats[stat] = (ushort)curves[stat * levels + Math.Clamp(level, 1, levels) - 1];

        var def = LcfSchema.Struct("Item");
        string[] points = ["atk_points1", "def_points1", "spi_points1", "agi_points1"];
        foreach (int id in worn)
        {
            if (!db.Table(DbSections.Items).TryGetValue(id, out var item)) continue;
            for (int i = 0; i < points.Length; i++) stats[2 + i] += LcfValue.Int(item, def.Field(points[i])!, db.Is2003);
        }
        var limits = game.Runtime;
        stats[0] = Math.Max(1, Math.Min(stats[0], limits.Most(Measure.Hp)));
        stats[1] = Math.Max(0, Math.Min(stats[1], limits.Most(Measure.Mp)));
        for (int stat = 2; stat < stats.Length; stat++) stats[stat] = Math.Max(1, Math.Min(stats[stat], limits.Most(Measure.Parameter)));
        return stats;
    }

    public static List<int>[] Wearable(Database db, int actor)
    {
        var lists = new List<int>[Slots];
        for (int slot = 0; slot < Slots; slot++) lists[slot] = [];
        var wearer = Wearer(db, actor);
        foreach (var (id, item) in db.Table(DbSections.Items))
            if (KindOf(db, item) is >= 1 and <= Slots and int kind && Fits(item, wearer)) lists[kind - 1].Add(id);
        return lists;
    }

    public static bool Keeps(Database db, int actor, int slot, int item) =>
        db.Table(DbSections.Items).TryGetValue(item, out var record) && KindOf(db, record) == KindFor(db, actor, slot) && Fits(record, Wearer(db, actor));

    public static int KindFor(Database db, int actor, int slot) =>
        slot == 1 && db.Table(DbSections.Actors).TryGetValue(actor, out var record) && LcfValue.Int(record, LcfSchema.Struct("Actor").Field("two_weapon")!, db.Is2003) != 0 ? 1 : slot + 1;

    private static int KindOf(Database db, ChunkList item) => LcfValue.Int(item, LcfSchema.Struct("Item").Field("type")!, db.Is2003);

    private static bool Fits(ChunkList item, (FieldDef Set, int At) wearer) =>
        item.Get(wearer.Set.Id) is not { } set || wearer.At < 0 || wearer.At >= set.Length || set.Span[wearer.At] != 0;

    private static (FieldDef Set, int At) Wearer(Database db, int actor)
    {
        var def = LcfSchema.Struct("Item");
        bool byClass = db.Is2003 && LcfValue.Int(db.Single(DbSections.System), LcfSchema.Struct("System").Field("equipment_setting")!, is2003: true) == 1;
        return byClass ? (def.Field("class_set")!, ClassOf(db, actor)) : (def.Field("actor_set")!, actor - 1);
    }

    private static int ClassOf(Database db, int actor) =>
        db.Table(DbSections.Actors).TryGetValue(actor, out var record) && LcfValue.Int(record, LcfSchema.Struct("Actor").Field("class_id")!, is2003: true) is var id &&
        db.Table(DbSections.Classes).ContainsKey(id) ? id : 0;
}
