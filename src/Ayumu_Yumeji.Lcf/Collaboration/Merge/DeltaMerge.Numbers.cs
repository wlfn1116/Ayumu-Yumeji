namespace Ayumu_Yumeji.Lcf;

public sealed partial class DeltaMerge
{
    private readonly Dictionary<int, (Map? Here, Map? There, Lazy<GameIndex?> Uses)> _maps = [];
    private readonly Dictionary<(string Group, int Id), List<RangeUse>> _blocks = [];
    private Renumbering? _renumbering;

    private bool Free(DeltaChange change) => !IsHeld(change) && Group(change) switch
    {
        Maps => _freed.Contains(change.Id) || !_game.Tree.Maps.ContainsKey(change.Id) && _game.FileOf(_game.FileNameOf(change.Id)) == null,
        Switches or Variables or Strings => !Taken(change.Part, change.Id) || Uses(change.Part, change.Id) == Place.Shared,
        _ => true,
    };

    private bool Taken(string group, int id) =>
        _used.TryGetValue(group, out var used) ? used.Contains(id) : group == Strings && _index != null && _index.Uses(DbSections.StringVariables, id).Any();

    private enum Place { Shared, Overwritten, Unknown }

    private Place Uses(string group, int id)
    {
        if (_index == null) return Place.Unknown;
        if (!UsedSingly(group, id))
            return Blocks(group, id) is not { Count: > 0 } blocks ? Place.Unknown : blocks.Exists(block => Alike(block.At, group, id) == false) ? Place.Overwritten : Place.Shared;
        var found = Place.Unknown;
        var records = group == Switches ? _turned.Value[id].Select(by => Alike(by.Section, by.Id, group, id)) : [];
        foreach (bool? same in records.Concat((_index.Table(Section(group)).GetValueOrDefault(id) ?? []).Select(use => use.At).Distinct().Select(at => Alike(at, group, id))))
        {
            if (same == true) return Place.Shared;
            if (same == false) found = Place.Overwritten;
        }
        return found;
    }

    private static DbSection Section(string group) => group switch { Switches => DbSections.Switches, Variables => DbSections.Variables, _ => DbSections.StringVariables };

    private bool UsedSingly(string group, int id) => _index!.Table(Section(group)).ContainsKey(id) || group == Switches && _turned.Value.Contains(id);

    private List<RangeUse> Blocks(string group, int id)
    {
        if (!_blocks.TryGetValue((group, id), out var blocks))
            _blocks[(group, id)] = blocks = _index!.Ranges(Section(group)).FindAll(block => Math.Min(block.First, block.Last) <= id && id <= Math.Max(block.First, block.Last));
        return blocks;
    }

    private bool InUse(string group, int id, int from, int to = int.MaxValue) =>
        _given.Contains((group, id)) || _uses?.Uses(group, id, from, to) == true ||
        Taken(group, id) && (UsedSingly(group, id) || Blocks(group, id) is not { Count: > 0 } blocks || !blocks.TrueForAll(block => NumberRange.Crosses(block.First, block.Last, from, to)));

    private bool? Alike(CommandPlace at, string group = Switches, int id = 0)
    {
        if (at.Map <= 0) return Alike(at.InCommonEvent ? DbSections.CommonEvents : DbSections.Troops, at.Event, group, id);
        if (!Holds(_game.FileNameOf(at.Map))) return null;
        if (!_maps.TryGetValue(at.Map, out var pair))
        {
            var (here, there) = (MapOf(_game, at.Map), MapOf(_over, at.Map));
            _maps[at.Map] = pair = (here, there, new(() => there == null ? null : LcfIO.Readable(() => GameIndex.UsesIn(_over.Encoding, _over.Database.Is2003, [there]))));
        }
        if (pair.There?.Events.GetValueOrDefault(at.Event) is not { } theirs) return false;
        if (pair.Here?.Events.GetValueOrDefault(at.Event) is { } mine && mine.Same(theirs)) return true;
        return pair.Uses.Value?.Uses(Section(group), id).Any(use => use.At.Event == at.Event) == false ? false : null;
    }

    private bool? Alike(DbSection section, int record, string group, int id)
    {
        if (!Holds(_over.Database.File.Name)) return null;
        if (DeltaFolder.Record(section, _over.Database, record) is not { } there) return false;
        if (DeltaFolder.Record(section, _game.Database, record) is { } here && here.AsSpan().SequenceEqual(there)) return true;
        return LcfIO.Readable(() => Scanned(_over, section, record))?.Uses(group, id) == false ? false : null;
    }

