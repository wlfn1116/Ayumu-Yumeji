using System.Text;

namespace Ayumu_Yumeji.Lcf;

public static class MapEdits
{
    public static bool Free(Map map, int x, int y) => Free(map, [(x, y)]);

    public static bool Free(Map map, IReadOnlyCollection<(int X, int Y)> squares, IEnumerable<MapEvent>? leaving = null, bool around = false)
    {
        var taken = new HashSet<(int X, int Y)>();
        foreach (var (x, y) in squares.Distinct())
        {
            var square = map.Square(x, y, around);
            if (!map.Holds(square.X, square.Y) || !taken.Add(square)) return false;
        }
        var gone = leaving?.ToHashSet();
        return !map.Events.Values.Any(e => taken.Contains((e.X, e.Y)) && gone?.Contains(e) != true);
    }

    public static IEnumerable<(int X, int Y)> FreeSquares(Map map)
    {
        var taken = map.Events.Values.Select(ev => (ev.X, ev.Y)).ToHashSet();
        for (int y = 0; y < map.Height; y++)
            for (int x = 0; x < map.Width; x++)
                if (!taken.Contains((x, y))) yield return (x, y);
    }

    public static (int X, int Y)? FreeSquare(Map map) => FreeSquares(map).Cast<(int, int)?>().FirstOrDefault();

    public static string? RenumberProblem(Map map, int to, bool is2003) =>
        to < 1 || to > MapEvent.MostId ? $"Event numbers go from 1 to {MapEvent.MostId}."
        : map.Events.ContainsKey(to) ? $"EV{to:0000} already exists."
        : map.Events.Values.Any(other => other.Pages.Any(page => EventNumbers.Uses(page.Commands, map.Id, to, is2003))) ? $"Commands on this map already refer to EV{to:0000}." : null;

    public static List<int> CommonEventsUsing(Database db, int map, int id, bool is2003) =>
        [.. db.CommonEvents.Values.Where(ce => EventNumbers.Uses(ce.Commands, map, id, is2003)).Select(ce => ce.Id)];

    public static List<int> MayUse(Map map, int id) => [.. map.Events.Values.Where(ev => ev.Pages.Exists(page => EventNumbers.MayUse(page.Commands, id))).Select(ev => ev.Id)];

    public static List<int> LimitsCrossed(Map map, int from, int to) =>
        [.. map.Events.Values.Where(ev => ev.Pages.Exists(page => EventNumbers.CrossesLimit(page.Commands, from, to))).Select(ev => ev.Id)];

    public static List<EventChange> Renumber(Map map, MapEvent ev, int to, bool is2003, bool rename)
    {
        int from = ev.Id;
        var changes = new List<EventChange> { new(map, from, ev.Clone(), null) };
        var moved = ev.Clone(to);
        if (rename) moved.Name = ev.NameFor(to);
        map.Restore(from, null);
        map.Restore(to, moved);
        foreach (var other in map.Events.Values)
        {
            var before = other.Clone();
            bool changed = false;
            foreach (var page in other.Pages)
                if (EventNumbers.Renumbered(page.Commands, map.Id, from, to, is2003) is { } list) (page.Commands, changed) = (list, true);
            if (changed) map.Touch(other);
            if (other.Id == to) changes.Add(new(map, to, null, other.Clone()));
            else if (changed) changes.Add(new(map, other.Id, before, other.Clone()));
        }
        return changes;
    }

    public static bool Fits(Map map, IReadOnlyCollection<MapEvent> events, int dx, int dy, bool around = false) =>
        Free(map, [.. events.Select(e => (e.X + dx, e.Y + dy))], events, around);

    public static List<EventChange> Move(Map map, IReadOnlyCollection<MapEvent> events, int dx, int dy, Func<int, Map?> mapOf, bool around = false)
    {
        (int X, int Y) Moved(int x, int y) => map.Square(x + dx, y + dy, around);
        if (events.All(e => Moved(e.X, e.Y) == (e.X, e.Y)) || !Fits(map, events, dx, dy, around)) return [];
        var touched = new Dictionary<MapEvent, (Map Map, MapEvent Before)>();
        foreach (var ev in events) touched[ev] = (map, ev.Clone());
        foreach (var (partner, (other, from)) in Partners(events, mapOf))
        {
            var before = partner.Clone();
            if (!Retarget(partner, map.Id, from, Moved)) continue;
            touched.TryAdd(partner, (other, before));
            other.Touch(partner);
        }
        foreach (var ev in events)
        {
            var (x, y) = Moved(ev.X, ev.Y);
            map.MoveEvent(ev, x, y);
        }
        return [.. touched.Select(t => new EventChange(t.Value.Map, t.Key.Id, t.Value.Before, t.Key.Clone()))];
    }

    private static Dictionary<MapEvent, (Map Map, HashSet<(int X, int Y)> From)> Partners(IEnumerable<MapEvent> moving, Func<int, Map?> mapOf)
    {
        var partners = new Dictionary<MapEvent, (Map Map, HashSet<(int X, int Y)> From)>();
        foreach (var ev in moving)
            foreach (var (toMap, toX, toY) in ev.Pages.SelectMany(p => p.Commands).Where(c => c.Code == Cmd.Teleport).Select(c => (c.Arg(0), c.Arg(1), c.Arg(2))).Distinct())
            {
                if (mapOf(toMap) is not { } other) continue;
                foreach (var partner in other.Events.Values)
                {
                    if (partner == ev || (partner.X, partner.Y) != (toX, toY)) continue;
                    if (!partners.TryGetValue(partner, out var found)) partners[partner] = found = (other, []);
                    found.From.Add((ev.X, ev.Y));
                }
            }
        return partners;
    }

