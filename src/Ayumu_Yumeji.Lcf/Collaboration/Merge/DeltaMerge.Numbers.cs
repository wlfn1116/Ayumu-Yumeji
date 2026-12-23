namespace Ayumu_Yumeji.Lcf;

public sealed partial class DeltaMerge
{
    private readonly Dictionary<int, (Map? Here, Map? There)> _maps = [];
    private Renumbering? _renumbering;

    private bool Free(DeltaChange change) => Group(change) switch
    {
        Maps => !_game.Tree.Maps.ContainsKey(change.Id) && _game.FileOf(_game.FileNameOf(change.Id)) == null,
        Switches or Variables or Strings => !Taken(change.Part, change.Id) || Uses(change.Part, change.Id) == Place.Shared,
        _ => true,
    };

    private bool Taken(string group, int id) =>
        _used.TryGetValue(group, out var used) ? used.Contains(id) : group == Strings && _index != null && _index.Uses(DbSections.StringVariables, id).Any();

    private enum Place { Shared, Overwritten, Unknown }

    private Place Uses(string group, int id)
    {
        if (_index == null) return Place.Unknown;
        var found = Place.Unknown;
        var section = group switch { Switches => DbSections.Switches, Variables => DbSections.Variables, _ => DbSections.StringVariables };
        var records = group == Switches ? _turned.Value[id].Select(by => Alike(by.Section, by.Id)) : [];
        foreach (bool? same in records.Concat((_index.Table(section).GetValueOrDefault(id) ?? []).Select(use => use.At).Distinct().Select(Alike)))
        {
            if (same == true) return Place.Shared;
            if (same == false) found = Place.Overwritten;
        }
        return found;
    }

    private bool? Alike(CommandPlace at)
    {
        if (at.Map <= 0) return Alike(at.InCommonEvent ? DbSections.CommonEvents : DbSections.Troops, at.Event);
        if (!File.Exists(OnDisk.Place(_delta, _game.FileNameOf(at.Map)))) return null;
        if (!_maps.TryGetValue(at.Map, out var pair)) _maps[at.Map] = pair = (MapOf(_game, at.Map), MapOf(_over, at.Map));
        return pair.Here?.Events.GetValueOrDefault(at.Event) is { } mine && pair.There?.Events.GetValueOrDefault(at.Event) is { } theirs && mine.Same(theirs);
    }

    private bool? Alike(DbSection section, int id) =>
        !File.Exists(OnDisk.Place(_delta, _over.Database.File.Name)) ? null
        : DeltaFolder.Record(section, _game.Database, id) is { } here && DeltaFolder.Record(section, _over.Database, id) is { } there && here.AsSpan().SequenceEqual(there);

    private static string Name(Game game, DeltaChange change, int id) =>
        change.Section is { IsTable: true } section ? game.Database.Name(section, id)
        : change.Part is DeltaChange.MapPart or DeltaChange.TreePart ? game.Tree.Name(id) : "";

    public void Number()
    {
        for (int round = 0; round < 4; round++)
        {
            Question();
            Assign();
            string now = string.Join(' ', _items.Concat(_settled).Where(item => Moved(item) || Doing(item) && item.Change.Part == Commons)
                                                .Select(item => $"{Key(item.Change)}>{item.To}"));
            if (now == _numbered) return;
            _numbered = now;
            foreach (var item in _items.Where(i => i.Merge != null)) item.Stale = true;
            Refresh(_items.Where(item => item.Merge is RecordMerge));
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
            [Maps] = new[] { _game.Tree.Maps.Keys.DefaultIfEmpty().Max(), _over.Tree.Maps.Keys.DefaultIfEmpty().Max(), _game.MapFiles.Keys.DefaultIfEmpty().Max(), _over.MapFiles.Keys.DefaultIfEmpty().Max() }.Max(),
        };
        _given.Clear();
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
        _renumbering = null;
    }

    private int Fresh(string group, Dictionary<string, int> next)
    {
        if (_range is { } range && group is Switches or Variables && InRange(range, group) is > 0 and int own) return own;
        int id = next[group];
        do id++;
        while (Taken(group, id) || _given.Contains((group, id)));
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
            if (Named(_game, switches, id).Length == 0 && Named(_over, switches, id).Length == 0 && !Taken(group, id) && _given.Add((group, id)))
                return id;
        return 0;
    }

