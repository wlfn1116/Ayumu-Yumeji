using System.Numerics;
using System.Text;

namespace Ayumu_Yumeji.Lcf;

public sealed class MapMerge : ItemMerge
{
    private readonly byte[] _here, _there;
    private readonly bool _renames;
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

    internal override bool Untaken()
    {
        if (_original is not { } original) return false;
        foreach (int id in There.Events.Keys)
            if (original.Print(OriginalId(id)) is var was && Deed(OriginalId(id), was, Made.Events[DeltaId(id)]) != null && !Back(was, id)) return false;
        foreach (int id in original.Ids.Distinct().ToList())
            if (original.Print(id) is { } was && !Made.Events.ContainsKey(id) && !Back(was, id)) return false;
        foreach (var field in Enum.GetValues<MapField>())
            if (Value(original.Shape, field) is var was && !was.Equals(Value(There, field)) && !was.Equals(Value(Here, field))) return false;
        for (int y = 0; y < Math.Min(Here.Height, There.Height); y++)
            for (int x = 0; x < Math.Min(Here.Width, There.Width); x++)
                if (original.Shape.Holds(x, y) && Tiles(original.Shape, x, y) is var was && was != Tiles(There, x, y) && was != Tiles(Here, x, y)) return false;
        return true;

        bool Back(EventPrint? was, int id) => Here.Events.GetValueOrDefault(id) is { } here ? was != null && Deed(was.Id, was, here) == null : was == null;
    }

    private protected override string Said()
    {
        Func<int, string> tileset = id => Context.NameOf(DbSections.Tilesets.Struct, id);
        return string.Join(", ", GameCompare.Counted(
            Changes.OfType<MapTileChange>().Where(New).Sum(area => area.Squares.Count),
            Changes.OfType<MapSettingChange>().Where(New).Select(change => MapText.Changed(change.Field, _original!.Shape, There, tileset, tileset)),
            [.. Changes.OfType<MapEventChange>().Where(New).Select(ev => ev.ByDelta).OfType<EventDeed>()]));
    }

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
        (_original, _renames, _reserved) = (original, renames, reserved);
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

    public bool BackgroundAsOne => Here.HasParallax != There.HasParallax;

    private void AddSettings()
    {
        foreach (var field in Differing(Here, There))
        {
            var side = MergeSide.Unknown;
            if (_original != null)
            {
                object was = Value(_original.Shape, field);
                side = SideOf(!was.Equals(Value(Here, field)), !was.Equals(Value(There, field)));
            }
            bool again = side == MergeSide.Both && Left.Contains(field.ToString());
            Add(by => new MapSettingChange(field, by, Conflicting(by), by == MergeSide.Both ? Why("Both sides changed it.", again) : "") { AsksAgain = again }, side);
        }
    }

    private static readonly int[] KnownSettings =
        [1, 0x0B, 0x1F, 0x20, 0x21, 0x22, 0x23, 0x24, 0x25, 0x26, .. Dungeon.Fields, .. MapOriginal.NotSettings];

    internal static List<MapField> Differing(Map here, Map there)
    {
        bool asOne = here.HasParallax != there.HasParallax;
        return [.. Enum.GetValues<MapField>().Where(field => !(asOne && field is MapField.ParallaxAcross or MapField.ParallaxDown) &&
                                                             !Value(here, field, asOne).Equals(Value(there, field, asOne)))];
    }

    private object Value(Map map, MapField field) => Value(map, field, BackgroundAsOne);

    private static object Value(Map map, MapField field, bool backgroundAsOne) => field switch
    {
        MapField.Parallax when backgroundAsOne => (map.HasParallax, Background(map), Across(map), Down(map)),
        MapField.Size => (map.Width, map.Height),
        MapField.Tileset => map.ChipsetId,
        MapField.ScrollType => map.ScrollType,
        MapField.Parallax => Background(map),
        MapField.ParallaxAcross => Across(map),
        MapField.ParallaxDown => Down(map),
        MapField.Dungeon => Generator(map),
        _ => Convert.ToBase64String(LcfIO.StructBytes(map.Raw.Except(KnownSettings))),
    };

    private static string Background(Map map) => map.HasParallax ? map.ParallaxName : "";

    private static (bool Loops, bool Scrolls, int Speed) Across(Map map) => Drift(map.HasParallax && map.ParallaxLoopX, map.ParallaxAutoX, map.ParallaxSpeedX);