    private static string Name(Game game, DeltaChange change, int id) =>
        change.Section is { IsTable: true } section ? game.Database.Name(section, id)
        : change.Part is DeltaChange.MapPart or DeltaChange.TreePart ? game.Tree.Name(id) : "";

    public void Number()
    {
        for (int round = 0; round < 4; round++)
        {
            Question();
            CheckRemovals();
            Entries();
            Assign();
            string now = string.Join(' ', _items.Concat(_settled).Where(item => Moved(item) || Doing(item) && (item.Change.Part == Commons || Names(item)))
                                                .Select(item => $"{Key(item.Change)}>{item.To}"));
            if (now == _numbered) return;
            _numbered = now;
            foreach (var item in _items.Union(_entries).Where(i => i.Merge != null || i.Newer)) item.Stale = true;
            Refresh(_items.Where(item => item.Change.Section != null));
        }
    }

    private void Assign()
    {
        var next = new Dictionary<string, int>
        {
            [Switches] = Math.Max(_game.Database.SwitchCount, _over.Database.SwitchCount),
            [Variables] = Math.Max(_game.Database.VariableCount, _over.Database.VariableCount),
            [Strings] = Math.Max(_game.Database.Count(DbSections.StringVariables), _over.Database.Count(DbSections.StringVariables)),
            [ItemsGroup] = Math.Max(_game.Database.Count(DbSections.Items), _over.Database.Count(DbSections.Items)),
            [ActorsGroup] = Math.Max(_game.Database.Count(DbSections.Actors), _over.Database.Count(DbSections.Actors)),
            [Commons] = Math.Max(_game.Database.Count(DbSections.CommonEvents), _over.Database.Count(DbSections.CommonEvents)),
            [Maps] = FileLimits.Highest([.. _game.Tree.Maps.Keys, .. _over.Tree.Maps.Keys, .. _game.MapFiles.Keys, .. _over.MapFiles.Keys], MapTree.MostId),
        };
        _given.Clear();
        foreach (var item in _settled)
            if (Group(item.Change) is { } group) _given.Add((group, item.To));
        foreach (var translation in _translations.Keys) _given.Add((Maps, DeltaFolder.TranslatedMap(translation.Change)));
        foreach (var item in _items)
        {
            item.To = item.Action switch
            {
                DeltaAction.Update => item.Match,
                DeltaAction.Remove or DeltaAction.Merge when item.Match > 0 => item.Match,
                DeltaAction.Keep when item.Known => item.Match,
                _ => item.Change.Id,
            };
            if (item.Action != DeltaAction.Renumber && Group(item.Change) is { } group) _given.Add((group, item.To));
        }
        foreach (var item in _items)
            if (item.Action == DeltaAction.Renumber && Group(item.Change) is { } group) item.To = Fresh(group, next);
        (_renumbering, _rangeNotes) = (null, null);
        foreach (var (item, own) in _translations) FollowMap(item, own.Options, own.Why);
    }

    private void FollowMap(DeltaItem translation, IReadOnlyList<DeltaAction> options, string why)
    {
        int map = DeltaFolder.TranslatedMap(translation.Change), to = Renumbering().Get(Maps, map);
        translation.To = to == map ? translation.Match : to;
        if (to == map && _items.Concat(_settled).Any(item => Moved(item) && Group(item.Change) == Maps && item.To == map)) translation.Turn([DeltaAction.Keep], "");
        else if (translation.To == translation.Match) translation.Turn(options, why);
        else if (_game.FileOf(DeltaFolder.FileFor(translation.Change.File, to)) == null) translation.Turn([DeltaAction.Renumber], "");
        else translation.Turn([DeltaAction.Keep, DeltaAction.Renumber], AnotherFile);
    }

    private int Fresh(string group, Dictionary<string, int> next)
    {
        if (_range is { } range && group is Switches or Variables && InRange(range, group) is > 0 and int own) return own;
        int id = next[group], from = id + 1;
        do id = group is Switches or Variables ? NumberRange.Past(_others, group == Switches, id + 1) : id + 1;
        while (InUse(group, id, from));
        if (group == Maps && id > MapTree.MostId)
            id = Enumerable.Range(1, MapTree.MostId).FirstOrDefault(map => _game.Tree.IsFree(map) && _over.Tree.IsFree(map) && !_given.Contains((group, map)), id);
        else next[group] = id;
        _given.Add((group, id));
        return id;
    }

