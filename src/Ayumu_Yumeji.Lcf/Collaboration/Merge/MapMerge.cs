using System.Text;

namespace Ayumu_Yumeji.Lcf;

public sealed partial class MapMerge : ItemMerge
{
    private readonly byte[] _here, _there;
    private readonly bool _renames, _met;
    private readonly MapOriginal? _original;
    private readonly IReadOnlySet<int> _reserved;
    private readonly HashSet<(int X, int Y)> _leftSquares = [];
    private readonly HashSet<int> _leftAdded = [];
    private readonly Dictionary<int, int> _numbers = [];
    private HashSet<int>? _taken;
    private bool _full;

    public Map Here { get; }
    public Map There { get; }
    public Map Made { get; }
    public Map? Original => _original?.Map;
    public override bool Known => _original != null;
    public override string? Whole { get; }
    public Encoding Encoding => Context.Encoding;

    private protected override IEnumerable<bool?> Standings()
    {
        if (_original is not { } original) yield break;
        foreach (int id in original.Ids.Union(Made.Events.Keys).ToList())
        {
            var (print, made, at) = (original.Print(id), Made.Events.GetValueOrDefault(id), _numbers.GetValueOrDefault(id, id));
            if (Deed(id, print, made) == null) continue;
            if (Here.Events.GetValueOrDefault(at) is { } here && Stayed(print, here, There.Events.GetValueOrDefault(at)) is var stayed && (stayed || print == null))
                yield return stayed ? true : null;
            else
                yield return Stands(Changes.OfType<MapEventChange>().Where(change => change.DeltaId == id), change => Original != null &&
                    Kept(Lines(((MapEventChange)change).Here), Lines(((MapEventChange)change).There), Lines(made), Lines(Original.Events.GetValueOrDefault(id))) > 0);
        }
        foreach (var field in Differing(original.Shape, Made)) yield return Stands(Changes.OfType<MapSettingChange>().Where(change => change.Field == field), _ => false);
        var (taken, back) = (0, 0);
        for (int y = 0; y < Math.Min(Here.Height, Made.Height); y++)
            for (int x = 0; x < Math.Min(Here.Width, Made.Width); x++)
                if (original.Shape.Holds(x, y) && !_leftSquares.Contains((x, y)) && Tiles(original.Shape, x, y) is var was && Tiles(Made, x, y) is var tiles && was != tiles)
                    if (Tiles(Here, x, y) is var now && now == tiles) taken++;
                    else if (now == was) back++;
        if (taken + back > 0) yield return taken > back;

        static bool Stayed(EventPrint? was, MapEvent here, MapEvent? there) =>
            was == null ? IsSame(here, there!)
            : there == null ? here.Name != was.Name && (here.X, here.Y) != (was.X, was.Y)
            : here.Name == there.Name && here.Name != was.Name || (here.X, here.Y) == (there.X, there.Y) && (here.X, here.Y) != (was.X, was.Y);
    }

    internal static bool IsSame(MapEvent here, MapEvent there) => new[]
    {
        (here.X, here.Y) == (there.X, there.Y), here.Name == there.Name && here.Name != MapEvent.DefaultName(here.Id),
        Picture(here) is var picture && picture != ("", 0) && picture == Picture(there), Kept(Lines(here), Lines(there), Lines(there), []) > 0,
    }.Count(same => same) > 1;

    private static EventCommand[] Lines(MapEvent? ev) => [.. ev?.Pages.SelectMany(page => EventCommand.Body(page.Commands)) ?? []];

    private static (string CharSet, int Index) Picture(MapEvent ev) => ev.Pages is [var first, ..] ? (first.CharSet, first.CharIndex) : ("", 0);

    private protected override string Said() => string.Join(", ", GameCompare.Counted(
        Changes.OfType<MapTileChange>().Where(New).Sum(area => area.Squares.Count),
        Changes.OfType<MapSettingChange>().Where(New).Select(change => MapText.Changed(change.Field, _original!.Shape, There, Context.Tileset, Context.Tileset)),
        [.. Changes.OfType<MapEventChange>().Where(New).Select(ev => ev.ByDelta).OfType<EventDeed>()]));

    public static MapMerge Between(Game here, Game there, int id) => Between(here, there, id, encoding => new MergeContext(DeltaMerge.OtherCopy, encoding, here.Database.Is2003));

