namespace Ayumu_Yumeji.Lcf;

public readonly record struct EventChange(Map Map, int Id, MapEvent? Before, MapEvent? After);

public sealed class MapChange(Map map)
{
    private readonly Dictionary<int, MapEvent?> _before = [];

    public void Edit(MapEvent ev)
    {
        if (!_before.ContainsKey(ev.Id)) _before[ev.Id] = ev.Clone();
        map.Touch(ev);
    }

    public MapEvent Add(int x, int y, string? name = null)
    {
        var ev = map.AddEvent(x, y);
        if (name != null) ev.Name = name;
        _before[ev.Id] = null;
        return ev;
    }

    public void Insert(MapEvent ev, EventPage after, EventPage page)
    {
        Edit(ev);
        map.AddPage(ev, after, page);
        foreach (var other in map.Events.Values)
            foreach (var calling in other.Pages)
            {
                bool Shifted(EventCommand c) =>
                    c.Code == Cmd.CallEvent && c.Arg(0) == 1 && c.Arg(2) >= page.Number && (c.Arg(1) == ev.Id || c.Arg(1) == MapEvent.This && other == ev);
                if (!Array.Exists(calling.Commands, Shifted)) continue;
                Edit(other);
                calling.Commands = [.. calling.Commands.Select(c => Shifted(c) ? c.With([1, c.Arg(1), c.Arg(2) + 1]) : c)];
            }
    }

    public List<EventChange> Done() =>
        [.. _before.Select(was => new EventChange(map, was.Key, was.Value, map.Events.GetValueOrDefault(was.Key)?.Clone()))];
}
