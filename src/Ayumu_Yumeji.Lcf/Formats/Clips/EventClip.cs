namespace Ayumu_Yumeji.Lcf;

public sealed record EventClip(Clip Source, MapEvent[] Events)
{
    public const string Kind = "events", PageKind = "event page";

    public static Clip Copy(Game game, Map map, IEnumerable<(MapEvent Event, (int X, int Y) At)> events) =>
        Clip.From(game, Kind, [.. events.OrderBy(copied => copied.Event.Id).Select(copied =>
        {
            var ev = copied.Event.Clone();
            (ev.X, ev.Y) = copied.At;
            return map.EventBytes(ev);
        })]);

    public static Clip CopyPage(Game game, Map map, EventPage page)
    {
        var holder = new MapEvent();
        holder.Pages.Add(page.Clone());
        return Clip.From(game, PageKind, [map.EventBytes(holder)]);
    }

    public static EventClip? Of(Clip clip)
    {
        if (clip.Kind is not (Kind or PageKind) || clip.Items.Count == 0) return null;
        try
        {
            var encoding = clip.Encoding;
            MapEvent[] events = [.. clip.Items.Select(item => Map.EventOf(item, encoding) ?? throw new InvalidDataException())];
            foreach (var (item, ev) in clip.Items.Zip(events)) Clip.Whole(item, from: 1 + Ber.Size(ev.Id));
            return clip.Kind == PageKind && events[0].Pages.Count == 0 ? null : new EventClip(clip, events);
        }
        catch (Exception ex) when (Clip.Unreadable(ex)) { return null; }
    }

    public MapEvent[]? For(Game game, ICollection<string> lost, ICollection<string> lacks)
    {
        try
        {
            var found = Lacking.Set();
            MapEvent[] events = [.. Events.Select(ev => ev.Clone())];
            foreach (var ev in events)
            {
                Map.Reencode(ev, Source.Encoding, game.Encoding, lost);
                Lacking.Event(game, ev, found);
            }
            Lacking.Add(found, lacks);
            return events;
        }
        catch (Exception ex) when (Clip.Unreadable(ex)) { return null; }
    }
}