    internal static MapMerge Between(Game here, Game there, int id, Func<Encoding, MergeContext> context)
    {
        bool same = Transcode.Same(here.Encoding, there.Encoding);
        return new MapMerge(id, BytesOf(here), BytesOf(there), lcf => lcf, null, null, again: false, renames: false, new HashSet<int>(), context(same ? here.Encoding : Encoding.UTF8));

        byte[] BytesOf(Game game)
        {
            if (same) return game.ReadMapBytes(id);
            var map = game.LoadMap(id);
            map.Reencode(Encoding.UTF8, null);
            return map.ToBytes();
        }
    }

    internal MapMerge(int id, byte[] here, byte[] made, Func<byte[], byte[]> renumbered, MapOriginal? original, Placed? before, bool again, bool renames,
                      IReadOnlySet<int> reserved, MergeContext context) : base(context, again)
    {
        (_original, _renames, _reserved, _met) = (original, renames, reserved, before != null && !again);
        (_here, _there) = (here, renumbered(made));
        (Here, Made, There) = (Read(id, _here), Read(id, made), Read(id, _there));
        if (before?.LeftOut is { } left) Recall(left);
        Renumber(before?.Events ?? []);
        if (Renumber(Twins()) is { Count: > 0 } met && again)
        {
            Move(_original!.Map!, met);
            _original = MapOriginal.Of(_original.Map!);
        }
        if (_numbers.Count > 0) _there = There.ToBytes();
        AddSettings();
        AddEvents();
        AddTiles();
        Sort();
        Whole = WholeOnly();
    }

    private Map Read(int id, byte[] lcf) => Map.FromBytes(lcf, "", id, Encoding, Context.Is2003);

    private void Recall(List<string> left)
    {
        foreach (string mark in left)
        {
            string[] parts = mark.Split(' ');
            if (parts is ["tiles", var y, var from, var to] && int.TryParse(y, out int row) && int.TryParse(from, out int first) && int.TryParse(to, out int last))
                for (int x = Math.Max(0, first); x <= Math.Min(last, There.Width - 1); x++) _leftSquares.Add((x, row));
            else if (parts is ["added", var number] && int.TryParse(number, out int id))
            {
                _leftAdded.Add(id);
                Left.Add($"event {id}");
            }
            else Left.Add(mark);
        }
    }

    private Dictionary<int, int> Renumber(Dictionary<int, int> numbers)
    {
        var step = numbers.Where(number => number.Key != number.Value).ToDictionary();
        if (step.Count == 0) return step;
        var made = There.Events.Keys.Union(step.Keys).Union(Uses(There.Events.Values)).ToDictionary(id => id, DeltaId);
        var given = step.Values.ToHashSet();
        foreach (var (from, to) in step) _numbers[made[from]] = to;
        foreach (int id in made.Keys)
            if (!step.ContainsKey(id) && given.Contains(id)) _numbers[made[id]] = step[id] = Free();
        Move(There, step);
        return step;
    }

    private int OriginalId(int id) => Again ? id : DeltaId(id);

