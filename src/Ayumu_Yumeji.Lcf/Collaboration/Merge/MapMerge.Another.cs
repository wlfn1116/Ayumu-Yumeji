namespace Ayumu_Yumeji.Lcf;

public sealed partial class MapMerge
{
    private static readonly string BlankPage = DeltaFolder.Hash(new EventPage().Contents());

    public string? Another { get; }

    private string? AnotherMap(Func<MergePick, string?>? another)
    {
        if (another == null || !News) return null;
        var original = _original ?? MapOriginal.Of(There);
        return (IsAnother(original, Here, Here.Events.Values) ? another(MergePick.Here) : null) ??
               (IsAnother(original, There, _own.Values) ? another(MergePick.Delta) : null);
    }

    private static bool IsAnother(MapOriginal original, Map now, IEnumerable<MapEvent> there)
    {
        var standing = there.ToDictionary(ev => ev.Id);
        var events = original.Ids.Distinct().Select(original.Print).OfType<EventPrint>().ToList();
        var was = original.Shape;
        var squares = Enumerable.Range(0, was.Width * was.Height).Select(at => (X: at % was.Width, Y: at / was.Width)).ToList();
        var ground = squares.CountBy(at => Tiles(was, at.X, at.Y)).MaxBy(tiles => tiles.Value).Key;
        var drawn = squares.FindAll(at => Tiles(was, at.X, at.Y) != ground);
        return events.Count + drawn.Count > 0 && Few(events, ev => standing.TryGetValue(ev.Id, out var left) && IsLeft(ev, EventPrint.Of(left))) &&
               Few(drawn, at => now.Holds(at.X, at.Y) && Tiles(now, at.X, at.Y) == Tiles(was, at.X, at.Y));
    }

    private static bool Few<T>(List<T> things, Func<T, bool> left) => things.Count == 0 || things.Count(left) * 2 < things.Count;

    private static bool IsLeft(EventPrint was, EventPrint now) => was.SamePlace(now) || IsNamed(was, now) || SharePages(was, now);

    private static bool IsNamed(EventPrint was, EventPrint now) => was.Name == now.Name && IsOwnName(was.Name);

    private static bool IsOwnName(string name) => name.Length > 0 && !MapEvent.IsDefaultName(name);

    private static bool SharePages(EventPrint was, EventPrint now) => was.Pages.Intersect(now.Pages).Any(page => page != BlankPage);
}
