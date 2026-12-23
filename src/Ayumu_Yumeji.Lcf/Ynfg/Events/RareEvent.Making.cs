namespace Ayumu_Yumeji.Lcf;

public sealed partial class RareEvent
{
    private readonly record struct Roll(int Highest, int Misses, int Done, Test? Better);

    public EventCommand[] Resets(Database db, params ReadOnlySpan<int> switches)
    {
        var to = new CommandWriter(db);
        to.Set(Variable, 0);
        foreach (int shown in switches) to.Turn(shown, false);
        return to.Lines;
    }

    public List<EventChange> Make(NewRecords records, IEnumerable<int> commonEvents, out int cleared)
    {
        var db = records.Database;
        if (db.VariableName(Variable).Length == 0) records.Name(switches: false, Variable, $"Roll for {Label}");
        int misses = Grows > 0 && !Weighs ? records.Variable($"Misses for {Label}") : 0;
        int done = End != RareEnd.Never && !Weighs ? records.Switch($"{Label} {(EndsWhenUsed ? "used" : Kind == RareKind.Responds ? "responded" : "appeared")}") : 0;
        var roll = new Roll(Highest, misses, done, Weighs ? null : Better?.Invoke(records));
        var change = new MapChange(map);
        var switches = new Dictionary<string, (int Switch, int From, int To)>();
        foreach (var (page, shows) in Chosen.Select(page => (page, Shows(page))).ToList())
        {
            change.Edit(page.Event);
            var own = page.Page;
            if (Kind == RareKind.Responds) own.Commands = Responses(db, own.Commands, roll);
            else if (SwitchFor(page) is not { } name) own.Condition = own.Condition.WithVariable(Variable, shows.From);
            else
            {
                if (!switches.TryGetValue(name, out var shown)) switches[name] = shown = (records.Switch(name), shows.From, shows.To);
                own.Condition = own.Condition.WithSwitch(shown.Switch);
            }
            if (EndsWhenUsed) own.Commands = [CommandWriter.TurnsOn(done), .. own.Commands];
        }
        cleared = 0;
        if (Kind == RareKind.Responds) return change.Done();
        var resets = Resets(db, [.. switches.Values.Select(shown => shown.Switch)]);
        if (PerDream) db.SetCommands(Wakes, LeavingMap.Resets(db.Commands(Wakes), 0, resets) ?? [.. resets, .. db.Commands(Wakes)]);
        else cleared = ResetBeforeLeaving(db, change, resets, commonEvents);
        AddRoll(db, change, [.. switches.Values], roll);
        return change.Done();
    }

    private int ResetBeforeLeaving(Database db, MapChange change, EventCommand[] resets, IEnumerable<int> commonEvents)
    {
        int cleared = 0;
        foreach (var ev in map.Events.Values)
        {
            var pages = ev.Pages.ConvertAll(page => LeavingMap.Resets(page.Commands, map.Id, resets));
            if (pages.TrueForAll(commands => commands == null)) continue;
            change.Edit(ev);
            foreach (var (i, commands) in pages.Index())
                if (commands != null) ev.Pages[i].Commands = commands;
            cleared++;
        }
        foreach (int id in commonEvents)
            if (LeavingMap.Resets(db.Commands(id), map.Id, resets) is { } commands) db.SetCommands(id, commands);
        return cleared;
    }

    private void AddRoll(Database db, MapChange change, (int Switch, int From, int To)[] switches, Roll roll)
    {
        if (MapEdits.FreeSquare(map) is not var (x, y)) return;
        var to = new CommandWriter(db);
        void Once()
        {
            Write(to, roll);
            if (roll.Misses > 0 || roll.Done > 0 && !EndsWhenUsed) Tell(to, roll, null, null);
        }
        void Unless()
        {
            if (roll.Done > 0) to.If(Test.Off(roll.Done), Once, PerDream ? null : () => to.Set(Variable, 0));
            else Once();
        }
        if (PerDream) to.If(Test.Is(Variable, 0), Unless);
        else Unless();
        foreach (var (shown, from, upTo) in switches)
        {
            to.Turn(shown, false);
            to.If(Test.AtLeast(Variable, from), () =>
            {
                if (Weighs && upTo < roll.Highest) to.If(Test.AtMost(Variable, upTo), () => to.Turn(shown, true));
                else to.Turn(shown, true);
            });
        }
        to.Add(Cmd.EraseEvent);
        var page = change.Add(x, y, $"Roll for {MapEvent.DefaultName(events[0].Id)}").Pages[0];
        (page.Trigger, page.Commands) = (EventPage.Parallel, to.Commands);
    }

    private void Write(CommandWriter to, Roll roll)
    {
        void Usual() => to.Set(Variable, Operand.Random(1, roll.Highest));
        if (roll.Better is { } better) to.If(better, () => to.Set(Variable, Operand.Random(Chance - BetterChance + 1, Chance)), Usual);
        else Usual();
        if (roll.Misses > 0) to.Raise(Variable, Operand.Variable(roll.Misses));
    }

    private void Tell(CommandWriter to, Roll roll, Action? hit, Action? miss) => to.If(Test.AtLeast(Variable, Chance), () =>
    {
        if (roll.Misses > 0) to.Set(roll.Misses, 0);
        if (roll.Done > 0 && !EndsWhenUsed) to.Turn(roll.Done, true);
        hit?.Invoke();
    }, roll.Misses == 0 && miss == null ? null : () =>
    {
        if (roll.Misses > 0) to.Raise(roll.Misses, Grows);
        miss?.Invoke();
    });

    private EventCommand[] Responses(Database db, EventCommand[] own, Roll roll)
    {
        var to = new CommandWriter(db);
        if (roll.Done > 0)
        {
            to.Set(Variable, 0);
            to.If(Test.Off(roll.Done), () => Write(to, roll));
        }
        else Write(to, roll);
        Tell(to, roll, () =>
        {
            if (Runs > 0) to.Call(Runs);
        }, () => to.Add(own));
        return to.Commands;
    }
}