    private Dictionary<int, int> Twins()
    {
        var standing = Here.Events.Values.Where(ev => Loose(ev, There, ev.Id)).ToLookup(ev => (ev.X, ev.Y));
        var arriving = There.Events.Values.Where(ev => standing.Contains((ev.X, ev.Y)) && Loose(ev, Here, OriginalId(ev.Id))).ToList();
        var twins = new Dictionary<int, int>();
        foreach (bool alike in _original == null ? (ReadOnlySpan<bool>)[true] : [true, false])
            foreach (var ev in arriving.Where(ev => !twins.ContainsKey(ev.Id)))
                if (standing[(ev.X, ev.Y)].FirstOrDefault(own => !twins.ContainsValue(own.Id) && (!alike || Alike(own, ev))) is { } found) twins[ev.Id] = found.Id;
        while (_original == null && twins.FirstOrDefault(twin => !Same(There.Events[twin.Key], Here.Events[twin.Value])) is { Key: > 0 } wrong) twins.Remove(wrong.Key);
        return twins;

        bool Loose(MapEvent ev, Map other, int original) =>
            _original?.Print(original) == null && (other.Events.GetValueOrDefault(ev.Id) is not { } numbered || (numbered.X, numbered.Y) != (ev.X, ev.Y));

        bool Alike(MapEvent own, MapEvent ev) => own.Pages.Count == ev.Pages.Count && own.Pages.Zip(ev.Pages).All(pages => Unnumbered(pages.First).Same(Unnumbered(pages.Second)));

        EventPage Unnumbered(EventPage page)
        {
            var copy = page.Clone();
            copy.Commands = EventNumbers.Renumbered(page.Commands, Here.Id, _ => 0, Context.Is2003) ?? page.Commands;
            return copy;
        }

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
        if (_renames) copy.Name = ev.NameFor(id);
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

    private static MergeSide SideOf(bool byHere, bool byDelta) => MergePart.SideOf(byHere, byDelta) ?? MergeSide.Delta;

    private void AddEvents()
    {
        foreach (int id in Here.Events.Keys.Union(There.Events.Keys).Order().ToList())
        {
            var (here, there) = (Here.Events.GetValueOrDefault(id), There.Events.GetValueOrDefault(id));
            if (here != null && there != null && here.Same(there)) continue;
            if (_original == null)
            {
                AddEvent(id, here, there, MergeSide.Unknown, null, Deed(here, there), null);
                continue;
            }
            var theirs = Again || there == null ? there : Made.Events[DeltaId(id)];
            int key = there == null ? id : OriginalId(id);
            bool left = here != null && _leftAdded.Contains(id);
            if (left) Left.Remove($"event {id}");
            var was = left ? null : _original.Print(key);
            var (byHere, byDelta) = (Deed(key, was, here), Deed(key, was, theirs));
            if (byHere == null && byDelta == null) continue;
            if (was == null && here != null && there != null && (here.X, here.Y) != (there.X, there.Y) && !(_met && IsSame(here, there)) && Free() is > 0 and int free)
            {
                AddEvent(id, here, null, MergeSide.Here, byHere, null, null);
                AddEvent(id, null, there, MergeSide.Delta, null, byDelta, null, free, left);
            }
            else
            {
                var side = SideOf(byHere != null, byDelta != null);
                AddEvent(id, here, side == MergeSide.Here ? theirs : there, side, byHere, byDelta, was);
            }
        }
        foreach (var ev in Changes.OfType<MapEventChange>())
            if (ev is { Conflict: true, Here: not null, There: not null }) ev.CopyId = Free();
    }

    private void AddEvent(int id, MapEvent? here, MapEvent? there, MergeSide side, EventDeed? byHere, EventDeed? byDelta, EventPrint? was, int to = 0, bool left = false)
    {
        bool again = side == MergeSide.Both && Left.Contains($"event {id}");
        string why = side != MergeSide.Both ? ""
            : Why(was == null ? (here!.X, here.Y) == (there!.X, there.Y) ? "Both sides added an event here." : "Both sides have this event, each at another place."
                  : byHere == byDelta ? $"It was {MapEventChange.Did(byHere!.Value)} both here and in {Theirs}."
                  : $"It was {MapEventChange.Did(byHere!.Value)} here and {MapEventChange.Did(byDelta!.Value)} in {Theirs}.", again);
        var named = Made.Events.GetValueOrDefault(DeltaId(id));
        var sides = new EventSides(was, was == null ? null : Original?.Events[was.Id], Again ? null : named, named);
        var change = Change(side);
        switch (side == MergeSide.Both ? MergePart.SideOf(change.Parts.Select(part => part.Side)) : null)
        {
            case MergeSide.Here: AddEvent(id, here, sides.Made ?? there, MergeSide.Here, Deed(there, here), null, was, to, left); break;
            case MergeSide.Delta: AddEvent(id, here, there, MergeSide.Delta, null, Deed(here, there), was, to, left); break;
            default: Add(by => by == side ? change : Change(by), side, left); break;
        }

        MapEventChange Change(MergeSide by) => new(here, there, by == side || here == null ? sides : new EventSides(EventPrint.Of(here), here, null, named), by, Conflicting(by), why)
        {
            Id = to > 0 ? to : id, ThereId = id, DeltaId = DeltaId(id), ByHere = byHere, ByDelta = by == side ? byDelta : Deed(here, there), AsksAgain = again,
        };
    }

    internal static EventDeed? Deed(MapEvent? was, MapEvent? now) => (was, now) switch
    {
        (null, null) => null,
        (null, _) => EventDeed.Added,
        (_, null) => EventDeed.Removed,
        _ when was.Same(now) => null,
        _ => Deed((was.X, was.Y) != (now.X, now.Y),
                  was.Name != now.Name || !was.SameRest(now) || was.Pages.Count != now.Pages.Count || !was.Pages.Zip(now.Pages).All(pages => pages.First.Same(pages.Second))),
    };

    private EventDeed? Deed(int id, EventPrint? was, MapEvent? now)
    {
        if (was == null || now == null) return was != null ? EventDeed.Removed : now != null ? EventDeed.Added : null;
        if (Original?.Events[id].Same(now) == true) return null;
        var print = EventPrint.Of(now);
        return Deed(!was.SamePlace(print), !was.SameContents(print));
    }

    private static EventDeed? Deed(bool moved, bool changed) =>
        moved && changed ? EventDeed.MovedAndChanged : moved ? EventDeed.Moved : changed ? EventDeed.Changed : null;

    private readonly record struct Cell(MergeSide Side, bool Left);

    private void AddTiles()
    {
        int width = Math.Min(Here.Width, There.Width), height = Math.Min(Here.Height, There.Height);
        var was = _original?.Shape;
        var cells = new Cell?[width * height];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                var (here, there) = (Tiles(Here, x, y), Tiles(There, x, y));
                if (here == there) continue;
                var side = was == null ? MergeSide.Unknown : was.Holds(x, y) ? SideOf(Tiles(was, x, y) != here, Tiles(was, x, y) != there) : MergeSide.Both;
                bool left = (side == LeftAs || side == MergeSide.Both) && _leftSquares.Contains((x, y));
                cells[x + y * width] = new Cell(left && side != MergeSide.Both ? MergeSide.Delta : side, left);
            }
        var retiled = Changes.OfType<MapSettingChange>().FirstOrDefault(change => change is { Field: MapField.Tileset, Conflict: false })?.Side;
        foreach (var ((side, left), squares) in Areas(cells, width, height))
        {
            bool stale = retiled is { } by && by != side && !Conflicting(side);
            bool again = left && side == MergeSide.Both;
            string why = side == MergeSide.Both ? Why("Both sides changed these squares.", again)
                : !stale ? "" : side == MergeSide.Delta ? $"This game's map has another tileset now, so {Theirs}'s tiles may look wrong on it."
                : $"{Words.Capital(Theirs)}'s map has another tileset, so this game's tiles may look wrong on it.";
            Add(of => new MapTileChange(squares, of, stale || Conflicting(of), why) { AsksAgain = again }, side, left && !again);
        }
    }

