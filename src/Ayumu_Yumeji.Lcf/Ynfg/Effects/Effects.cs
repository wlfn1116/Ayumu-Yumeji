namespace Ayumu_Yumeji.Lcf;

public sealed record Effect(int[] Items, int Switch, int CommonEvent, EffectLook Look, EffectLook? Face, Effect? With = null)
{
    public (int Item, int With) Key => (Items[0], With?.Items[0] ?? 0);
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
                EffectLook? Changed(int code) => run.Last((_, c) => EffectLook.Changes(db, c, code));
                EffectLook? Own(int code) => run.Last((id, c) => id == started.Id && c.Code == code);
                var look = Changed(Cmd.HeroSprite) ?? EffectLook.In(db, started.Id, list, parts?.Equipping ?? CommandPart.Whole(list)).FirstOrDefault() ??
                           (parts == null ? Called(db, list) : Own(Cmd.HeroSprite) ?? effect.Look);
                if (look == null) continue;
                found.Add(effect with { Look = look, Face = Changed(Cmd.HeroFace) ?? Own(Cmd.HeroFace) });
                break;
            }
        return found;
    }

    public static List<Effect> Combined(Database db, List<KnownEffect> known)
    {
        var equipped = known.ToLookup(effect => effect.Parts.Equipped);
        var ways = new Dictionary<(int Item, int With), Effect>();
        foreach (var used in known)
            foreach (var other in used.On.Select(Test.Of).OfType<Test>().Distinct().SelectMany(test => equipped[test]))
                if (Together(db, known, used, other) is { } way) ways.TryAdd(way.Key, way);
        Effect? Reversed(Effect way) => ways.GetValueOrDefault((way.Key.With, way.Key.Item));
        return [.. ways.Values.Where(way => way.Key.Item < way.Key.With || Reversed(way) == null).Select(way => Reversed(way) is { } reversed ? way with { With = reversed } : way)];
    }

    private static Effect? Together(Database db, List<KnownEffect> known, KnownEffect used, KnownEffect other)
    {
        var way = used.Effect with { With = other.Effect };
        if (KnownEffect.Of(db, way) is not { } both) return null;
        var run = CommandRun.Equipping(db, other.Effect);
        run.Play(way.CommonEvent, both.List, both.Parts.Equipping);
        if (!known.TrueForAll(effect => run.Equips(effect) == (effect == used || effect == other))) return null;
        if (run.Last((_, c) => EffectLook.Changes(db, c)) is not { } look || look.Shows(used.Effect.Look) || look.Shows(other.Effect.Look)) return null;
        return way with { Look = look, Face = run.Last((_, c) => EffectLook.Changes(db, c, Cmd.HeroFace)) };
    }

    private static EffectLook? Called(Database db, EventCommand[] list) =>
        (from id in EffectSystem.Calls(list) where db.CommonEvents.ContainsKey(id) let called = db.CommonEvents[id].Commands
         from look in EffectLook.In(db, id, called, CommandPart.Whole(called)) select look).FirstOrDefault();
}
