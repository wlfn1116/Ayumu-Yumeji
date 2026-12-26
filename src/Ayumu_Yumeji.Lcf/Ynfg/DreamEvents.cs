namespace Ayumu_Yumeji.Lcf;

public static class DreamEvents
{
    public const string FallAsleep = "Fall asleep", WakeUp = "Wake up";
    internal const string KeyPressed = "Key pressed", NoWakingUp = "Pick the common event that wakes the player up.";

    public static int WakingUp(Database db) => db.CommonEvents.Values.LastOrDefault(common => common.Name == WakeUp)?.Id ?? 0;

    internal static bool Wakes(Database db, int commonEvent)
    {
        var (waking, reviving) = (WakingUp(db), Reviving(db));
        bool Does(int id) => id == waking || db.CommonEventName(id) != FallAsleep && Array.Exists(db.Commands(id), c => LeavingMap.Leaves(c, 0) || Array.Exists(reviving, c.Calls));
        return Does(commonEvent) || EffectSystem.Calls(db.Commands(commonEvent)).Any(Does);
    }

    private static int[] Reviving(Database db) => [.. SharedEvent.Revive.Named(db).Select(common => common.Id)];

    private static bool Calls(Database db, int by, int commonEvent) => Array.Exists(db.Commands(by), c => c.Calls(commonEvent));

    internal static void BeforeWaking(Database db, int wakes, EventCommand[] lines, EventCommand[]? was = null, bool again = false) =>
        db.SetCommands(wakes, LeavingMap.OnWaking(db.Commands(wakes), lines, was, again));

    internal static void BringBackOnWaking(NewRecords records, int wakes, int dead, int before)
    {
        var db = records.Database;
        EventCommand[] Call(int id)
        {
            var to = new CommandWriter(db);
            to.Call(id);
            return to.Lines;
        }
        var known = Reviving(db);
        int reviving = Array.Find(known, id => Calls(db, wakes, id) && (wakes == before || !Calls(db, before, id)));
        if (reviving == 0)
        {
            int unused = Array.Find(known, id => id != wakes && EventCommand.Body(db.Commands(id)).Count == 1 && db.CommonEvents.Keys.All(by => by == before || !Calls(db, by, id)));
            if (unused > 0 && before > 0) BeforeWaking(db, before, [], Call(unused));
            reviving = unused > 0 && !Calls(db, before, unused) ? unused : SharedEvent.Revive.Make(records);
            BeforeWaking(db, wakes, Call(reviving));
        }
        if (!Array.Exists(db.Commands(reviving), c => EffectParts.Switches(c, dead, on: false))) db.AddCommands(reviving, [CommandWriter.Turns(dead, false)]);
    }

    internal static void StayDead(Database db, int dead, StaysDead stays)
    {
        var reviving = Reviving(db);
        foreach (int id in db.CommonEvents.Keys.Where(id => stays != StaysDead.ThisVisit || reviving.Contains(id)).ToList())
        {
            var (list, left) = (db.Commands(id), Array.FindAll(db.Commands(id), c => !c.Same(CommandWriter.Turns(dead, false).Moved(c.Indent))));
            if (left.Length < list.Length) db.SetCommands(id, left);
        }
    }
}