    private static string Named(Game game, bool switches, int id) => switches ? game.Database.SwitchName(id) : game.Database.VariableName(id);

    private bool Moved(DeltaItem item) => item.Action != DeltaAction.Remove && item.To != item.Change.Id && Group(item.Change) != null;

    private Renumbering Renumbering() => _renumbering ??= new(
        _items.Concat(_settled).Where(Moved)
              .GroupBy(i => Group(i.Change)!)
              .ToDictionary(g => g.Key, g => g.GroupBy(i => i.Change.Id).ToDictionary(x => x.Key, x => x.First().To)),
        _over.Encoding, _over.Database.Is2003);

    private void Scan(bool guessing)
    {
        var scanned = _items.Where(item => item.Change.Part == DeltaChange.MapPart || item.Change.Section != null).ToList();
        var scans = new Renumbering.Unsure?[scanned.Count];
        Parallel.For(0, scanned.Count, Workers.Options(), at => scans[at] = LcfIO.Readable(() => Scanned(scanned[at].Change)));
        foreach (var (item, scan) in scanned.Zip(scans))
            if (scan != null) _scans[item] = scan;
        var broken = scanned.FindAll(item => !_scans.ContainsKey(item));
        if (broken.Count > 0)
        {
            _items.RemoveAll(broken.Contains);
            _notes.Add($"{Words.Listed(broken.Select(item => item.Change.Section == null ? item.Change.File : item.Change.What))} can't be read, so {(broken.Count == 1 ? "it was" : "they were")} left out.");
        }
        _guessing = guessing && _index != null;
        _sure = [.. _items.Where(i => i.Action is DeltaAction.Renumber or DeltaAction.Update && !i.Choice && !i.Known).Select(i => (i, i.Action))];
        if (!_guessing) return;
        foreach (var scan in _scans.Values.ToList()) Unnamed(scan);
        _maps.Clear();
    }

    private Renumbering.Unsure Scanned(DeltaChange change)
    {
        var scan = new Renumbering.Unsure(_over.Encoding, _over.Database.Is2003);
        if (change.Section is { } section && DeltaFolder.Record(_over, section, change.Id) is { } record) scan.Scan(section, record);
        else if (change.Part == DeltaChange.MapPart && Load(_over, change.Id) is { } map) scan.Scan(map);
        return scan;
    }

    private void Question()
    {
        if (!_guessing && _sure.Count == 0) return;
        var unsure = ScanOfChosen();
        while (Doubted(unsure)) unsure = ScanOfChosen();
        if (!_guessing) return;
        var before = _items.FindAll(item => item.Unnamed);
        var now = Unnamed(unsure);
        if (now.SequenceEqual(before)) return;
        _items.RemoveAll(item => item.Unnamed);
        _items.AddRange(now);
        Version++;
    }

    private Renumbering.Unsure ScanOfChosen()
    {
        var unsure = new Renumbering.Unsure(_over.Encoding, _over.Database.Is2003);
        foreach (var item in _items.Where(Doing))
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
        if (!Taken(section.Key, id) || DeltaFolder.Record(section, _over.Database, id) != null ||
            _items.Exists(i => i.Change.Part == section.Key && i.Change.Id == id) || Uses(section.Key, id) is var place && place == Place.Shared) return null;
        var change = new DeltaChange("", section.Key, id, DeltaKind.Added, "", DeltaFolder.UsedWithoutName, null);
        if (Earlier(change, exact: false, out var earlier))
        {
            if (earlier is not { Action: DeltaAction.Update }) return null;
            earlier.To = earlier.Match;
            _settled.Add(earlier);
            return null;
        }
        return place == Place.Overwritten
            ? new DeltaItem(change, DeltaAction.Renumber, [DeltaAction.Renumber, DeltaAction.Keep], $"This game uses it for something of its own, and {Theirs} uses it without a name.")
                { Unnamed = true }
            : new DeltaItem(change, DeltaAction.Keep, [DeltaAction.Keep, DeltaAction.Renumber], $"This game and {Theirs} both use it without a name, and it can't be told whether they mean the same thing.")
                { Unnamed = true };
    }
}
