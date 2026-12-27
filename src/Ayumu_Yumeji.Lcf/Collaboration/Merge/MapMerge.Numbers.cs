namespace Ayumu_Yumeji.Lcf;

public sealed partial class MapMerge
{
    private readonly record struct Origin(EventPrint? Print, MapEvent? Event);

    private readonly Dictionary<int, int> _numbers = [], _was = [];
    private Dictionary<int, MapEvent> _own = [];
    private HashSet<int> _replaced = [];
    private HashSet<int>? _taken;
    private bool _full;

    private Dictionary<int, int> Renumber(Dictionary<int, int> numbers, Dictionary<int, int>? calls = null)
    {
        var step = numbers.Where(number => number.Key != number.Value).ToDictionary();
        if (step.Count == 0) return step;
        var made = There.Events.Keys.Union(step.Keys).Union(Uses(There.Events.Values)).ToDictionary(id => id, DeltaId);
        var given = step.Values.ToHashSet();
        foreach (int stale in _numbers.Keys.Where(from => given.Contains(_numbers[from])).ToList()) _numbers.Remove(stale);
        foreach (var (from, to) in step) _numbers[made[from]] = to;
        foreach (var (from, to) in calls ?? []) step.TryAdd(from, to);
        foreach (int id in made.Keys)
            if (!step.ContainsKey(id) && given.Contains(id)) _numbers[made[id]] = step[id] = Free();
        Move(There, step);
        _own = _own.ToDictionary(ev => step.GetValueOrDefault(ev.Key, ev.Key), ev => ev.Value);
        return step;
    }

    private Dictionary<int, int> Standing(Dictionary<int, int> numbers) => numbers.Where(number => Applies(number.Key, number.Value)).ToDictionary();

    private bool Applies(int from, int to)
    {
        var (was, there) = ((Again ? _original!.Map! : Here).Events.GetValueOrDefault(to), There.Events.GetValueOrDefault(from));
        double still = Likeness(was, there);
        return (still > 0 || Again || _original?.Print(from) == null) &&
               Likeness(Here.Events.GetValueOrDefault(from), there) <= still && Likeness(was, There.Events.GetValueOrDefault(to)) <= still;
    }

    private static double Likeness(MapEvent? here, MapEvent? there)
    {
        if (here == null || there == null || Signs(here, there) is var signs && signs < 2 && (here.X, here.Y) != (there.X, there.Y)) return 0;
        var (mine, theirs) = (Lines(here), Lines(there));
        return signs + (here.Same(there) ? 1 : LineDiff.Holds(theirs, mine).Count(held => held) / (Math.Max(mine.Length, theirs.Length) + 1.0));
    }