    private static (bool Loops, bool Scrolls, int Speed) Down(Map map) => Drift(map.HasParallax && map.ParallaxLoopY, map.ParallaxAutoY, map.ParallaxSpeedY);

    private static (bool Loops, bool Scrolls, int Speed) Drift(bool loops, bool scrolls, int speed) =>
        (loops, loops && scrolls, loops && scrolls ? speed : 0);

    private static string Generator(Map map)
    {
        var settings = Dungeon.Read(map.Raw, out bool made);
        if (!made) return "";
        var fields = new ChunkList();
        Dungeon.Write(fields, settings);
        return Convert.ToBase64String(LcfIO.StructBytes(fields));
    }

    private void Set(Map map, Map from, MapField field)
    {
        var (to, take) = (map.Settings, from.Settings);
        switch (field)
        {
            case MapField.Tileset: to = to with { ChipsetId = take.ChipsetId }; break;
            case MapField.ScrollType: to = to with { ScrollType = take.ScrollType }; break;
            case MapField.Parallax when BackgroundAsOne: to = take with { ChipsetId = to.ChipsetId, ScrollType = to.ScrollType }; break;
            case MapField.Parallax: to = to with { HasParallax = take.HasParallax, ParallaxName = take.ParallaxName }; break;
            case MapField.ParallaxAcross:
                to = to with { ParallaxLoopX = take.ParallaxLoopX, ParallaxAutoX = take.ParallaxAutoX, ParallaxSpeedX = take.ParallaxSpeedX };
                break;
            case MapField.ParallaxDown:
                to = to with { ParallaxLoopY = take.ParallaxLoopY, ParallaxAutoY = take.ParallaxAutoY, ParallaxSpeedY = take.ParallaxSpeedY };
                break;
            case MapField.Dungeon: map.SetDungeonFields(from.DungeonFields()); break;
            case MapField.Other: map.SetRaw(KnownSettings, from.Raw); break;
        }
        map.Set(to);
    }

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
            if (was == null && here != null && there != null && (here.X, here.Y) != (there.X, there.Y) && Free() is > 0 and int free)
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
            : Why(was == null ? "Both sides added an event here."
                  : byHere == byDelta ? $"It was {MapEventChange.Did(byHere!.Value)} both here and in {Theirs}."
                  : $"It was {MapEventChange.Did(byHere!.Value)} here and {MapEventChange.Did(byDelta!.Value)} in {Theirs}.", again);
        var sides = new EventSides(was, was == null ? null : Original?.Events[was.Id], Again ? null : Made.Events.GetValueOrDefault(DeltaId(id)));
        var change = Change(side);
        switch (side == MergeSide.Both ? MergePart.SideOf(change.Parts.Select(part => part.Side)) : null)
        {
            case MergeSide.Here: AddEvent(id, here, sides.Made ?? there, MergeSide.Here, Deed(there, here), null, was, to, left); break;
            case MergeSide.Delta: AddEvent(id, here, there, MergeSide.Delta, null, Deed(here, there), was, to, left); break;
            default: Add(by => by == side ? change : Change(by), side, left); break;
        }

        MapEventChange Change(MergeSide by) => new(here, there, by == side || here == null ? sides : new EventSides(EventPrint.Of(here), here, null), by, Conflicting(by), why)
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

    public Map Result()
    {
        if (AllHere || AllDelta) return Read(Here.Id, AllHere ? _here : _there);
        var map = Read(Here.Id, _here);
        foreach (var setting in Changes.OfType<MapSettingChange>().Where(change => change.Pick == MergePick.Delta).OrderBy(change => change.Field))
            if (setting.Field == MapField.Size) Resize(map);
            else Set(map, There, setting.Field);
        var (numbers, none) = (Numbers(), new Dictionary<int, int>());
        foreach (var change in Changes)
        {
            var follows = change.Side == MergeSide.Here ? none : numbers;
            switch (change)
            {
                case MapTileChange { Pick: MergePick.Delta } tiles:
                    foreach (var (x, y) in tiles.Squares)
                    {
                        map.SetLower(x, y, There.LowerAt(x, y));
                        map.SetUpper(x, y, There.UpperAt(x, y));
                    }
                    break;
                case MapEventChange { Pick: MergePick.Delta, There: null } gone:
                    map.RemoveEvent(gone.Id);
                    break;
                case MapEventChange { Pick: MergePick.Delta or MergePick.Both, There: { } there } ev:
                    Put(map, there, ev.Pick == MergePick.Both ? ev.CopyId : ev.Id, follows);
                    break;
                case MapEventChange { Pick: MergePick.Parts, There: { } there } ev:
                    Mix(map, ev, there, follows);
                    break;
            }
        }
        return map;
    }

