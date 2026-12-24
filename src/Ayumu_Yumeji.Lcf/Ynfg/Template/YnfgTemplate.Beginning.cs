namespace Ayumu_Yumeji.Lcf;

public sealed partial class YnfgTemplate
{
    private const int Second = 10;

    private string UsualInstructions
    {
        get
        {
            string[] action = ["look at things", "open doors", .. If(Sleeps, "sleep")], menu = [.. If(WithEffects, "use effects"), .. If(SkillWorks, "wake up")];
            string[] keys =
            [
                "Arrow keys: walk", $"Z: {string.Join(", ", action)}", $"X: {(menu.Length > 0 ? string.Join(", ", menu) : "open the menu")}",
                .. If(KeyWorks, $"{GameKeys.Name(Key)}: wake up"),
            ];
            return string.Join('\n', keys);
        }
    }

    private void Begin(NewRecords records, Map map, int walking)
    {
        int started = records.Switch(Started);
        bool reads = Introduction.Length > 0 || Instructions.On;
        var (item, instructions) = Instructions.On ? MakeInstructions(records) : default;
        var ev = Put(records.Database, map, 0, 0, "New game", EventPage.Autorun, to =>
        {
            if (reads) to.Tint(CommandWriter.Dark, 0);
            to.Say(Introduction);
            if (Instructions.On)
            {
                to.Call(instructions);
                to.Give(item);
            }
            to.Call(walking);
            if (reads) to.Tint(CommandWriter.Bright, Second);
            to.Turn(started, true);
        });
        var done = new EventPage();
        done.Condition = done.Condition.WithSwitch(started);
        map.AddPage(ev, null, done);
    }

    private (int Item, int CommonEvent) MakeInstructions(NewRecords records)
    {
        int reading = records.Switch(Instructions.Name);
        var to = new CommandWriter(records.Database);
        to.Say(InstructionsText);
        to.Turn(reading, false);
        int shows = records.CommonEvent(Instructions.Name, EventPage.Autorun, reading, to.Commands);
        return (records.Item(Instructions.Name, ("type", RecordUses.SwitchItem), ("uses", 0), ("switch_id", reading)), shows);
    }

    private int MakeWalking(NewRecords records)
    {
        if (SharedEvent.Walk.In(records.Database) is > 0 and var known) return known;
        var to = new CommandWriter(records.Database);
        to.Walk(Speed);
        int walking = SharedEvent.Walk.Of(records);
        records.Database.AddCommands(walking, to.Lines);
        return walking;
    }
}
