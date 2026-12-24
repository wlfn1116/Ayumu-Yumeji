namespace Ayumu_Yumeji.Lcf;

public static class DreamEvents
{
    public const string FallAsleep = "Fall asleep", WakeUp = "Wake up";
    internal const string KeyPressed = "Key pressed", NoWakingUp = "Pick the common event that wakes the player up.";

    public static int WakingUp(Database db) => db.CommonEvents.Values.LastOrDefault(common => common.Name == WakeUp)?.Id ?? 0;

    internal static bool Wakes(Database db, int commonEvent) => commonEvent == WakingUp(db) || SharedEvent.Revive.In(db) is > 0 and var reviving && Array.Exists(db.Commands(commonEvent), c => c.Calls(reviving));

    internal static void BeforeWaking(Database db, int wakes, EventCommand[] lines, EventCommand[]? was = null, bool again = false) =>
        db.SetCommands(wakes, LeavingMap.OnWaking(db.Commands(wakes), lines, was, again));

    internal static void BringBackOnWaking(NewRecords records, int wakes, int dead)
    {
        var db = records.Database;
        int reviving = SharedEvent.Revive.Of(records);
        if (!Array.Exists(db.Commands(reviving), c => EffectParts.Switches(c, dead, on: false))) db.AddCommands(reviving, [CommandWriter.Turns(dead, false)]);
        var to = new CommandWriter(db);
        to.Call(reviving);
        if (!Array.Exists(db.Commands(wakes), c => c.Calls(reviving))) BeforeWaking(db, wakes, to.Lines);
    }

    internal static void StayDead(Database db, int dead)
    {
        if (SharedEvent.Revive.In(db) is > 0 and var reviving) db.SetCommands(reviving, Array.FindAll(db.Commands(reviving), c => !c.Same(CommandWriter.Turns(dead, false))));
    }
}
