namespace Ayumu_Yumeji.Lcf;

public static class LeavingMap
{
    public static EventCommand[]? Resets(EventCommand[] list, int map, EventCommand[] reset, EventCommand[]? was = null, bool again = false)
    {
        var made = list;
        for (int i = list.Length - 1; i >= 0; i--)
        {
            if (!Leaves(made[i], map)) continue;
            EventCommand[] wanted = Before(made[i], map, reset), known = Before(made[i], map, was ?? []);
            if (known.Length > 0 && Standing(made, i, known) is >= 0 and var at)
            {
                if (known.Length == wanted.Length && CommandEdit.StandsAt(made, at, wanted)) continue;
                made = [.. made[..at], .. wanted, .. made[(at + known.Length)..]];
                i += wanted.Length - known.Length;
            }
            else if (!again && wanted.Length > 0 && Standing(made, i, wanted) < 0) made = [.. made[..i], .. wanted, .. made[i..]];
        }
        return made == list ? null : made;
    }

    internal static EventCommand[] Resetting(EventCommand[] list, int map, EventCommand[][] resets) => resets.Aggregate(list, (made, reset) => Resets(made, map, reset) ?? made);

    internal static EventCommand[] OnWaking(EventCommand[] list, EventCommand[] reset, EventCommand[]? was = null, bool again = false)
    {
        if (Array.Exists(list, c => Leaves(c, 0))) return Resets(list, 0, reset, was, again) ?? list;
        if (was != null && Standing(list, list.Length, was) is >= 0 and var at) return [.. list[..at], .. reset, .. list[(at + was.Length)..]];
        return again || reset.Length == 0 || Standing(list, list.Length, reset) >= 0 ? list : [.. reset, .. list];
    }

    internal static bool Leaves(EventCommand c, int map) => c.PartyTarget is { } to ? to.Map != map : c.PartyMapVariable > 0;

    private static EventCommand[] Before(EventCommand c, int map, EventCommand[] reset) =>
        reset.Length == 0 ? [] : c.PartyTarget != null ? [.. reset.Select(line => line.Moved(c.Indent))]
        :
        [
            new(Cmd.Branch, c.Indent, [], [1, c.PartyMapVariable, 0, map, 5, 0]), .. reset.Select(line => line.Moved(c.Indent + 1)),
            new(Cmd.End, c.Indent + 1, [], []), new(Cmd.EndBranch, c.Indent, [], []),
        ];

    private static int Standing(EventCommand[] list, int line, EventCommand[] block)
    {
        int depth = block[0].Indent;
        for (int at = line - 1; at >= 0 && list[at].Indent >= depth; at--)
            if (CommandEdit.StandsAt(list, at, block) && at + block.Length <= line) return at;
            else if (list[at].Indent == depth && (list[at].PartyTarget != null || list[at].PartyMapVariable > 0)) break;
        return -1;
    }

    public static int[] CommonEvents(Database db, int map) => [.. db.CommonEvents.Values.Where(common => Array.Exists(common.Commands, c => Leaves(c, map))).Select(common => common.Id)];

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
