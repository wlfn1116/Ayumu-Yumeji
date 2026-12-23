namespace Ayumu_Yumeji.Lcf;

public sealed partial class EffectDetails
{
    private const int CheckPause = 5;

    private static bool AsksMap(EventCommand c) => c.Code == Cmd.Variable && c.Arg(4) == 6 && c.Arg(5) == MapEvent.Player && c.Arg(6) == Operand.MapId;

    private static int RefusingAt(EventCommand[] list, int equipped)
    {
        for (int line = 1; line < list.Length; line++)
            if (AsksMap(list[line]) && Test.Of(list[line - 1])?.OffSwitch == equipped) return line;
        return -1;
    }

    internal static bool StartsWithMaps(EventCommand[] list, int equipped) => RefusingAt(list, equipped) == 1;

    private int CheckingAt(EventCommand[] list) =>
        Array.FindIndex(list, AsksMap) is >= 0 and var asks && MapTests(list, asks, on: true).Tests.Count > 0 ? asks : -1;

    private (OrderedDictionary<int, EventCommand[]> Tests, int End) MapTests(EventCommand[] list, int asks, bool on)
    {
        var tests = new OrderedDictionary<int, EventCommand[]>();
        int end = asks + 1;
        while (end < list.Length && Test.Of(list[end])?.Exactly is var (variable, map) && variable == list[asks].Arg(1))
        {
            var test = list[end..CommandEdit.End(list, end)];
            if (!Array.Exists(test, c => EffectParts.Switches(c, _effect.Switch, on))) break;
            tests.TryAdd(map, test);
            end += test.Length;
        }
        return (tests, end);
    }

    private EventCommand[] Testing(EventCommand[] list, int asks, bool on, int[] maps)
    {
        var (tests, end) = MapTests(list, asks, on);
        return [.. list[..(asks + 1)], .. maps.SelectMany(map => tests.TryGetValue(map, out var held) ? held : New(map)), .. list[end..]];

        IEnumerable<EventCommand> New(int map)
        {
            var to = new CommandWriter(_db);
            to.If(Test.Is(list[asks].Arg(1), map), () => to.Turn(_effect.Switch, on));
            return to.Lines.Select(c => c.Moved(list[asks].Indent));
        }
    }

    public int[] ForbiddenMaps =>
        Equipped > 0 && _db.Commands(_effect.CommonEvent) is var list && RefusingAt(list, Equipped) is > 0 and var asks ? [.. MapTests(list, asks, on: false).Tests.Keys] : [];

    private EventCommand[] Refusing(int here)
    {
        var to = new CommandWriter(_db);
        to.If(Test.Off(Equipped), () =>
        {
            to.Set(here, Operand.Of(MapEvent.Player, Operand.MapId));
            to.If(Test.Off(_effect.Switch), () =>
            {
                to.Play(Sound.Buzzer(_db));
                to.Add(Cmd.EndEvent);
            });
        });
        return to.Lines;
    }

    public void Forbid(NewRecords records, int[] maps)
    {
        var list = _db.Commands(_effect.CommonEvent);
        if (RefusingAt(list, Equipped) < 0) list = [.. Refusing(records.SharedVariable("Map the player is on")), .. list];
        int asks = RefusingAt(list, Equipped), here = list[asks].Arg(1);
        list = Testing(list, asks, on: false, maps);
        if (CommandEdit.StandsAt(list, asks - 1, Refusing(here))) list = CommandEdit.Remove(list, asks - 1);
        _db.SetCommands(_effect.CommonEvent, list);

        if (_checks > 0)
        {
            var checks = _db.Commands(_checks);
            int at = CheckingAt(checks);
            Keep(_checks, Testing(checks, at, on: true, maps), checks[at].Arg(1));
        }
        else if (maps.Length > 0)
        {
            var to = new CommandWriter(_db);
            to.Set(here, Operand.Of(MapEvent.Player, Operand.MapId));
            to.Wait(CheckPause);
            Add(records, "forbidden maps", Testing(to.Commands, 0, on: true, maps));
        }
    }
}