    private static (ushort Lower, ushort Upper) Tiles(Map map, int x, int y) => (map.LowerAt(x, y), map.UpperAt(x, y));

    private static IEnumerable<(Cell Cell, List<(int X, int Y)> Squares)> Areas(Cell?[] cells, int width, int height)
    {
        var queue = new Queue<(int X, int Y)>();
        for (int at = 0; at < cells.Length; at++)
        {
            if (cells[at] is not { } cell) continue;
            var squares = new List<(int X, int Y)>();
            cells[at] = null;
            queue.Enqueue((at % width, at / width));
            while (queue.TryDequeue(out var square))
            {
                squares.Add(square);
                for (int y = Math.Max(0, square.Y - 1); y <= Math.Min(height - 1, square.Y + 1); y++)
                    for (int x = Math.Max(0, square.X - 1); x <= Math.Min(width - 1, square.X + 1); x++)
                        if (cells[x + y * width] == cell)
                        {
                            cells[x + y * width] = null;
                            queue.Enqueue((x, y));
                        }
            }
            yield return (cell, squares);
        }
    }

    private string? WholeOnly()
    {
        MergeSide? Clash(MapField field) => Changes.OfType<MapSettingChange>().FirstOrDefault(change => change.Field == field && change.Conflict)?.Side;
        const string whole = "so one side's whole map has to be used.";
        return Clash(MapField.Size) is { } sized
                ? sized == MergeSide.Both ? $"The map was resized both here and in {Theirs}, {whole}" : $"The two maps have different sizes, {whole}"
            : Clash(MapField.Tileset) is { } tiled
                ? tiled == MergeSide.Both ? $"The map got another tileset both here and in {Theirs}, {whole}" : $"The two maps have different tilesets, {whole}"
            : _full ? $"The map has no free event numbers left, {whole}" : null;
    }

    private protected override Func<MergeChange, bool> Among(IReadOnlyList<MergeChange> refused)
    {
        var (other, squares) = (base.Among(refused), refused.OfType<MapTileChange>().SelectMany(area => area.Squares).ToHashSet());
        return change => change is MapTileChange area ? area.Squares.Any(squares.Contains) : other(change);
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