    private void Resize(Map map)
    {
        ushort[] lower = [.. There.Lower], upper = [.. There.Upper];
        for (int y = 0; y < Math.Min(map.Height, There.Height); y++)
            for (int x = 0; x < Math.Min(map.Width, There.Width); x++)
                (lower[x + y * There.Width], upper[x + y * There.Width]) = Tiles(map, x, y);
        map.SetLayers(There.Width, There.Height, lower, upper);
    }

    private void Mix(Map map, MapEventChange change, MapEvent there, IReadOnlyDictionary<int, int> numbers)
    {
        var ev = map.Events[change.Id];
        bool Takes(string part) => change.Part(part) is { Pick: MergePick.Delta };
        if (Takes(MapEventChange.Place)) (ev.X, ev.Y) = (there.X, there.Y);
        if (Takes(MapEventChange.Name)) ev.Name = there.Name;
        if (Takes(MapEventChange.Rest)) ev.TakeRest(there);
        var pages = change.Pages.Result(at => ev.Pages[at], Theirs, Mixed).ToList();
        ev.Pages.Clear();
        ev.Pages.AddRange(pages.Count > 0 ? pages : [EventPage.New()]);
        map.Touch(ev);

        EventPage Theirs(int at)
        {
            var page = there.Pages[at].Clone();
            Follow(page, numbers);
            return page;
        }

        static EventPage Mixed(PageSlot slot, EventPage page, EventPage theirs)
        {
            foreach (var (fact, part) in slot.Facts)
                if (part.Pick == MergePick.Delta) PageFacts.Copy(theirs, page, Enum.Parse<PageFact>(fact));
            page.Commands = slot.Commands!.Result(EventCommand.Ended(page.Commands), EventCommand.Ended(theirs.Commands));
            return page;
        }
    }

    public override byte[] ToBytes() => AllHere ? _here : AllDelta ? _there : Result().ToBytes();

    internal (byte[] Lcf, Dictionary<int, int>? Events, List<string>? LeftOut) Settled()
    {
        var (moved, numbers) = (Numbers(), FinalNumbers());
        byte[] lcf = _there;
        if (moved.Count > 0)
        {
            var map = Read(Here.Id, _there);
            Move(map, moved);
            lcf = map.ToBytes();
        }
        return (lcf, numbers.Count > 0 ? numbers : null, LeftOut());
    }

