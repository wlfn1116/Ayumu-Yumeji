namespace Ayumu_Yumeji.Lcf;

public sealed record Effect(int[] Items, int Switch, int CommonEvent, EffectLook Look, EffectLook? Face);

internal static class Effects
{
    public const string UsableOnMap = "occasion_field2";

    public static bool Usable(Database db, int item) =>
        db.Table(DbSections.Items).TryGetValue(item, out var record) && LcfValue.Int(record, LcfSchema.Struct("Item").Field(UsableOnMap)!, db.Is2003) != 0;

    public static List<Effect> Find(Database db)
    {
        var table = db.Table(DbSections.Items);
        var flag = LcfSchema.Struct("Item").Field("switch_id")!;
        var starts = db.CommonEvents.Values.Where(ce => ce.UsesSwitch && ce.Trigger is EventPage.Autorun or EventPage.Parallel).ToLookup(ce => ce.SwitchId);
        var found = new List<Effect>();
        foreach (var same in db.Items.Values.Where(i => i.Type == RecordUses.SwitchItem)
                     .GroupBy(i => table.TryGetValue(i.Id, out var record) ? LcfValue.Int(record, flag, db.Is2003) : 0))
            foreach (var started in starts[same.Key])
            {
                var list = started.Commands;
                var parts = EffectParts.Of(list);
                var effect = new Effect([.. same.Select(i => i.Id).OrderByDescending(id => Usable(db, id))], same.Key, started.Id, EffectLook.Usual(db, started.Id), null);
                var played = CommandRun.Equipping(db, effect).Played;
                EffectLook? Last(Func<int, EventCommand, bool> which) =>
                    played.FindLast(line => which(line.CommonEvent, line.Command)) is { Command: { } c } line ? EffectLook.At(db, line.CommonEvent, line.Line, c) : null;
                EffectLook? Changed(int code) => Last((_, c) => EffectLook.Changes(db, c, code));
                EffectLook? Own(int code) => Last((id, c) => id == started.Id && c.Code == code);
                var look = Changed(Cmd.HeroSprite) ?? EffectLook.In(db, started.Id, list, parts?.Equipping ?? CommandPart.Whole(list)).FirstOrDefault() ??
                           (parts == null ? Called(db, list) : Own(Cmd.HeroSprite) ?? effect.Look);
                if (look == null) continue;
                found.Add(effect with { Look = look, Face = Changed(Cmd.HeroFace) ?? Own(Cmd.HeroFace) });
                break;
            }
        return found;
    }

    private static EffectLook? Called(Database db, EventCommand[] list) =>
        (from id in EffectSystem.Calls(list) where db.CommonEvents.ContainsKey(id) let called = db.CommonEvents[id].Commands
         from look in EffectLook.In(db, id, called, CommandPart.Whole(called)) select look).FirstOrDefault();
}
