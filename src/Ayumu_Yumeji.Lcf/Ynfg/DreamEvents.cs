namespace Ayumu_Yumeji.Lcf;

public static class DreamEvents
{
    public const string FallAsleep = "Fall asleep", WakeUp = "Wake up";
    internal const string KeyPressed = "Key pressed", NoWakingUp = "Pick the common event that wakes the player up.";

    public static int WakingUp(Database db) => db.CommonEvents.Values.LastOrDefault(common => common.Name == WakeUp)?.Id ?? 0;

    internal static void BeforeWaking(Database db, int wakes, EventCommand[] lines) =>
        db.SetCommands(wakes, LeavingMap.Resets(db.Commands(wakes), 0, lines) ?? [.. lines, .. db.Commands(wakes)]);

    internal static void BringBackOnWaking(NewRecords records, int wakes, int dead)
    {
        var db = records.Database;
        int reviving = SharedEvent.Revive.Of(records);
        if (!Array.Exists(db.Commands(reviving), c => EffectParts.Switches(c, dead, on: false))) db.AddCommands(reviving, [CommandWriter.Turns(dead, false)]);
        var to = new CommandWriter(db);
        to.Call(reviving);
        if (!Array.Exists(db.Commands(wakes), c => c.Calls(reviving))) BeforeWaking(db, wakes, to.Lines);
    }
}
