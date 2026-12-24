namespace Ayumu_Yumeji.Lcf;

public readonly record struct EventChange(Map Map, int Id, MapEvent? Before, MapEvent? After)
{
    internal int[] From { get; init; } = [];

    internal bool Moves => After != null && From.Index().Any(page => page.Item >= 0 && page.Item != page.Index);

    internal int Now(int page) => Array.IndexOf(From, page - 1) is >= 0 and var at ? at + 1 : page;
}

public sealed class MapChange(Map map)
{
    private sealed record Was(MapEvent State, EventPage[] Pages);

    private readonly Dictionary<int, Was?> _before = [];

    internal Map Map => map;

    public void Edit(MapEvent ev)
    {
        if (!_before.ContainsKey(ev.Id)) _before[ev.Id] = new Was(ev.Clone(), [.. ev.Pages]);
        map.Touch(ev);
    }

    public MapEvent Add(int x, int y, string? name = null)
    {
        var ev = map.AddEvent(x, y);
        if (name != null) ev.Name = name;
        _before.TryAdd(ev.Id, null);
        return ev;
    }

    public void Delete(MapEvent ev)
    {
        if (_before.GetValueOrDefault(ev.Id) == null && _before.Remove(ev.Id)) map.RemoveEvent(ev.Id);
        else
        {
            Edit(ev);
            map.RemoveEvent(ev.Id);
        }
    }

    public void Insert(MapEvent ev, EventPage after, EventPage page) => Arrange(ev, [.. ev.Pages.SelectMany(own => own == after ? [own, page] : (EventPage[])[own])]);

    internal void Arrange(MapEvent ev, EventPage[] pages)
    {
        Edit(ev);
        EventPage[] before = [.. ev.Pages];
        map.SetPages(ev, pages);
        int Now(int page) => page >= 1 && page <= before.Length && ev.Pages.IndexOf(before[page - 1]) is >= 0 and var at ? at + 1 : page;
        foreach (var other in map.Events.Values)
            foreach (var calling in other.Pages)
                if (Calling(calling.Commands, other.Id, ev.Id, Now) is { } commands)
                {
                    Edit(other);
                    calling.Commands = commands;
                }
    }

    internal static EventCommand[]? Calling(EventCommand[] commands, int own, int id, Func<int, int> now)
    {
        bool Moved(EventCommand c) => c.Code == Cmd.CallEvent && c.Arg(0) == 1 && (c.Arg(1) == id || c.Arg(1) == MapEvent.This && own == id) && now(c.Arg(2)) != c.Arg(2);
        return Array.Exists(commands, Moved) ? [.. commands.Select(c => Moved(c) ? c.With([1, c.Arg(1), now(c.Arg(2))]) : c)] : null;
    }

    public List<EventChange> Done() => [.. _before.Select(was =>
    {
        var (state, pages) = (map.Events.GetValueOrDefault(was.Key), was.Value?.Pages ?? []);
        return new EventChange(map, was.Key, was.Value?.State, state?.Clone()) { From = [.. (state?.Pages ?? []).Select(page => Array.IndexOf(pages, page))] };
    })];
}
