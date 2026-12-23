namespace Ayumu_Yumeji.Lcf;

public sealed partial class YnfgTemplate
{
    private const int Dark = 0, Bright = 100, Second = 10;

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

    private void Begin(NewRecords records, Map map)
    {
        int started = records.Switch(Started);
        var (item, reading) = Instructions.On ? MakeInstructions(records) : default;
        var ev = Put(records.Database, map, 0, 0, "New game", EventPage.Autorun, to =>
        {
            if (Introduction.Length > 0)
            {
                to.Tint(Dark, 0);
                to.Say(Introduction);
                to.Tint(Bright, Second);
            }
            if (Instructions.On)
            {
                to.Give(item);
                to.Turn(reading, true);
            }
            to.Turn(started, true);
        });
        var done = new EventPage();
        done.Condition = done.Condition.WithSwitch(started);
        map.AddPage(ev, null, done);
    }

    private (int Item, int Reading) MakeInstructions(NewRecords records)
    {
        int reading = records.Switch(Instructions.Name);
        var to = new CommandWriter(records.Database);
        to.Say(InstructionsText);
        to.Turn(reading, false);
        records.CommonEvent(Instructions.Name, EventPage.Autorun, reading, to.Commands);
        return (records.Item(Instructions.Name, ("type", RecordUses.SwitchItem), ("uses", 0), ("switch_id", reading)), reading);
    }
}
