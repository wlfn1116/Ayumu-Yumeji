namespace Ayumu_Yumeji.Lcf;

public sealed record Effect(int[] Items, int Switch, int CommonEvent, int Looks);

public static class Effects
{
    private const int SwitchItem = 10;
    private const string Worn = "Effect worn";

    public static List<Effect> Find(Database db)
    {
        var table = db.Table(DbSections.Items);
        var flag = LcfSchema.Struct("Item").Field("switch_id")!;
        var starts = db.CommonEvents.Values.Where(ce => ce.UsesSwitch && ce.Trigger is EventPage.Autorun or EventPage.Parallel).ToLookup(ce => ce.SwitchId);
        var found = new List<Effect>();
        foreach (var same in db.Items.Values.Where(i => i.Type == SwitchItem)
                     .GroupBy(i => table.TryGetValue(i.Id, out var record) ? LcfValue.Int(record, flag, db.Is2003) : 0))
            foreach (var started in starts[same.Key])
            {
                int looks = ChangesLook(db, started) ? started.Id
                    : started.Commands.Where(c => c.Code == Cmd.CallEvent && c.Arg(0) == 0).Select(c => c.Arg(1))
                        .FirstOrDefault(id => db.CommonEvents.TryGetValue(id, out var called) && ChangesLook(db, called));
                if (looks == 0) continue;
                found.Add(new Effect([.. same.Select(i => i.Id)], same.Key, started.Id, looks));
                break;
            }
        return found;
    }

    private static bool ChangesLook(Database db, CommonEvent ce) => ce.Commands.Any(c => c.Code == Cmd.HeroSprite && !IsOwnLook(db, c));

    public static bool IsOwnLook(Database db, EventCommand c) => OwnLook(db, c.Arg(0)) == (c.Text(db.Encoding), c.Arg(1));

    private static (string Name, int Place) OwnLook(Database db, int actor)
    {
        if (!db.Table(DbSections.Actors).TryGetValue(actor, out var record)) return ("", 0);
        var def = LcfSchema.Struct("Actor");
        return (record.Str(def.Field("character_name")!.Id, db.Encoding), LcfValue.Int(record, def.Field("character_index")!, db.Is2003));
    }

    public static int Make(Database db, GameIndex index, IReadOnlyCollection<Map> unsaved, string name, string graphic, int place, NumberRange? range, out bool outside)
    {
        var encoding = db.Encoding;
        int flag = NumberAllocator.Free(db, switches: true, index, unsaved, range);
        outside = range?.Holds(switches: true, flag) == false;
        db.SetName(DbSections.Switches, flag, name);
        int worn = Enumerable.Range(1, db.VariableCount).FirstOrDefault(id => db.VariableName(id) == Worn);
        if (worn == 0)
        {
            db.SetName(DbSections.Variables, worn = NumberAllocator.Free(db, switches: false, index, unsaved, range), Worn);
            outside |= range?.Holds(switches: false, worn) == false;
        }

        int item = Add(db, DbSections.Items, "Item", name, ("type", SwitchItem), ("uses", 0), ("switch_id", flag));
        var (own, ownPlace) = OwnLook(db, 1);
        int common = Add(db, DbSections.CommonEvents, "CommonEvent", name, ("trigger", EventPage.Autorun), ("switch_flag", 1), ("switch_id", flag));
        LcfValue.SetCommands(db.Table(DbSections.CommonEvents)[common], LcfSchema.Struct("CommonEvent").Field("event_commands")!,
        [
            new(Cmd.Branch, 0, [], [1, worn, 0, item, 0, 1]),
            new(Cmd.HeroSprite, 1, encoding.GetBytes(own), [1, ownPlace, 0]),
            new(Cmd.Variable, 1, [], [0, worn, worn, 0, 0, 0]),
            new(Cmd.End, 1, [], []),
            new(Cmd.Else, 0, [], []),
            new(Cmd.HeroSprite, 1, encoding.GetBytes(graphic), [1, place, 0]),
            new(Cmd.Variable, 1, [], [0, worn, worn, 0, 0, item]),
            new(Cmd.End, 1, [], []),
            new(Cmd.EndBranch, 0, [], []),
            new(Cmd.Switch, 0, [], [0, flag, flag, 1]),
        ]);
        db.Refresh();
        return item;
    }

    private static int Add(Database db, DbSection section, string type, string name, params ReadOnlySpan<(string Key, int Value)> facts)
    {
        int id = db.Count(section) + 1;
        db.Resize(section, id);
        var (record, def) = (db.Table(section)[id], LcfSchema.Struct(type));
        LcfValue.SetText(record, def.Field("name")!, name, db.Encoding);
        foreach (var (key, value) in facts) LcfValue.SetInt(record, def.Field(key)!, value);
        db.Touch(section);
        return id;
    }
}
