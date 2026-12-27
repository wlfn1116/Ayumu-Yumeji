namespace Ayumu_Yumeji.Lcf;

public sealed partial class MapMerge
{
    private sealed class Traits(MapEvent ev, Func<MapEvent, string> shape)
    {
        public EventPrint Print => field ??= EventPrint.Of(ev);
        public string Shape => field ??= shape(ev);
        public EventCommand[] Lines => field ??= MapMerge.Lines(ev);
        private int[] Hashes => field ??= LineDiff.Hashes(Lines);

        public bool Shares(Traits other)
        {
            var (few, many) = Lines.Length < other.Lines.Length ? (this, other) : (other, this);
            return LineDiff.MayHold(many.Hashes, few.Hashes) && ShareLines(Lines, other.Lines);
        }
    }

    private readonly Dictionary<MapEvent, Traits> _traits = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<int, MapEvent?> _old = [];
    private Dictionary<string, EventPage>? _pages;

    private Traits Of(MapEvent ev)
    {
        if (!_traits.TryGetValue(ev, out var traits)) _traits[ev] = traits = new Traits(ev, Shape);
        return traits;
    }

    private Dictionary<int, int> Found(Dictionary<int, int> places, IReadOnlyDictionary<int, MapEvent> events)
    {
        var found = places.Where(place => events.TryGetValue(place.Value, out var ev) && IsStill(place.Key, ev)).ToDictionary();
        var standing = found.Values.ToHashSet();
        if (found.Count == places.Count && found.Count == events.Count && found.Count == standing.Count) return found;
        found = found.Where(place => IsLike(place.Key, events[place.Value])).OrderByDescending(place => IsThere(place.Key, events[place.Value])).DistinctBy(place => place.Value).ToDictionary();
        standing.IntersectWith(found.Values);
        var loose = events.Where(ev => !standing.Contains(ev.Key)).ToDictionary();
        var lost = places.Keys.Where(number => !found.ContainsKey(number)).ToList();
        var prints = _original!.Ids.Distinct().Select(_original.Print).OfType<EventPrint>().ToList();
        var (names, own) = (prints.CountBy(print => print.Name).ToDictionary(), events.Values.CountBy(ev => ev.Name).ToDictionary());
        foreach (int number in lost)
            if (loose.Count > 0 && Moved(number) is > 0 and var id)
            {
                loose.Remove(id);
                found[number] = id;
            }
        return found;

        int Moved(int number)
        {
            var (was, old) = (_original.Print(number)!, Old(number));
            bool named = IsOwnName(was.Name) && names[was.Name] == 1 && own.GetValueOrDefault(was.Name) == 1;
            string? shape = old == null || IsBlank(old) ? null : Of(old).Shape;
            var only = new Lazy<MapEvent?>(() => Only(was, old));
            return loose.Where(ev => IsIt(ev.Value)).OrderByDescending(ev => IsThere(number, ev.Value)).FirstOrDefault().Key;

            bool IsIt(MapEvent ev)
            {
                bool there = IsThere(number, ev), called = named && ev.Name == was.Name;
                if (old == null) return (there || called) && SharePages(was, Of(ev).Print) || only.Value == ev;
                return shape == Of(ev).Shape || there && IsSame(old, ev) || called && Of(old).Shares(Of(ev)) || only.Value == ev;
            }
        }

        MapEvent? Only(EventPrint was, MapEvent? old)
        {
            if (old == null) return prints.Where(print => SharePages(was, print)).Take(2).Count() == 1 ? One(events.Values.Where(ev => SharePages(was, Of(ev).Print))) : null;
            var traits = Of(old);
            return prints.Select(print => Old(print.Id)).OfType<MapEvent>().Where(other => traits.Shares(Of(other))).Take(2).Count() == 1 &&
                   One(events.Values.Where(ev => traits.Shares(Of(ev)))) is { } ev && Held(traits.Lines, Of(ev).Lines) * 4 > Math.Max(traits.Lines.Length, Of(ev).Lines.Length) * 3 ? ev : null;
        }

        static MapEvent? One(IEnumerable<MapEvent> sharing) => sharing.Take(2).ToList() is [var ev] ? ev : null;
    }

    private Dictionary<int, int> Guessed(Dictionary<int, int> places, IReadOnlyDictionary<int, MapEvent> events, Dictionary<int, int> found,
                                         IReadOnlyDictionary<int, MapEvent> others, Dictionary<int, int> foundThere)
    {
        var guessed = found.ToDictionary();
        var (taken, takenThere) = (found.Values.ToHashSet(), foundThere.Values.ToHashSet());
        foreach (var (number, id) in places)
            if (!found.ContainsKey(number) && !taken.Contains(id) && events.TryGetValue(id, out var ev) && (IsStill(number, ev) || !IsAnother(number, ev, Other(number, id))) && taken.Add(id))
                guessed[number] = id;
        return guessed;

        MapEvent? Other(int number, int id) => foundThere.TryGetValue(number, out int at) ? others[at] : takenThere.Contains(id) ? null : others.GetValueOrDefault(id);
    }

    private MapEvent? Old(int number)
    {
        if (Original is { } map) return map.Events.GetValueOrDefault(number);
        if (_old.TryGetValue(number, out var known)) return known;
        _pages ??= Here.Events.Values.Concat(_own.Values).SelectMany(ev => Of(ev).Print.Pages.Zip(ev.Pages)).DistinctBy(page => page.First).ToDictionary(page => page.First, page => page.Second);
        if (_original!.Print(number) is not { } was || !was.Pages.TrueForAll(_pages.ContainsKey)) return _old[number] = null;
        return _old[number] = new MapEvent { Id = number, Name = was.Name, X = was.X, Y = was.Y, Pages = was.Pages.ConvertAll(page => _pages[page]) };
    }

    private bool IsThere(int number, MapEvent ev) => _original!.Square(number) == (ev.X, ev.Y);

    private bool IsStill(int number, MapEvent ev) => IsThere(number, ev) || IsLike(number, ev);

    private bool IsLike(int number, MapEvent ev)
    {
        if (Original?.Events.GetValueOrDefault(number)?.Same(ev) == true) return true;
        var (was, now) = (_original!.Print(number)!, Of(ev).Print);
        return IsNamed(was, now) || SharePages(was, now) || Old(number) is { } old && IsSame(old, ev);
    }

    private bool IsAnother(int number, MapEvent ev, MapEvent? other)
    {
        if (other != null && (IsLeft(Of(other).Print, Of(ev).Print) || IsSame(other, ev))) return false;
        if ((Old(number) ?? (other != null && IsStill(number, other) ? other : null)) is not { } was) return false;
        var (picture, lines, now, own) = (Picture(was), Of(was).Lines, Picture(ev), Of(ev).Lines);
        return (picture != ("", 0) || lines.Length > 0) && (now != ("", 0) || own.Length > 0) && (picture == ("", 0) || picture != now) && Held(lines, own) == 0;
    }

    private string Shape(MapEvent ev) => string.Join(' ', ev.Pages.Select(page =>
    {
        var copy = page.Clone();
        copy.Commands = EventNumbers.Renumbered(page.Commands, Here.Id, _ => 0, Context.Is2003) ?? page.Commands;
        return DeltaFolder.Hash(copy.Contents());
    }));

    private bool Alike(MapEvent own, MapEvent ev) => Of(own).Shape == Of(ev).Shape;
}
