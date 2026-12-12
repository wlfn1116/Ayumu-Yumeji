namespace Ayumu_Yumeji.Lcf;

public readonly record struct EventChange(Map Map, int Id, MapEvent? Before, MapEvent? After);

public static class MapEdits
{
    public static bool Free(Map map, int x, int y) => map.Holds(x, y) && !map.Events.Values.Any(e => e.X == x && e.Y == y);

    public static void MakeTransfer(MapEvent ev, bool is2003, int toMap, int toX, int toY, int direction, bool hides)
    {
        ev.Pages[0].Trigger = 1;
        var teleport = new EventCommand(Cmd.Teleport, 0, [], direction >= 0 ? [toMap, toX, toY, direction] : [toMap, toX, toY]);
        ev.Pages[0].Commands = hides
            ? [.. CommandEdit.NewCommand(Cmd.EraseScreen, is2003), teleport, .. CommandEdit.NewCommand(Cmd.ShowScreen, is2003), .. ev.Pages[0].Commands]
            : [teleport, .. ev.Pages[0].Commands];
    }

    private static EventChange Added(Map map, MapEvent ev)
    {
        map.Touch(ev);
        return new EventChange(map, ev.Id, null, ev.Clone());
    }

    public static EventChange? TransferEvent(Map map, int x, int y, int toMap, int toX, int toY, int direction, bool is2003)
    {
        if (!Free(map, x, y)) return null;
        var ev = map.AddEvent(x, y);
        MakeTransfer(ev, is2003, toMap, toX, toY, direction, hides: true);
        return Added(map, ev);
    }

    public static List<EventChange> TransferPair(Map map, Map there, int x, int y, int toX, int toY, int direction, bool is2003, out string? note)
    {
        note = null;
        var changes = new List<EventChange>();
        if (!Free(map, x, y)) return changes;
        if (!ReferenceEquals(map, there) || (toX, toY) != (x, y))
        {
            if (!Free(there, toX, toY)) note = $"Map {there.Id:0000} already has an event at ({toX}, {toY}), so no door back was made.";
            else
            {
                var back = there.AddEvent(toX, toY);
                MakeTransfer(back, is2003, map.Id, x, y, direction >= 0 ? 0 : -1, hides: true);
                changes.Add(Added(there, back));
            }
        }
        if (TransferEvent(map, x, y, there.Id, toX, toY, direction, is2003) is { } door) changes.Add(door);
        return changes;
    }

    public static List<EventChange> EdgeExits(Map map, Map there, int x, int y, int toX, int toY, bool is2003)
    {
        var changes = new List<EventChange>();
        if (ReferenceEquals(map, there)) return changes;
        bool across = x == 0 || x == map.Width - 1;
        int length = across ? map.Height : map.Width, otherLength = across ? there.Height : there.Width;
        int shift = across ? toY - y : toX - x;
        (int X, int Y) Here(int i) => across ? (x, i) : (i, y);
        (int X, int Y) Edge(int i) => across ? (x == 0 ? there.Width - 1 : 0, i) : (i, y == 0 ? there.Height - 1 : 0);
        (int X, int Y) Into(int i) => across ? (x == 0 ? there.Width - 2 : 1, i) : (i, y == 0 ? there.Height - 2 : 1);
        (int X, int Y) Back(int i) => across ? (x == 0 ? 1 : map.Width - 2, i) : (i, y == 0 ? 1 : map.Height - 2);
        for (int i = 0; i < length; i++)
        {
            var (hx, hy) = Here(i);
            if (!Free(map, hx, hy)) continue;
            var (ix, iy) = Into(Math.Clamp(i + shift, 0, otherLength - 1));
            var ev = map.AddEvent(hx, hy);
            MakeTransfer(ev, is2003, there.Id, ix, iy, -1, hides: false);
            changes.Add(Added(map, ev));
        }
        for (int i = 0; i < otherLength; i++)
        {
            var (ex, ey) = Edge(i);
            if (!Free(there, ex, ey)) continue;
            var (bx, by) = Back(Math.Clamp(i - shift, 0, length - 1));
            var ev = there.AddEvent(ex, ey);
            MakeTransfer(ev, is2003, map.Id, bx, by, -1, hides: false);
            changes.Add(Added(there, ev));
        }
        return changes;
    }

