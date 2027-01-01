namespace Ayumu_Yumeji.Lcf;

public readonly record struct RecordUse(DbSection Section, int Id, string What);

public static class RecordUses
{
    internal const int SwitchItem = 10, SwitchSkill = 3;
    private const int WhenSwitchOn = 1, CastsSkill = 1;

    private static int Int(ChunkList record, DbSection section, string key, bool is2003) => Int(record, section.Struct, key, is2003);

    private static int Int(ChunkList record, string of, string key, bool is2003) => LcfValue.Int(record, LcfSchema.Struct(of).Field(key)!, is2003);

    private static List<KeyValuePair<int, ChunkList>> Rows(ChunkList record, DbSection section, string key) =>
        LcfIO.Readable(() => LcfIO.ReadItems(record.Get(LcfSchema.Struct(section.Struct).Field(key)!.Id))) ?? [];

    public static IEnumerable<RecordUse> Of(Database db, DbSection section, int id) =>
        (section == DbSections.Elements || section == DbSections.States ? Marks(db, id, section == DbSections.Elements)
            : Numbered(db, section).Where(use => use.Id == id).Select(use => use.By)).Distinct();

    internal static IEnumerable<(int Id, RecordUse By)> Numbered(Database db, DbSection section) =>
        section == DbSections.Switches ? Switches(db)
            : section == DbSections.Skills ? Skills(db)
            : section == DbSections.Items ? Items(db)
            : section == DbSections.Actors ? Actors(db)
            : section == DbSections.CommonEvents ? CommonEvents(db) : [];

    public static string Nothing(GameIndex? index, DatabaseLists db, DbSection section) =>
        $"nothing {(index?.Failed.Count > 0 || db.ReadInPart ? "that could be read" : "in the game")} uses it{(index?.ByVariable.Contains(section) == true ? ", unless a variable holds its number" : "")}.";

    internal static IEnumerable<(int Switch, RecordUse By)> Switches(DatabaseLists db)
    {
        foreach (var section in (DbSection[])[DbSections.Items, DbSections.Skills, DbSections.Enemies])
            foreach (var (id, record) in db.Table(section))
                foreach (var (held, what) in Switches(section, record, db.Is2003)) yield return (held, new RecordUse(section, id, what));
    }

    internal static IEnumerable<(int Switch, string What)> Switches(DbSection section, ChunkList record, bool is2003)
    {
        if (section == DbSections.Items && Int(record, section, "type", is2003) == SwitchItem ||
            section == DbSections.Skills && Int(record, section, "type", is2003) == SwitchSkill)
            yield return (Int(record, section, "switch_id", is2003), "turns ON");
        if (section == DbSections.CommonEvents && Int(record, section, "switch_flag", is2003) != 0) yield return (Int(record, section, "switch_id", is2003), "if ON");
        if (section != DbSections.Enemies) yield break;
        var actions = Rows(record, section, "actions");
        int Read(ChunkList action, string key) => Int(action, "EnemyAction", key, is2003);
        foreach (var (_, action) in actions)
            if (Read(action, "condition_type") == WhenSwitchOn) yield return (Read(action, "switch_id"), "if ON");
        foreach (var (_, action) in actions)
            if (Read(action, "switch_on") != 0) yield return (Read(action, "switch_on_id"), "turns ON");
        foreach (var (_, action) in actions)
            if (Read(action, "switch_off") != 0) yield return (Read(action, "switch_off_id"), "turns OFF");
    }

    private static IEnumerable<RecordUse> Marks(Database db, int id, bool element)
    {
        if (id < 1) yield break;
        string set = element ? "attribute_set" : "state_set";
        bool Marked(ChunkList record, FieldDef? field) =>
            field != null && record.Get(field.Id) is { } marks && id - 1 < marks.Length && marks.Span[id - 1] != 0;

        foreach (var section in (DbSection[])[DbSections.Skills, DbSections.Items, DbSections.Actors, DbSections.Classes, DbSections.Enemies, DbSections.States])
        {
            var def = LcfSchema.Struct(section.Struct);
            var (marks, ranks) = (def.Field(section == DbSections.Skills ? element ? "attribute_effects" : "state_effects" : set), def.Field(element ? "attribute_ranks" : "state_ranks"));
            var own = section == DbSections.States ? element ? null : def.Field("easyrpg_immune_states")
                : def.Field((section == DbSections.Actors ? "easyrpg_unarmed_" : "easyrpg_") + set);
            foreach (var (record, fields) in db.Table(section))
            {
                if (Marked(fields, marks)) yield return new RecordUse(section, record, Does(section, fields, marks!, element, db.Is2003));
                if (ranks != null && LcfValue.Numbers(fields, ranks) is var held && id - 1 < held.Length && held[id - 1] != RecordFields.UsualRank(ranks))
                    yield return new RecordUse(section, record, "rate " + RecordFields.Ranks[Math.Clamp(held[id - 1], 0, 4)]);
                if (Marked(fields, own)) yield return new RecordUse(section, record, section == DbSections.States ? "removes" : element ? "attack element" : "inflicts");
            }
        }
    }