    private int InRange(NumberRange range, string group)
    {
        bool switches = group == Switches;
        var (from, to) = range.Of(switches);
        for (int id = Math.Max(1, from); id <= to; id++)
            if (Named(_game, switches, id).Length == 0 && Named(_over, switches, id).Length == 0 && !InUse(group, id, from, to) && _given.Add((group, id)))
                return id;
        return 0;
    }

    private static string Named(Game game, bool switches, int id) => switches ? game.Database.SwitchName(id) : game.Database.VariableName(id);

    public void Follow(IReadOnlyList<NumberRange> ranges)
    {
        if (ReferenceEquals(ranges, _ranges)) return;
        Read(ranges);
        Number();
    }

    private void Read(IReadOnlyList<NumberRange> ranges) =>
        (_ranges, _range, _others, _rangeNotes) = (ranges, _author.Length > 0 ? ranges.FirstOrDefault(range => range.Name == _author) : null, NumberRange.Others(ranges, _author), null);

    private IEnumerable<string> RangeNotes()
    {
        if (_range is not { } range) yield break;
        if (range.Outside(_writes) is { } outside) yield return $"{range.Name} writes outside their range: {outside}.";
        if (_items.Exists(item => item.Action == DeltaAction.Renumber && Group(item.Change) is Switches or Variables && !range.Holds(Group(item.Change) == Switches, item.To)))
            yield return $"{range.Name}'s range is full, so some of their numbers are outside it.";
    }

    private bool Moved(DeltaItem item) => item.Action != DeltaAction.Remove && item.To != item.Change.Id && Group(item.Change) != null;

    private bool Names(DeltaItem item) => item.Change.Section is { } section && _game.NameOf(section.Struct, item.To).Length == 0;

    private Renumbering Renumbering() => _renumbering ??= new(
        _items.Concat(_settled).Where(Moved)
              .GroupBy(i => Group(i.Change)!)
              .ToDictionary(g => g.Key, g => g.GroupBy(i => i.Change.Id).ToDictionary(x => x.Key, x => x.First().To)),
        _over.Encoding, _over.Database.Is2003);

    private void Scan(bool guessing)
    {
        var scanned = _items.Where(item => item.Change.Part == DeltaChange.MapPart || item.Change.Section != null).ToList();
        var scans = new Renumbering.Unsure?[scanned.Count];
        Parallel.For(0, scanned.Count, Workers.Options(), at => scans[at] = Scanned(scanned[at].Change));
        foreach (var (item, scan) in scanned.Zip(scans))
            if (scan != null) _scans[item] = scan;
        var broken = scanned.FindAll(item => !_scans.ContainsKey(item));
        if (broken.Count > 0)
        {
            _items.RemoveAll(broken.Contains);
            _notes.Add($"{Words.Listed(broken.Select(item => item.Change.Section == null ? item.Change.File : item.Change.What))} can't be read, so {(broken.Count == 1 ? "it was" : "they were")} left out.");
        }
        _uses = ScanOf(_items);
        _guessing = guessing && _index != null;
        _sure = [.. _items.Where(i => i.Action is DeltaAction.Renumber or DeltaAction.Update && !i.Choice && !i.Known).Select(i => (i, i.Action))];
        if (!_guessing) return;
        foreach (var scan in _scans.Values.ToList()) Unnamed(scan);
        _maps.Clear();
    }

    private Renumbering.Unsure? Scanned(DeltaChange change) => Scanned(_over, change, change.Id);

    private Renumbering.Unsure? Scanned(Game game, DeltaChange change, int id) => _scanned.GetOrAdd((game, change.Part, id), _ => LcfIO.Readable(() =>
    {
        if (change.Section is { } section) return Scanned(game, section, id);
        var scan = ScanOf([]);
        if (Load(game, id) is { } map) scan.Scan(map);
        return scan;
    }));

    private Renumbering.Unsure Scanned(Game game, DbSection section, int id)
    {
        var scan = ScanOf([]);
        if (DeltaFolder.Record(game, section, id) is { } record) scan.Scan(section, record);
        return scan;
    }

    private void Question()
    {
        if (!_guessing && _sure.Count == 0) return;
        var unsure = ScanOf(_items.Where(Doing));
        while (Doubted(unsure)) unsure = ScanOf(_items.Where(Doing));
        if (!_guessing) return;
        var before = _items.FindAll(item => item.Unnamed);
        var now = Unnamed(unsure);
        if (now.SequenceEqual(before)) return;
        _items.RemoveAll(item => item.Unnamed);
        _items.AddRange(now);
        Version++;
    }