    public static List<EventChange> KeepPaired(Map map, MapEvent ev, int wasX, int wasY, Func<int, Map?> mapOf)
    {
        var changes = new List<EventChange>();
        var targets = ev.Pages.SelectMany(p => p.Commands).Where(c => c.Code == Cmd.Teleport).Select(c => (Map: c.Arg(0), X: c.Arg(1), Y: c.Arg(2))).Distinct().ToList();
        foreach (var (toMap, toX, toY) in targets)
        {
            if (mapOf(toMap) is not { } other) continue;
            foreach (var partner in other.Events.Values.Where(e => (e.X, e.Y) == (toX, toY) && e != ev).ToList())
            {
                var before = partner.Clone();
                bool changed = false;
                foreach (var page in partner.Pages)
                    for (int i = 0; i < page.Commands.Length; i++)
                        if (page.Commands[i] is { Code: Cmd.Teleport } c && (c.Arg(0), c.Arg(1), c.Arg(2)) == (map.Id, wasX, wasY))
                        {
                            int[] args = [.. c.Args];
                            (args[1], args[2]) = (ev.X, ev.Y);
                            page.Commands[i] = new EventCommand(c.Code, c.Indent, c.RawText, args);
                            changed = true;
                        }
                if (!changed) continue;
                other.Touch(partner);
                changes.Add(new EventChange(other, partner.Id, before, partner.Clone()));
            }
        }
        return changes;
    }

    public static List<EventChange> Scatter(Map map, MapEvent copy, int cx, int cy, int copies, int within, Func<int, int, bool> standable, Random random)
    {
        var room = new List<(int X, int Y)>();
        for (int y = Math.Max(0, cy - within); y <= Math.Min(map.Height - 1, cy + within); y++)
            for (int x = Math.Max(0, cx - within); x <= Math.Min(map.Width - 1, cx + within); x++)
                if (Free(map, x, y) && standable(x, y)) room.Add((x, y));
        var changes = new List<EventChange>();
        for (int i = 0; i < copies && room.Count > 0; i++)
        {
            int at = random.Next(room.Count);
            var (x, y) = room[at];
            (room[at], room[^1]) = (room[^1], room[at]);
            room.RemoveAt(room.Count - 1);
            changes.Add(Added(map, map.AddCopy(copy, x, y)));
        }
        return changes;
    }

    public static List<EventChange> MakeRare(Map map, MapEvent ev, int chance, int variable, out string? why)
    {
        why = null;
        if (!ev.Pages.Exists(page => (page.Condition.Flags & PageCondition.UsesVariable) == 0))
        {
            why = $"EV{ev.Id:0000}: every page already has a variable condition, so it wasn't made rare.";
            return [];
        }
        (int X, int Y)? spot = null;
        for (int y = 0; y < map.Height && spot == null; y++)
            for (int x = 0; x < map.Width && spot == null; x++)
                if (Free(map, x, y)) spot = (x, y);
        if (spot is not { } at)
        {
            why = $"Map {map.Id:0000} has no free square for the event that rolls the chance, so EV{ev.Id:0000} wasn't made rare.";
            return [];
        }
        var before = ev.Clone();
        foreach (var page in ev.Pages)
        {
            var c = page.Condition;
            if ((c.Flags & PageCondition.UsesVariable) == 0)
                page.Condition = c with { Flags = c.Flags | PageCondition.UsesVariable, Variable = variable, Value = chance, Operator = 1 };
        }
        map.Touch(ev);
        var roll = map.AddEvent(at.X, at.Y);
        roll.Name = $"Roll for EV{ev.Id:0000}";
        roll.Pages[0].Trigger = 4;
        roll.Pages[0].Commands =
        [
            new EventCommand(Cmd.Variable, 0, [], [0, variable, variable, 0, 3, 1, chance]),
            new EventCommand(Cmd.EraseEvent, 0, [], []),
            .. roll.Pages[0].Commands,
        ];
        return [new EventChange(map, ev.Id, before, ev.Clone()), Added(map, roll)];
    }

    public static EventChange MakeChaser(Map map, MapEvent ev, int toMap, int toX, int toY, bool is2003)
    {
        var before = ev.Clone();
        var page = ev.Pages[0];
        (page.Trigger, page.Layer, page.MoveType, page.MoveFrequency) = (2, 1, 4, Math.Max(page.MoveFrequency, 6));
        page.Commands =
        [
            .. CommandEdit.NewCommand(Cmd.EraseScreen, is2003),
            new EventCommand(Cmd.Teleport, 0, [], [toMap, toX, toY]),
            .. CommandEdit.NewCommand(Cmd.ShowScreen, is2003),
            new EventCommand(Cmd.EmptyLine, 0, [], []),
        ];
        map.Touch(ev);
        return new EventChange(map, ev.Id, before, ev.Clone());
    }

    public static byte[] TemplateBytes(Map map, MapEvent ev) => map.EventBytes(ev);

    public static EventChange? PlaceTemplate(Map map, byte[] template, int x, int y)
    {
        if (!Free(map, x, y) || map.AddFromBytes(template, x, y) is not { } ev) return null;
        if (ev.Name.Length == 6 && ev.Name.StartsWith("EV", StringComparison.Ordinal) && ev.Name[2..].All(char.IsAsciiDigit)) ev.Name = $"EV{ev.Id:0000}";
        return Added(map, ev);
    }
}
