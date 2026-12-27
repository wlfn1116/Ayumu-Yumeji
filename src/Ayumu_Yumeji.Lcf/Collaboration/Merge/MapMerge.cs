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
    private bool? _shares;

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
            if (Deed(new Origin(print, Original?.Events.GetValueOrDefault(id)), made) == null) continue;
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

    internal static bool IsSame(MapEvent here, MapEvent there) => Signs(here, there) > 1;

    private static int Signs(MapEvent here, MapEvent there) => new[]
    {
        (here.X, here.Y) == (there.X, there.Y), here.Name == there.Name && IsOwnName(here.Name),
        Picture(here) is var picture && picture != ("", 0) && picture == Picture(there), ShareLines(Lines(here), Lines(there)),
    }.Count(same => same);

    private static bool ShareLines(EventCommand[] here, EventCommand[] there) => Held(here, there) * 4 > Math.Min(here.Length, there.Length) * 3;

    private static int Held(EventCommand[] here, EventCommand[] there) => LineDiff.Holds(there, here).Count(held => held);

    private bool IsOne(MapEvent here, MapEvent there)
    {
        bool named = here.Name == there.Name, related = _met || SharesNew();
        return (named || related) && IsSame(here, there) || named && (related || Lines(here).Length > 0) && !IsBlank(here) && Alike(here, there);
    }

    private bool SharesNew() => _shares ??= Here.Events.Values.Any(ev => !_was.ContainsKey(ev.Id) && !IsBlank(ev) && There.Events.Values.Any(there =>
        (there.X, there.Y) == (ev.X, ev.Y) && !_was.ContainsKey(there.Id) && there.NameFor(ev.Id) == ev.Name && Alike(ev, there)));

    private static bool IsBlank(MapEvent ev) => EventPrint.Of(ev).Pages.TrueForAll(page => page == BlankPage);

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
                      IReadOnlySet<int> reserved, MergeContext context, Func<MergePick, string?>? another = null) : base(context, again)
    {
        (_original, _renames, _reserved, _met) = (original, renames, reserved, before != null && !again);
        (_here, _there) = (here, renumbered(made));
        (Here, Made, There) = (Read(id, _here), Read(id, made), Read(id, _there));
        Renumber(Standing(before?.Events ?? []));
        if (before?.LeftOut is { } leftOut) Recall(leftOut, before.Events ?? []);
        _own = There.Events.ToDictionary(ev => ev.Key, ev => Again ? ev.Value : Made.Events[DeltaId(ev.Key)]);
        Pair();
        if (_numbers.Count > 0) _there = There.ToBytes();
        AddSettings();
        AddEvents();
        AddTiles();
        Sort();
        Another = AnotherMap(another);
        Whole = WholeOnly();
    }

    private Map Read(int id, byte[] lcf) => Map.FromBytes(lcf, "", id, Encoding, Context.Is2003);

    private void Recall(List<string> left, Dictionary<int, int> events)
    {
        foreach (string mark in left)
        {
            string[] parts = mark.Split(' ');
            if (parts is ["tiles", var y, var from, var to] && int.TryParse(y, out int row) && int.TryParse(from, out int first) && int.TryParse(to, out int last))
                for (int x = Math.Max(0, first); x <= Math.Min(last, There.Width - 1); x++) _leftSquares.Add((x, row));
            else if (parts is [("added" or "event") and var what, var number] && int.TryParse(number, out int then))
            {
                int id = Now(then);
                if (what == "added") _leftAdded.Add(id);
                Left.Add($"event {id}");
            }
            else Left.Add(mark);
        }

        int Now(int id) => !Again && events.FirstOrDefault(number => number.Value == id) is { Key: > 0 and var made } ? _numbers.GetValueOrDefault(made, made) : id;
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
                AddEvent(id, here, there, null, MergeSide.Unknown, null, Deed(here, there), default);
                continue;
            }
            bool left = here != null && _leftAdded.Contains(id);
            if (left) Left.Remove($"event {id}");
            var was = left ? default : OriginOf(id, here);
            var theirs = there == null ? null : OwnEvent(id, was);
            var (byHere, byDelta) = (Deed(was, here), Deed(was, theirs));
            if (byHere == null && byDelta == null) continue;
            if (was.Print == null && here != null && there != null && (here.X, here.Y) != (there.X, there.Y) && !IsOne(here, there) && Free() is > 0 and int free)
            {
                AddEvent(id, here, null, null, MergeSide.Here, byHere, null, default);
                AddEvent(id, null, there, theirs, MergeSide.Delta, null, byDelta, default, free, left);
            }
            else
            {
                var side = SideOf(byHere != null, byDelta != null);
                AddEvent(id, here, side == MergeSide.Here ? theirs : there, theirs, side, byHere, byDelta, was);
            }
        }
        foreach (var ev in Changes.OfType<MapEventChange>())
            if (ev is { Conflict: true, Here: not null, There: not null }) ev.CopyId = Free();
    }

    private void AddEvent(int id, MapEvent? here, MapEvent? there, MapEvent? theirs, MergeSide side, EventDeed? byHere, EventDeed? byDelta, Origin was, int to = 0, bool left = false)
    {
        bool again = side == MergeSide.Both && Left.Contains($"event {id}");
        string why = side != MergeSide.Both ? ""
            : Why(was.Print == null ? (here!.X, here.Y) == (there!.X, there.Y) ? "Both sides added an event here." : "Both sides have this event, each at another place."
                  : byHere == byDelta ? $"It was {MapEventChange.Did(byHere!.Value)} both here and in {Theirs}."
                  : $"It was {MapEventChange.Did(byHere!.Value)} here and {MapEventChange.Did(byDelta!.Value)} in {Theirs}.", again);
        var named = there == null ? null : Made.Events.GetValueOrDefault(DeltaId(id));
        var sides = new EventSides(was.Print, was.Event, theirs ?? named, named);
        var change = Change(side);
        switch (side == MergeSide.Both ? MergePart.SideOf(change.Parts.Select(part => part.Side)) : null)
        {
            case MergeSide.Here: AddEvent(id, here, theirs, theirs, MergeSide.Here, Deed(there, here), null, was, to, left); break;
            case MergeSide.Delta: AddEvent(id, here, there, theirs, MergeSide.Delta, null, Deed(here, there), was, to, left); break;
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

    private static EventDeed? Deed(Origin was, MapEvent? now)
    {
        if (was.Print is not { } before || now == null) return was.Print != null ? EventDeed.Removed : now != null ? EventDeed.Added : null;
        if (was.Event?.Same(now) == true) return null;
        var print = EventPrint.Of(now);
        return Deed(!before.SamePlace(print), !before.SameContents(print));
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
}