    private static string Does(DbSection section, ChunkList record, FieldDef marks, bool element, bool is2003)
    {
        int type = Int(record, section, "type", is2003);
        if (!RecordFields.Used(section, marks.Key, type)) return element ? "element" : "state";
        if (element) return section == DbSections.Items && type > 1 ? "resists" : section == DbSections.Skills && RecordFields.HelpsAllies(record, is2003) ? "elemental defense" : "attack element";
        bool reversed = is2003 && Int(record, section, "reverse_state_effect", is2003) != 0;
        return Words.Small(RecordFields.StateEffects(section, record, is2003)[reversed ? 1 : 0]) + "s";
    }

    private static IEnumerable<(int, RecordUse)> Skills(Database db)
    {
        foreach (var section in (DbSection[])[DbSections.Actors, DbSections.Classes])
            foreach (var (record, fields) in db.Table(section))
                foreach (var (_, learned) in Rows(fields, section, "skills"))
                    yield return (Int(learned, "Learning", "skill_id", db.Is2003), new RecordUse(section, record, $"learns at level {Int(learned, "Learning", "level", db.Is2003)}"));
        foreach (var (item, fields) in db.Table(DbSections.Items))
        {
            string? what = Int(fields, DbSections.Items, "type", db.Is2003) switch
            {
                >= 1 and <= 5 when db.Is2003 && Int(fields, DbSections.Items, "use_skill", db.Is2003) != 0 => "uses",
                7 => "teaches",
                9 => "uses",
                _ => null,
            };
            if (what != null) yield return (Int(fields, DbSections.Items, "skill_id", db.Is2003), new RecordUse(DbSections.Items, item, what));
        }
        foreach (var (enemy, fields) in db.Table(DbSections.Enemies))
            foreach (var (_, action) in Rows(fields, DbSections.Enemies, "actions"))
                if (Int(action, "EnemyAction", "kind", db.Is2003) == CastsSkill)
                    yield return (Int(action, "EnemyAction", "skill_id", db.Is2003), new RecordUse(DbSections.Enemies, enemy, "uses"));
    }

    private static IEnumerable<(int, RecordUse)> Items(Database db)
    {
        var worn = LcfSchema.Struct("Actor").Field("initial_equipment")!;
        foreach (var (actor, fields) in db.Table(DbSections.Actors))
            if (fields.Get(worn.Id) is { } held)
                foreach (short item in LcfIO.Numbers<short>(held)) yield return (item, new RecordUse(DbSections.Actors, actor, "starting equipment"));
        foreach (var (enemy, fields) in db.Table(DbSections.Enemies))
            yield return (Int(fields, DbSections.Enemies, "drop_id", db.Is2003), new RecordUse(DbSections.Enemies, enemy, "drops"));
    }

    private static IEnumerable<(int, RecordUse)> Actors(Database db)
    {
        foreach (int actor in Database.InitialParty(db.Single(DbSections.System).Get(LcfSchema.Struct("System").Field("party")!.Id)))
            yield return (actor, new RecordUse(DbSections.System, 0, "initial party"));
    }

    private static IEnumerable<(int, RecordUse)> CommonEvents(Database db)
    {
        if (!db.Is2003) yield break;
        var battle = db.Single(DbSections.Battle);
        if (Int(battle, DbSections.Battle, "death_handler", true) != 0)
            yield return (Int(battle, DbSections.Battle, "death_event", true), new RecordUse(DbSections.Battle, 0, "death handler"));
    }
}
