namespace Ayumu_Yumeji.Lcf;

public enum ChaseStart { Attacked, AnyAttacked, EventUsed }

public enum ChaseNotices { Always, Near, OnScreen }

public enum ChaseCatch { Transfer, WakeUp, Disappear, Nothing }

public sealed record Chase
{
    public ChaseStart Start;
    public ChaseNotices Notices;
    public ChaseCatch Catch;
    public int Distance = 5, Speed, Holds, Runs, Wakes, After;
    public bool Facing, Keeps, OwnCommands;
    public EventCondition Stops;
    public Sound Noticing = Sound.None, Catching = Sound.None;
    public (int Map, int X, int Y) To;

    internal bool Apart { get; init; }
    internal int Frequency { get; set; } = CommandWriter.Quickest;
    internal EventCommand[] Resets { get; init; } = [];

    internal Chase Turned() => new()
    {
        Start = Start == ChaseStart.Attacked ? ChaseStart.AnyAttacked : ChaseStart.Attacked, Notices = Notices == ChaseNotices.Near ? ChaseNotices.OnScreen : ChaseNotices.Near,
        Catch = Catch == ChaseCatch.Nothing ? ChaseCatch.Disappear : ChaseCatch.Nothing, Distance = Distance + 1, Speed = Speed == 1 ? 2 : 1, Holds = Holds + 1, Runs = Runs + 1, Wakes = Wakes + 1,
        After = After + 1, Facing = !Facing, Keeps = !Keeps, OwnCommands = !OwnCommands, Stops = Stops.Turned(), Noticing = Noticing.Turned(), Catching = Catching.Turned(), To = (To.Map, To.X + 1, To.Y),
    };

    public bool Watches => Apart || Notices != ChaseNotices.Always || Facing || Stops.Kind != ConditionKind.None || Noticing.Plays;

    public string? Problem =>
        Catch == ChaseCatch.Transfer && To.Map == 0 ? "Pick where the player goes."
        : Catch == ChaseCatch.WakeUp && Wakes == 0 ? DreamEvents.NoWakingUp : null;

    internal void Make(EventPage page, Database db, EventCommand[] own, int hostile)
    {
        (page.Trigger, page.Layer, page.MoveSpeed, page.Commands) = (EventPage.EventTouch, EventPage.SameLayer, Speed > 0 ? Speed : page.MoveSpeed, Caught(db, own, hostile));
        (page.MoveType, page.MoveFrequency) = (EventPage.Approaching, Frequency);
    }

    private EventCommand[] Caught(Database db, EventCommand[] own, int hostile)
    {
        var to = new CommandWriter(db);
        to.Play(Catching);
        if (Holds > 0) to.Wait(Holds);
        if (OwnCommands) to.Add(own);
        if (Runs > 0) to.Call(Runs);
        switch (Catch)
        {
            case ChaseCatch.Transfer:
                to.HideScreen();
                to.Add(Resets);
                to.Teleport(To.Map, To.X, To.Y);
                to.ShowScreen();
                break;
            case ChaseCatch.WakeUp: to.Call(Wakes); break;
            case ChaseCatch.Disappear:
                if (hostile > 0) to.Turn(hostile, false);
                to.Add(Cmd.EraseEvent);
                break;
        }
        return to.Commands;
    }

    private static int Called(EventCommand[] list, int line) => line >= 0 && list[line] is { Code: Cmd.CallEvent, Indent: 0 } call && call.Arg(0) == 0 ? call.Arg(1) : 0;

    private IEnumerable<(Chase Chase, int To)> Endings(Database db, EventCommand[] list, int hostile)
    {
        int last = list.Length - 1, leaves = Array.FindLastIndex(list, c => c.Code == Cmd.Teleport && c.Indent == 0), called = Called(list, last), before = Called(list, last - 1);
        bool woken = before > 0 && DreamEvents.Wakes(db, before), both = Frequency == CommandWriter.Quickest && before > 0 && !woken;
        if (last >= 0 && list[last].Code == Cmd.EraseEvent) yield return (this with { Catch = ChaseCatch.Disappear }, last > 0 && EffectParts.Switches(list[last - 1], hostile, on: false) ? last - 1 : last);
        else if (leaves >= 0 && Array.TrueForAll(list[(leaves + 1)..], c => c.Code == Cmd.ShowScreen))
        {
            int hides = Array.FindLastIndex(list[..leaves], c => !c.Resets);
            bool fades = hides >= 0 && list[hides].Code == Cmd.EraseScreen;
            yield return (this with { Catch = ChaseCatch.Transfer, To = list[leaves].PartyTarget!.Value, Resets = fades ? list[(hides + 1)..leaves] : [] }, fades ? hides : leaves);
        }
        else if (called > 0 && (both || DreamEvents.Wakes(db, called)))
            yield return (this with { Catch = ChaseCatch.WakeUp, Wakes = called }, last);
        else if (called > 0 && woken)
            yield return (this with { Catch = ChaseCatch.WakeUp, Wakes = before }, last - 1);
        yield return (this with { Catch = ChaseCatch.Nothing }, list.Length);
    }

    internal (Chase Chase, EventCommand[] Own) Read(EffectSystem system, EventCommand[] commands, EventCommand[]? own, int hostile)
    {
        const int sounds = 1, waits = 2, calls = 4;
        var (db, list) = (system.Database, EventCommand.Body(commands).ToArray());
        (Chase Chase, EventCommand[] Own) Without(Chase chase, int to, int parts)
        {
            int from = 0;
            var read = chase with { Catching = Sound.None, Holds = 0, Runs = 0 };
            if ((parts & sounds) != 0 && from < to && list[from].Code == Cmd.PlaySound) read.Catching = Sound.Of(list[from++], db.Encoding);
            if ((parts & waits) != 0 && from < to && list[from].Code == Cmd.Wait) read.Holds = list[from++].Arg(0);
            if ((parts & calls) != 0 && from < to && Called(list, to - 1) is > 0 and var runs && (own != null || !system.TakesBack(runs, list[from..(to - 1)]))) (read.Runs, to) = (runs, to - 1);
            read.OwnCommands = from < to;
            return (read, EventCommand.Ended(list[from..to]));
        }
        var readings = Endings(db, list, hostile).SelectMany(end => Enumerable.Range(0, sounds + waits + calls + 1).Select(left => Without(end.Chase, end.To, sounds + waits + calls - left))).ToArray();
        foreach (var read in readings)
            if (EventCommand.Body(read.Chase.Caught(db, own ?? read.Own, hostile)) is var written && written.Count == list.Length && CommandEdit.StandsAt(list, 0, [.. written])) return (read.Chase, own ?? read.Own);
        var (fullest, held) = readings[0];
        if (fullest.Runs > 0 && system.TakesBack(fullest.Runs, held)) fullest.Runs = 0;
        if (own != null) fullest.OwnCommands = EventCommand.Body(held).Count(line => Array.Exists(own, line.Same)) * 2 > EventCommand.Body(held).Count;
        return (fullest, own ?? held);
    }
}