    private void Pair()
    {
        if (_original is not { } original)
        {
            Renumber(Twins([], [], []));
            return;
        }
        var places = original.Ids.Distinct().Where(number => original.Square(number) != null).ToDictionary(number => number, Place);
        var (here, there) = (Found(places, Here.Events), Found(places, _own));
        (here, there) = (Guessed(places, Here.Events, here, _own, there), Guessed(places, _own, there, Here.Events, here));
        foreach (var (number, id) in places)
            if (!here.ContainsKey(number) && !there.ContainsKey(number) && !here.ContainsValue(id) && !there.ContainsValue(id) &&
                Here.Events.TryGetValue(id, out var own) && _own.TryGetValue(id, out var ev) && !IsElsewhere(own, id, _own) && !IsElsewhere(ev, id, Here.Events))
                here[number] = there[number] = id;
        var known = here.Values.Select(id => Here.Events[id]).Concat(there.Values.Select(id => _own[id])).ToHashSet();
        var torn = new List<int>();
        foreach (var (number, id) in places)
        {
            bool mine = here.GetValueOrDefault(number) == id, theirs = there.GetValueOrDefault(number) == id;
            if (mine && theirs) continue;
            if (_leftAdded.Contains(id) || mine && Deed(OriginOf(number, id, Here.Events[id]), Here.Events[id]) == null)
            {
                if (!mine) here.Remove(number);
                if (!theirs) there.Remove(number);
            }
            else torn.Add(number);
        }
        var (step, calls) = (new Dictionary<int, int>(), new Dictionary<int, int>());
        foreach (int number in torn)
            if (here.TryGetValue(number, out int mine) && there.TryGetValue(number, out int theirs))
            {
                step[theirs] = mine;
                if (!_own.ContainsKey(places[number])) calls[places[number]] = mine;
            }
        foreach (int number in torn)
            if ((here.TryGetValue(number, out int id) ? !there.ContainsKey(number) : there.TryGetValue(number, out id)) && Here.Events.ContainsKey(id) && _own.ContainsKey(id) && !step.ContainsKey(id))
                step[id] = Free();
        there = Moved(there, Renumber(step, calls));
        foreach (int number in torn)
            if (here.TryGetValue(number, out int id) && there.ContainsKey(number)) Rename(There.Events[id], OwnEvent(id, OriginOf(number, id, Here.Events[id])).Name);
        var left = torn.Where(number => Left.Remove($"event {places[number]}")).ToList();
        foreach (int number in left) Left.Add($"event {here.GetValueOrDefault(number, there.GetValueOrDefault(number))}");
        Settle();
        there = Moved(there, Renumber(Twins([.. here.Values], [.. there.Values], known)));
        Settle();
        _replaced = [.. here.Values.Except(there.Values).Where(There.Events.ContainsKey)];

        int Place(int number) => Again ? number : _numbers.GetValueOrDefault(number, number);

        bool IsElsewhere(MapEvent ev, int id, IReadOnlyDictionary<int, MapEvent> others) =>
            others.Any(other => other.Key != id && (other.Value.X, other.Value.Y) == (ev.X, ev.Y) && Alike(other.Value, ev));

        void Settle()
        {
            _was.Clear();
            foreach (var (number, id) in here.Concat(there)) _was.TryAdd(id, number);
        }

        static Dictionary<int, int> Moved(Dictionary<int, int> events, Dictionary<int, int> step) => events.ToDictionary(ev => ev.Key, ev => step.GetValueOrDefault(ev.Value, ev.Value));

        void Rename(MapEvent ev, string name)
        {
            if (ev.Name == name) return;
            ev.Name = name;
            There.Touch(ev);
        }
    }

    private Origin OriginOf(int id, MapEvent? here) => _was.TryGetValue(id, out int number) ? OriginOf(number, id, here) : default;

    private Origin OriginOf(int number, int id, MapEvent? now)
    {
        var (was, old) = (_original!.Print(number)!, Original?.Events.GetValueOrDefault(number));
        if (number == id) return new(was, old);
        string name = now != null && KeepsName(was, now) ? now.Name : MapEvent.NameFor(was.Name, number, id);
        return new(was with { Name = name }, old == null ? null : Named(old, id, name));
    }

    private MapEvent OwnEvent(int id, Origin was)
    {
        var own = _own[id];
        if (was.Print is not { } print) return own;
        string name = KeepsName(_original!.Print(print.Id)!, own) ? print.Name : own.NameFor(id);
        return name == own.Name ? own : Named(own, id, name);
    }

    private static bool KeepsName(EventPrint was, MapEvent ev) => ev.Name == was.Name || ev.Id != was.Id && ev.Name == MapEvent.NameFor(was.Name, was.Id, ev.Id);

    private static MapEvent Named(MapEvent ev, int id, string name)
    {
        var copy = ev.Clone(id);
        (copy.Name, copy.Changed) = (name, true);
        return copy;
    }

