namespace Ayumu_Yumeji.Lcf;

public static class DreamEvents
{
    public const string FallAsleep = "Fall asleep", WakeUp = "Wake up";
    internal const string KeyPressed = "Key pressed";

    public static int WakingUp(Database db) => db.CommonEvents.Values.LastOrDefault(common => common.Name == WakeUp)?.Id ?? 0;
}
