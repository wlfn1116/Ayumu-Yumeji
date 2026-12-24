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

    public void Insert(MapEvent ev, EventPage after, EventPage page) => Reorder(ev, () => map.AddPage(ev, after, page));

    public void Remove(MapEvent ev, EventPage page) => Reorder(ev, () => map.RemovePage(ev, page));

    public void Move(MapEvent ev, EventPage page, EventPage after) => Reorder(ev, () =>
    {
        map.RemovePage(ev, page);
        map.AddPage(ev, after, page);
    });

    private void Reorder(MapEvent ev, Action change)
    {
        Edit(ev);
        EventPage[] before = [.. ev.Pages];
        change();
        int Now(int page) => page >= 1 && page <= before.Length && ev.Pages.IndexOf(before[page - 1]) is >= 0 and var at ? at + 1 : page;
        foreach (var other in map.Events.Values)
            foreach (var calling in other.Pages)
            {
                bool Moved(EventCommand c) => c.Code == Cmd.CallEvent && c.Arg(0) == 1 && (c.Arg(1) == ev.Id || c.Arg(1) == MapEvent.This && other == ev) && Now(c.Arg(2)) != c.Arg(2);
                if (!Array.Exists(calling.Commands, Moved)) continue;
                Edit(other);
                calling.Commands = [.. calling.Commands.Select(c => Moved(c) ? c.With([1, c.Arg(1), Now(c.Arg(2))]) : c)];
            }
    }

    public List<EventChange> Done() =>
        [.. _before.Select(was => new EventChange(map, was.Key, was.Value, map.Events.GetValueOrDefault(was.Key)?.Clone()))];
}