    private protected override IReadOnlyList<MergeProblem> Found()
    {
        var result = Result();
        var problems = new List<MergeProblem>();
        foreach (var ev in result.Events.Values)
            if (!result.Holds(ev.X, ev.Y) && !Stays(Here, ev) && !Stays(There, ev))
                problems.Add(new($"{MapEvent.DefaultName(ev.Id)} at ({ev.X}, {ev.Y}) is outside the map.", ev.Id));
        foreach (var square in result.Events.Values.GroupBy(ev => (ev.X, ev.Y)).Where(square => square.Count() > 1))
            if (!square.All(ev => At(Here, ev)) && !square.All(ev => At(There, ev)))
                problems.Add(new($"{string.Join(" and ", square.Select(ev => MapEvent.DefaultName(ev.Id)))} share the square ({square.Key.X}, {square.Key.Y}).",
                                 [.. square.Select(ev => ev.Id).Reverse()]));
        var gone = Here.Events.Keys.Concat(There.Events.Keys).Concat(Changes.OfType<MapEventChange>().Select(ev => ev.Id))
                       .Where(id => !result.Events.ContainsKey(id)).ToHashSet();
        if (gone.Count > 0)
            foreach (var ev in result.Events.Values)
                foreach (int lost in Uses([ev]).Distinct().Where(gone.Contains))
                    if (!Lost(Here, ev, lost) && !Lost(There, ev, lost))
                        problems.Add(new($"{MapEvent.DefaultName(ev.Id)} uses {MapEvent.DefaultName(lost)}, which isn't on the map.", ev.Id, lost));
        var numbers = Numbers();
        var arrived = new Dictionary<int, MapEventChange>();
        foreach (var ev in Changes.OfType<MapEventChange>())
        {
            if (ev is not { Side: not MergeSide.Here, Pick: MergePick.Delta or MergePick.Both or MergePick.Parts, There: { } there }) continue;
            int id = numbers.GetValueOrDefault(there.Id, ev.Id);
            arrived[id] = ev;
            foreach (var (from, to) in numbers)
                if (there.Pages.Exists(page => EventNumbers.MayUse(page.Commands, from)))
                    problems.Add(new($"{MapEvent.DefaultName(id)} may still go by {from}, the old number of {MapEvent.DefaultName(to)}.", id));
            foreach (int used in Uses([there]).Distinct().Where(used => !There.Events.ContainsKey(used) && result.Events.ContainsKey(used)))
                problems.Add(new($"{MapEvent.DefaultName(id)} uses {MapEvent.DefaultName(used)}, which {Theirs}'s map doesn't have. It's another event here.", id));
        }
        var fresh = result.Events.Keys.Where(id => !Here.Events.ContainsKey(id)).ToHashSet();
        foreach (var ev in result.Events.Values.Where(_ => fresh.Count > 0))
            foreach (int used in OwnUses(ev).Distinct().Where(fresh.Contains))
                problems.Add(new($"{MapEvent.DefaultName(ev.Id)} uses {MapEvent.DefaultName(used)}, which wasn't on this map before. It's {Theirs}'s event now.", ev.Id, used));
        foreach (var (from, to) in FinalNumbers())
            foreach (var common in Context.Commons().Where(common => EventNumbers.Uses(common.Commands, Here.Id, from, Context.Is2003)))
                problems.Add(new($"Common event {common.Id:0000} uses {MapEvent.DefaultName(from)}, but {Theirs}'s event is {MapEvent.DefaultName(to)} here.", to));
        foreach (var change in Changes.OfType<MapEventChange>().Where(change => change.Pick == MergePick.Parts)) problems.AddRange(Clashing(change, result.Events[change.Id]));
        return problems;

        IEnumerable<int> OwnUses(MapEvent ev) => !arrived.TryGetValue(ev.Id, out var change) ? Uses([ev])
            : change.Pick == MergePick.Parts ? Uses([ev]).Intersect(Uses([change.Here!])).Except(Uses([change.There!])) : [];
        static bool At(Map map, MapEvent ev) => map.Events.TryGetValue(ev.Id, out var own) && (own.X, own.Y) == (ev.X, ev.Y);
        static bool Stays(Map map, MapEvent ev) => At(map, ev) && !map.Holds(ev.X, ev.Y);
        bool Lost(Map map, MapEvent ev, int id) => !map.Events.ContainsKey(id) && map.Events.TryGetValue(ev.Id, out var own) && Uses([own]).Contains(id);
    }

    private IEnumerable<MergeProblem> Clashing(MapEventChange change, MapEvent ev)
    {
        var (here, there, name, at) = (change.Here!.Pages, change.There!.Pages, MapEvent.DefaultName(ev.Id), 0);
        foreach (var (slot, from) in change.Pages.Kept())
        {
            at++;
            if (from == MergePick.Parts)
                foreach (string text in MergeClashes.Of(Context, slot.Commands!, Side(slot, MergePick.Here), Side(slot, MergePick.Delta))) yield return Problem($"{name} page {at}: {text}", slot);
            if (Hidden(ev.Pages, at - 1) is >= 0 and var later && Hidden(here, slot.Here) < 0 && Hidden(there, slot.There) < 0)
                yield return Problem($"{name} never shows page {at}, because page {later + 1} is always shown instead.", slot);
        }

        MergeProblem Problem(string text, PageSlot slot) => new(text, ev.Id) { Change = change, Slot = slot };
        int Hidden(List<EventPage> pages, int page) => PageRules.HiddenBy(pages, page, Context.Is2003);

        SideChange Side(PageSlot slot, MergePick by)
        {
            var (own, other) = by == MergePick.Here ? (here[slot.Here], there[slot.There]) : (there[slot.There], here[slot.Here]);
            bool Brings(PageFact fact) => slot.Facts.GetValueOrDefault(fact.ToString())?.Brings(by) == true;
            return slot.Commands!.Change(by) with
            {
                Needs = [.. PageRules.Reads(own.Condition, Context.Is2003).Where(need => Brings((PageFact)BitOperations.Log2((uint)need.Bit))).Select(need => (need.Kind, need.Id))],
                Trigger = own.TriggerName, Triggers = Brings(PageFact.Trigger) && Math.Max(own.Trigger, other.Trigger) >= EventPage.Autorun,
            };
        }
    }
}
