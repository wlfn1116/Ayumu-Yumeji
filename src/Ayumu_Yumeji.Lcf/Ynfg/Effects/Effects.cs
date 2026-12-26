namespace Ayumu_Yumeji.Lcf;

public sealed record Effect(int[] Items, int Switch, int CommonEvent, EffectLook Look, EffectLook? Face, Effect? With = null, Effect? MadeOf = null)
{
    public (int Item, int With) Key => (Items[0], With?.Items[0] ?? 0);

    internal Effect? OtherWay => (MadeOf ?? With) is { With: not null } way ? way : null;

    public IEnumerable<int> EquippedBy => [CommonEvent, .. OtherWay?.EquippedBy ?? []];

    public bool LooksLike(Effect other) =>
        Key == other.Key && Look.Shows(other.Look) && (Face?.Graphic, Face?.Place) == (other.Face?.Graphic, other.Face?.Place);
}

internal static class Effects
{
    public const string UsableOnMap = "occasion_field2";

    public static bool Usable(Database db, int item) =>
        db.Items.TryGetValue(item, out var known) && known.Type == RecordUses.SwitchItem &&
        db.Table(DbSections.Items).TryGetValue(item, out var record) && LcfValue.Int(record, LcfSchema.Struct("Item").Field(UsableOnMap)!, db.Is2003) != 0;

    public static ILookup<int, CommonEvent> Started(Database db) =>
        db.CommonEvents.Values.Where(common => common.UsesSwitch && common.Trigger is EventPage.Autorun or EventPage.Parallel).ToLookup(common => common.SwitchId);

    public static List<Effect> Find(Database db)
    {
        var table = db.Table(DbSections.Items);
        var flag = LcfSchema.Struct("Item").Field("switch_id")!;
        var starts = Started(db);
        var copies = EffectSwaps.Copies(db);
        var found = new List<Effect>();
        foreach (var same in db.Items.Values.Where(i => i.Type == RecordUses.SwitchItem)
                     .GroupBy(i => table.TryGetValue(i.Id, out var record) ? LcfValue.Int(record, flag, db.Is2003) : 0))
            foreach (var started in starts[same.Key])
            {
                var list = started.Commands;
                var parts = EffectParts.Of(list);
                int[] items = [.. same.Select(i => i.Id).OrderByDescending(id => Usable(db, id))];
                var effect = new Effect([.. items.Union(copies[items[0]])], same.Key, started.Id, EffectLook.Usual(db, started.Id), null);
                var run = CommandRun.Equipping(db, effect);
                var look = run.Last((_, c) => EffectLook.Changes(db, c)) ?? EffectLook.In(db, started.Id, list, parts?.Equipping ?? CommandPart.Whole(list)).FirstOrDefault() ??
                           (parts == null ? Called(db, list) : run.Last((id, c) => id == started.Id && c.Code == Cmd.HeroSprite) ?? effect.Look);
                if (look == null) continue;
                found.Add(effect with { Look = look, Face = run.Face(started.Id) });
                break;
            }
        return found;
    }

    public static List<Effect> Combined(Database db, List<KnownEffect> known)
    {
        var equipped = known.ToLookup(effect => effect.Parts.Equipped);
        var ways = new Dictionary<(int Item, int With), (Effect Effect, Effect? Own)>();
        foreach (var used in known)
            foreach (var other in used.On.Select(Test.Of).OfType<Test>().Distinct().SelectMany(test => equipped[test]))
                if (Together(db, known, used, other) is { } way) ways.TryAdd(way.Effect.Key, way);
        var combined = new List<Effect>();
        foreach (var (way, own) in ways.Values)
        {
            Effect? reversed = ways.GetValueOrDefault((way.Key.With, way.Key.Item)).Effect;
            if (reversed != null && way.Key.Item > way.Key.With) continue;
            var both = reversed == null ? way : way with { With = reversed };
            combined.Add(own == null || combined.Exists(effect => effect.Key == own.Key) ? both : own with { MadeOf = both });
        }
        return combined;
    }

    private static (Effect Effect, Effect? Own)? Together(Database db, List<KnownEffect> known, KnownEffect used, KnownEffect other)
    {
        var way = used.Effect with { With = other.Effect };
        if (KnownEffect.Of(db, way) is not { } both) return null;
        var run = CommandRun.Equipping(db, other.Effect);
        run.Play(way.CommonEvent, both.List, both.Parts.Equipping);
        var equips = known.FindAll(run.Equips);
        if (!equips.Remove(used) || !equips.Remove(other)) return null;
        if (run.Last((_, c) => EffectLook.Changes(db, c)) is not { } look || look.Shows(used.Effect.Look) || look.Shows(other.Effect.Look)) return null;
        way = way with { Look = look, Face = run.Face(way.CommonEvent) };
        return equips switch { [] => (way, null), [var own] when look.Shows(own.Effect.Look) => (way, own.Effect), _ => null };
    }

    private static EffectLook? Called(Database db, EventCommand[] list) =>
        (from id in EffectSystem.Calls(list) where db.CommonEvents.ContainsKey(id) let called = db.CommonEvents[id].Commands
         from look in EffectLook.In(db, id, called, CommandPart.Whole(called)) select look).FirstOrDefault();
}
