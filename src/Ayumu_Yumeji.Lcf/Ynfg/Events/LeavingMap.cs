namespace Ayumu_Yumeji.Lcf;

public static class LeavingMap
{
    public static EventCommand[]? Resets(EventCommand[] list, int map, EventCommand[] reset)
    {
        List<EventCommand>? made = null;
        int copied = 0;
        for (int i = 0; i < list.Length; i++)
        {
            var c = list[i];
            EventCommand[] first;
            if (c.PartyTarget is { } to && to.Map != map) first = [.. reset.Select(line => line.Moved(c.Indent))];
            else if (c.PartyMapVariable > 0)
                first =
                [
                    new(Cmd.Branch, c.Indent, [], [1, c.PartyMapVariable, 0, map, 5, 0]), .. reset.Select(line => line.Moved(c.Indent + 1)),
                    new(Cmd.End, c.Indent + 1, [], []), new(Cmd.EndBranch, c.Indent, [], []),
                ];
            else continue;
            if (AlreadyBefore(list, i, first)) continue;
            made ??= [];
            made.AddRange(list.AsSpan(copied, i - copied));
            made.AddRange(first);
            copied = i;
        }
        if (made == null) return null;
        made.AddRange(list.AsSpan(copied));
        return [.. made];
    }

    private static bool AlreadyBefore(EventCommand[] list, int line, EventCommand[] first)
    {
        for (int at = line - first.Length; at >= 0; at--)
        {
            if (CommandEdit.StandsAt(list, at, first)) return true;
            var passed = list[at + first.Length - 1];
            if (!passed.SetsVariableToNumber && !passed.TurnsOrTests) return false;
        }
        return false;
    }

    public static int[] CommonEvents(Database db, int map, EventCommand[] reset, IReadOnlySet<int>? only = null) =>
        [.. db.CommonEvents.Values.Where(common => (only?.Contains(common.Id) ?? true) && Resets(common.Commands, map, reset) != null).Select(common => common.Id)];

    public static HashSet<int>? CommonEventsRunOn(Database db, Map map, IEnumerable<int> battleCalls)
    {
        var reached = new HashSet<int>();
        var queue = new Queue<EventCommand[]>(map.Events.Values.SelectMany(e => e.Pages).Select(page => page.Commands));
        void Reach(int id)
        {
            if (db.CommonEvents.TryGetValue(id, out var common) && reached.Add(id)) queue.Enqueue(common.Commands);
        }
        foreach (int id in db.CommonEvents.Values.Where(e => e.Trigger is EventPage.Autorun or EventPage.Parallel).Select(e => e.Id).Concat(battleCalls)) Reach(id);
        while (queue.TryDequeue(out var commands))
            foreach (var c in commands)
            {
                if (c.Code == Cmd.CallCommand || c.Code == Cmd.CallEvent && c.Arg(0) > 2) return null;
                if (c.Code == Cmd.CallEvent && c.Arg(0) == 0) Reach(c.Arg(1));
            }
        return reached;
    }
}