    private Dictionary<int, int> Twins(HashSet<int> here, HashSet<int> there, HashSet<MapEvent> known)
    {
        var standing = Here.Events.Values.Where(ev => !here.Contains(ev.Id) && Loose(ev, There)).ToLookup(ev => (ev.X, ev.Y));
        var arriving = There.Events.Values.Where(ev => standing.Contains((ev.X, ev.Y)) && !there.Contains(ev.Id) && Loose(ev, Here)).ToList();
        var twins = new Dictionary<int, int>();
        foreach (bool alike in _original == null ? (ReadOnlySpan<bool>)[true] : [true, false])
            foreach (var ev in arriving.Where(ev => !twins.ContainsKey(ev.Id)))
                if (standing[(ev.X, ev.Y)].FirstOrDefault(own => !twins.ContainsValue(own.Id) && (Alike(own, ev) || !alike && MayBeOne(own, ev))) is { } found)
                    twins[ev.Id] = found.Id;
        while (_original == null && twins.FirstOrDefault(twin => !Same(There.Events[twin.Key], Here.Events[twin.Value])) is { Key: > 0 } wrong) twins.Remove(wrong.Key);
        return twins;

        bool Loose(MapEvent ev, Map other) =>
            other.Events.GetValueOrDefault(ev.Id) is not { } numbered || (numbered.X, numbered.Y) != (ev.X, ev.Y) && (_original == null || !IsOne(ev, numbered));

        bool MayBeOne(MapEvent own, MapEvent ev) => known.Contains(own) == known.Contains(_own[ev.Id]) && (!known.Contains(own) || IsSame(own, ev));

        bool Same(MapEvent ev, MapEvent own)
        {
            var (copy, _) = Renumbered(ev, own.Id, twins);
            if (own.Name == ev.Name || own.Name == ev.NameFor(own.Id)) copy.Name = own.Name;
            return copy.Same(own);
        }
    }

    private int DeltaId(int id) => _numbers.FirstOrDefault(number => number.Value == id) is { Key: > 0 } moved ? moved.Key : id;

    private void Move(Map map, IReadOnlyDictionary<int, int> numbers)
    {
        var events = map.Events.Values.ToList();
        map.Events.Clear();
        foreach (var ev in events) Put(map, ev, numbers.GetValueOrDefault(ev.Id, ev.Id), numbers);
    }

    private (MapEvent Copy, bool Changed) Renumbered(MapEvent ev, int id, IReadOnlyDictionary<int, int> numbers)
    {
        var copy = ev.Clone(id);
        if (_renames || Known && Here.Events.GetValueOrDefault(id)?.Name == ev.NameFor(id)) copy.Name = ev.NameFor(id);
        bool changed = copy.Name != ev.Name;
        foreach (var page in copy.Pages) changed |= Follow(page, numbers);
        copy.Changed |= changed;
        return (copy, changed);
    }

    private void Put(Map map, MapEvent ev, int id, IReadOnlyDictionary<int, int> numbers)
    {
        var (copy, changed) = Renumbered(ev, id, numbers);
        map.Put(copy);
        if (changed) map.Touch(copy);
    }

    private bool Follow(EventPage page, IReadOnlyDictionary<int, int> numbers)
    {
        if (numbers.Count == 0 || EventNumbers.Renumbered(page.Commands, Here.Id, Number, Context.Is2003) is not { } commands) return false;
        page.Commands = commands;
        return true;

        int Number(int id) => id > MapEvent.MostId ? id : numbers.GetValueOrDefault(id, id);
    }

    private IEnumerable<int> Uses(IEnumerable<MapEvent> events) =>
        events.SelectMany(ev => ev.Pages).SelectMany(page => EventNumbers.Of(page.Commands, Here.Id, Context.Is2003));

    private int Free()
    {
        _taken ??= [.. Here.Events.Keys, .. There.Events.Keys, .. _original?.Ids ?? [], .. _numbers.Keys, .. _numbers.Values, .. _reserved,
                    .. Uses(Here.Events.Values), .. Uses(There.Events.Values)];
        for (int id = 1; id <= MapEvent.MostId; id++)
            if (_taken.Add(id)) return id;
        _full = true;
        return 0;
    }

    private Dictionary<int, int> Numbers()
    {
        var numbers = new Dictionary<int, int>();
        foreach (var ev in Changes.OfType<MapEventChange>())
            if (ev is { Side: not MergeSide.Here, There: not null } && (ev.Pick == MergePick.Both ? ev.CopyId : ev.Id) is var to && to != ev.ThereId) numbers[ev.ThereId] = to;
        return numbers;
    }

    private Dictionary<int, int> FinalNumbers()
    {
        var moved = Numbers();
        return There.Events.Keys.Union(_numbers.Values).Select(id => (From: DeltaId(id), To: moved.GetValueOrDefault(id, id))).Where(number => number.From != number.To)
                    .ToDictionary(number => number.From, number => number.To);
    }
}