    private static bool Retarget(MapEvent ev, int mapId, HashSet<(int X, int Y)> from, Func<int, int, (int X, int Y)> moved)
    {
        bool changed = false;
        foreach (var page in ev.Pages)
        {
            EventCommand[]? list = null;
            for (int i = 0; i < page.Commands.Length; i++)
                if (page.Commands[i] is { Code: Cmd.Teleport, Args.Length: >= 3 } c && c.Arg(0) == mapId && from.Contains((c.Arg(1), c.Arg(2))))
                {
                    int[] args = [.. c.Args];
                    (args[1], args[2]) = moved(args[1], args[2]);
                    list ??= [.. page.Commands];
                    list[i] = c.With(args);
                }
            if (list == null) continue;
            page.Commands = list;
            changed = true;
        }
        return changed;
    }

    public static (int X, int Y) Offset(IReadOnlyCollection<(int X, int Y)> squares, int x, int y) => (x - squares.Min(at => at.X), y - squares.Min(at => at.Y));

    public static (int X, int Y)[] Placed(IReadOnlyCollection<MapEvent> copied, int x, int y)
    {
        var (dx, dy) = Offset([.. copied.Select(e => (e.X, e.Y))], x, y);
        return [.. copied.Select(e => (e.X + dx, e.Y + dy))];
    }

    public static bool Pastes(Map map, IReadOnlyCollection<MapEvent> copied, int x, int y, bool around = false) =>
        copied.Count > 0 && Free(map, Placed(copied, x, y), around: around);

    public static List<EventChange> Paste(Map map, IReadOnlyList<MapEvent> copied, int x, int y, bool rename, bool around = false)
    {
        if (!Pastes(map, copied, x, y, around)) return [];
        var changes = new List<EventChange>();
        foreach (var (ev, at) in copied.Zip(Placed(copied, x, y)))
        {
            var square = map.Square(at.X, at.Y, around);
            changes.Add(Added(map, map.AddCopy(ev, square.X, square.Y, rename)));
        }
        return changes;
    }

    public static List<EventChange> Delete(Map map, IEnumerable<MapEvent> events)
    {
        var changes = new List<EventChange>();
        foreach (var ev in events.ToList())
        {
            if (!map.Events.TryGetValue(ev.Id, out var own) || own != ev) continue;
            changes.Add(new EventChange(map, ev.Id, ev.Clone(), null));
            map.RemoveEvent(ev.Id);
        }
        return changes;
    }

    public static void MakeTransfer(MapEvent ev, bool is2003, int toMap, int toX, int toY, int direction, bool hides)
    {
        var to = new CommandWriter(Encoding.ASCII, is2003);
        if (hides) to.FadeTo(toMap, toX, toY, direction);
        else to.Teleport(toMap, toX, toY, direction);
        (ev.Pages[0].Trigger, ev.Pages[0].Commands) = (EventPage.PlayerTouch, [.. to.Lines, .. ev.Pages[0].Commands]);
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
        (int X, int Y) Into(int i) => across ? (Inside(there.Width, far: x == 0), i) : (i, Inside(there.Height, far: y == 0));
        (int X, int Y) Back(int i) => across ? (Inside(map.Width, far: x != 0), i) : (i, Inside(map.Height, far: y != 0));
        static int Inside(int size, bool far) => far ? Math.Max(size - 2, 0) : Math.Min(1, size - 1);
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

    public static List<EventChange> Scatter(Map map, IReadOnlyList<MapEvent> copied, int cx, int cy, int copies, int within, Func<int, int, bool> standable, Random random,
                                            bool rename, bool around = false)
    {
        var changes = new List<EventChange>();
        if (map.Part((cx - within, cy - within, within * 2 + 1, within * 2 + 1), around) is not var (left, top, width, height)) return changes;
        var taken = map.Events.Values.Select(e => (e.X, e.Y)).ToHashSet();
        var room = new List<(int X, int Y)>();
        for (int y = top; y < top + height; y++)
            for (int x = left; x < left + width; x++)
            {
                var at = map.Square(x, y, around);
                if (!taken.Contains(at) && standable(at.X, at.Y)) room.Add(at);
            }
        for (int i = 0; i < copies && room.Count > 0; i++)
        {
            int at = random.Next(room.Count);
            var (x, y) = room[at];
            (room[at], room[^1]) = (room[^1], room[at]);
            room.RemoveAt(room.Count - 1);
            changes.Add(Added(map, map.AddCopy(copied[random.Next(copied.Count)], x, y, rename)));
        }
        return changes;
    }

    public static byte[] TemplateBytes(Map map, MapEvent ev) => map.EventBytes(ev);

    public static EventChange? PlaceTemplate(Map map, byte[] template, int x, int y)
    {
        if (!Free(map, x, y) || map.AddFromBytes(template, x, y) is not { } ev) return null;
        if (ev.Name.Length == 6 && ev.Name.StartsWith("EV", StringComparison.Ordinal) && ev.Name[2..].All(char.IsAsciiDigit)) ev.Name = MapEvent.DefaultName(ev.Id);
        return Added(map, ev);
    }
}