    private Renumbering.Unsure ScanOf(IEnumerable<DeltaItem> items)
    {
        var unsure = new Renumbering.Unsure(_over.Encoding, _over.Database.Is2003);
        foreach (var item in items)
            if (_scans.TryGetValue(item, out var scan)) unsure.Add(scan);
        return unsure;
    }

    private bool Doubted(Renumbering.Unsure unsure)
    {
        bool changed = false;
        foreach (var (item, sure) in _sure)
        {
            string? why = Group(item.Change) is { } group ? unsure.Covers(group, item.Change.Id) ?? _scans.GetValueOrDefault(item)?.Covers(group, item.Change.Id) : null;
            changed |= item.Doubt(sure, why == null ? null : $"{Words.Capital(Theirs)} {why}, so not every reference to it can be found.");
        }
        return changed;
    }

    private List<DeltaItem> Unnamed(Renumbering.Unsure used) =>
        [.. Unnamed(DbSections.Switches, used.Switches), .. Unnamed(DbSections.Variables, used.Variables), .. Unnamed(DbSections.StringVariables, used.Strings)];

    private IEnumerable<DeltaItem> Unnamed(DbSection section, HashSet<int> used)
    {
        foreach (int id in used.Order())
        {
            if (!_unnamed.TryGetValue((section.Key, id), out var item)) _unnamed[(section.Key, id)] = item = Unnamed(section, id);
            if (item != null) yield return item;
        }
    }

    private DeltaItem? Unnamed(DbSection section, int id)
    {
        if (DeltaFolder.Record(section, _over.Database, id) != null || _items.Exists(i => i.Change.Part == section.Key && i.Change.Id == id)) return null;
        var change = new DeltaChange("", section.Key, id, DeltaKind.Added, "", DeltaFolder.UsedWithoutName, null);
        if (Earlier(change, exact: false, out var earlier))
        {
            if (earlier is not { Action: DeltaAction.Update }) return null;
            earlier.To = earlier.Match;
            _settled.Add(earlier);
            return null;
        }
        if (StillSame(change) is { } doubted) return doubted;
        if (!Taken(section.Key, id) || UsedBefore(change, sure: true) == true || Uses(section.Key, id) is var place && place == Place.Shared) return null;
        return place == Place.Overwritten && UsedBefore(change, sure: false) != true
            ? new DeltaItem(change, DeltaAction.Renumber, [DeltaAction.Renumber, DeltaAction.Keep], $"This game uses it for something of its own, and {Theirs} uses it without a name.")
                { Unnamed = true }
            : SameOrNot(change);
    }

    private DeltaItem SameOrNot(DeltaChange change) =>
        new(change, DeltaAction.Keep, [DeltaAction.Keep, DeltaAction.Renumber], $"{Words.Capital(Theirs)} uses it without a name, and it can't be told whether this game means the same thing by it.")
            { Unnamed = true };

    private bool? UsedBefore(DeltaChange number, bool sure)
    {
        var users = Array.FindAll(_merging.Value, thing => thing.Uses?.Uses(number.Part, number.Id) == true);
        return users.Length == 0 ? null : Array.Exists(users, user => user.Same || !sure && user.Alike);
    }

    private (bool Same, bool Alike, Renumbering.Unsure? Uses)[] MergedBefore()
    {
        var before = new List<Merged>();
        foreach (var (key, was) in _unmarked ? _before : [])
            if (was.From != null && Numbered(key) is { } change)
                before.Add(new(_base != null && DeltaFolder.Bytes(_base, change, change.Id) == null ? change with { Kind = DeltaKind.Added } : change, was, Exact: _base != null));
        var traces = Traces(before);
        var things = new (bool Same, bool Alike, Renumbering.Unsure? Uses)[before.Count];
        Parallel.For(0, before.Count, Workers.Options(), at =>
        {
            var (change, was, _) = before[at];
            things[at] = (traces[at] == Trace.Here && (HashOf(_over, change, change.Id) == was.From || StillThere(change, was)), traces[at] is not (Trace.Undone or Trace.Gone) && IsSameThing(change, was.To), Scanned(change));
        });
        return things;
    }

    private bool IsSameThing(DeltaChange change, int here) =>
        Name(_over, change, change.Id) == Name(_game, change, here) || here == change.Id && _base != null && DeltaFolder.Bytes(_base, change, here) != null;
}
