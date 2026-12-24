using System.Text;

namespace Ayumu_Yumeji.Lcf;

public sealed partial class Map
{
    internal Map Copy()
    {
        var copy = (Map)MemberwiseClone();
        (copy._lcf, copy._lower, copy._upper, copy.Events) = (_lcf.Copy(), (ushort[]?)_lower?.Clone(), (ushort[]?)_upper?.Clone(), []);
        foreach (var (id, ev) in Events) copy.Events[id] = ev.Clone();
        return copy;
    }

    public void MoveEvent(MapEvent ev, int x, int y)
    {
        if (ev.X == x && ev.Y == y) return;
        (ev.X, ev.Y) = (x, y);
        Touch(ev);
    }

    private int FreeId()
    {
        int id = 1;
        while (Events.ContainsKey(id)) id++;
        return id;
    }

    public MapEvent AddEvent(int x, int y)
    {
        int id = FreeId();
        var ev = new MapEvent { Id = id, Name = MapEvent.DefaultName(id), X = x, Y = y };
        var page = new EventPage();
        page.Number = 1;
        ev.Pages.Add(page);
        Events[id] = ev;
        Touch(ev);
        return ev;
    }

    public byte[] EventBytes(MapEvent ev)
    {
        var copy = ev.Clone();
        Commit(copy);
        return LcfIO.ArrayBytes(new SortedDictionary<int, ChunkList> { [Math.Max(1, ev.Id)] = copy.Raw });
    }

    public MapEvent? AddFromBytes(byte[] data, int x, int y) => EventOf(data, _encoding) is { } ev ? AddCopy(ev, x, y, rename: false) : null;

    public static MapEvent? EventOf(byte[] data, Encoding encoding) => new EventReader(encoding).Read(data) is [var ev, ..] ? ev : null;

    public MapEvent AddCopy(MapEvent source, int x, int y, bool rename)
    {
        var ev = source.Clone(FreeId());
        if (rename) ev.Name = source.NameFor(ev.Id);
        (ev.X, ev.Y) = (x, y);
        Events[ev.Id] = ev;
        Touch(ev);
        return ev;
    }

    public void RemoveEvent(int id)
    {
        if (Events.Remove(id)) Dirty = true;
    }

    internal void Put(MapEvent ev)
    {
        Events[ev.Id] = ev;
        Dirty = true;
    }

    public void Restore(int id, MapEvent? state)
    {
        if (state == null) Events.Remove(id);
        else
        {
            var ev = state.Clone();
            ev.Changed = true;
            Events[id] = ev;
        }
        Dirty = true;
    }

    public EventPage AddPage(MapEvent ev, EventPage? after, EventPage page)
    {
        ev.Pages.Insert(after == null ? ev.Pages.Count : ev.Pages.IndexOf(after) + 1, page);
        Renumber(ev);
        return page;
    }

    public void RemovePage(MapEvent ev, EventPage page)
    {
        if (ev.Pages.Count <= 1 || !ev.Pages.Remove(page)) return;
        Renumber(ev);
    }

    internal void SetPages(MapEvent ev, EventPage[] pages)
    {
        ev.Pages.Clear();
        ev.Pages.AddRange(pages);
        Renumber(ev);
    }

    private void Renumber(MapEvent ev)
    {
        for (int i = 0; i < ev.Pages.Count; i++) ev.Pages[i].Number = i + 1;
        Touch(ev);
    }
}
