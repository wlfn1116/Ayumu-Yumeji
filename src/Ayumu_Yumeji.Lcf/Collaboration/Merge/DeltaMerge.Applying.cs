namespace Ayumu_Yumeji.Lcf;

public sealed partial class DeltaMerge
{
    private static Map? Load(Game game, int id) =>
        DeltaFolder.MapBytes(game, id) is { } lcf ? Map.FromBytes(lcf, "", id, game.Encoding, game.Database.Is2003) : null;

    private static Map? MapOf(Game game, int id) => LcfIO.Readable(() => Load(game, id));

    private void Settle()
    {
        var renumber = Renumbering();
        var done = _items.Where(item => item.Change.Detail == DeltaFolder.UsedWithoutName
            ? item.Known && item.Action == DeltaAction.Update
            : item.Action is not (DeltaAction.Remove or DeltaAction.Renumber or DeltaAction.Merge) && Incoming(item, renumber) is { } now &&
              DeltaFolder.Bytes(_game, item.Change, item.To) is { } here && SameContents(item.Change, here, now)).ToList();
        done.ForEach(Leave);
    }

    private byte[]? Incoming(DeltaItem item, Renumbering renumber) => LcfIO.Readable(() =>
    {
        var change = item.Change;
        if (change.Section is { IsTable: true } section)
            return DeltaFolder.Record(_over, section, change.Id) is { } record ? DeltaFolder.Record(section, Renumbered(section, record), _game.Database.Is2003) : null;
        if (change.Part == DeltaChange.MapPart && DeltaFolder.MapBytes(_over, change.Id) is { } lcf) return renumber.MapBytes(lcf, item.To);
        if (change.Part == DeltaChange.StartPart) return StartsAfter(change);
        return DeltaFolder.Bytes(_over, change, change.Id);
    });

    private int[] MovedStarts(DeltaChange change)
    {
        string[] now = DeltaFolder.Starts(_over.Tree);
        string[]? was = _originals.Starts(change);
        return [.. Enumerable.Range(0, now.Length).Where(who => was == null || was[who] != now[who])];
    }

    private byte[] StartsAfter(DeltaChange change)
    {
        string[] after = DeltaFolder.Starts(_game.Tree), theirs = DeltaFolder.Starts(_over.Tree);
        foreach (int who in MovedStarts(change)) after[who] = theirs[who];
        return DeltaFolder.Bytes(after);
    }

    private static bool Doing(DeltaItem item) => item.Action is DeltaAction.Take or DeltaAction.Renumber or DeltaAction.Update or DeltaAction.Merge;

    private byte[]? MapNode(int id) => DeltaFolder.Node(_game.Tree, id);

    private bool NodeFollows(DeltaItem item) =>
        item.Action == DeltaAction.Update || item.Change.Part == DeltaChange.TreePart || item.Action == DeltaAction.Take && _moved.Contains(item.Change.Id) ||
        item.Action == DeltaAction.Merge && item.To != item.Change.Id && MapNode(item.To) is { } now &&
        _before.GetValueOrDefault(Key(item.Change))?.Node == DeltaFolder.Hash(now);

    private sealed record Writing(Renumbering Renumber, Dictionary<int, byte[]> Maps, List<(DbSection Section, int To, ChunkList? Record)> Records,
                                  List<DeltaItem> Nodes, List<DeltaItem> Removed, int[] Starts, List<string> Files);

    public void Apply(int keep, bool keepDeleted = false)
    {
        if (_game.ReadOnly) throw new ReadOnlyGameException();
        Number();
        CheckReady();
        var writing = Gather();
        var undo = new Rollback([_game.Tree.File.Path, _game.Database.File.Path, .. writing.Maps.Keys.Concat(writing.Removed.Select(i => i.To)).Select(_game.MapTarget),
                                 .. writing.Files.Select(file => OnDisk.Place(_game.WriteFolder, file))]);
        var before = _items.Where(i => Doing(i) && i.Change.Mergeable).ToDictionary(i => i, i => HashOf(_game, i.Change, i.To));
        var placing = _items.Where(Doing).Concat(_settled).Concat(_agreed).Select(i => (Item: i, Plain: BasePlain(i))).ToList();
        try { Write(writing, keep, keepDeleted); }
        catch
        {
            undo.Undo();
            throw;
        }
        _game.RefreshFiles();
        if (_copy) return;
        foreach (var (item, plain) in placing) Placements[Key(item.Change)] = PlacedNow(item, plain, before.GetValueOrDefault(item));
        foreach (var change in _items.Where(item => item.Action == DeltaAction.Remove).Select(item => item.Change))
        {
            Placements[Key(change)] = null;
            if (change.Part == DeltaChange.TreePart) Placements[Key(change with { Part = DeltaChange.MapPart })] = null;
        }
    }

    private void CheckReady()
    {
        foreach (var item in _items.Where(i => i.Action == DeltaAction.Merge))
            if (Compare(item) is not { Open: 0 }) throw new IOException($"{item.Change.What} still has changes to choose.");
        _game.Database.File.CheckUnchanged();
        _game.Tree.File.CheckUnchanged();
        if (_items.Concat(_settled).Where(i => Doing(i) && i.Change.Part != DeltaChange.FilePart).GroupBy(i => (Group(i.Change) ?? i.Change.Part, i.To))
                  .FirstOrDefault(g => g.Count() > 1) is { } twice)
            throw new IOException($"{string.Join(" and ", twice.Select(i => i.Change.What))} would both be merged as {twice.Key.To:0000}. Choose something else for one of them.");
    }

    private Writing Gather()
    {
        var renumber = Renumbering();
        var maps = new Dictionary<int, byte[]>();
        foreach (var item in _items.Where(i => Doing(i) && i.Change.Part == DeltaChange.MapPart))
            if (item.Action == DeltaAction.Merge) maps[item.To] = item.Merge!.ToBytes();
            else if (DeltaFolder.MapBytes(_over, item.Change.Id) is { } lcf) maps[item.To] = renumber.MapBytes(lcf, item.To);
        var records = new List<(DbSection Section, int To, ChunkList? Record)>();
        foreach (var item in _items.Where(i => Doing(i) || i.Action == DeltaAction.Remove))
            if (item.Change.Section is { } section)
                records.Add((section, item.To, item.Action == DeltaAction.Remove ? null
                    : item is { Action: DeltaAction.Merge, Merge: RecordMerge merge } ? merge.Result()
                    : Renumbered(section, DeltaFolder.Record(_over, section, item.Change.Id) ?? [])));
        return new Writing(renumber, maps, records,
            [.. _items.Where(i => Doing(i) && i.Change.Part is DeltaChange.MapPart or DeltaChange.TreePart && _over.Tree.Maps.ContainsKey(i.Change.Id))],
            [.. _items.Where(i => i.Action == DeltaAction.Remove && i.Change.Part == DeltaChange.TreePart)],
            _items.Find(i => Doing(i) && i.Change.Part == DeltaChange.StartPart) is { } start ? MovedStarts(start.Change) : [],
            [.. _items.Where(i => Doing(i) && i.Change.Part == DeltaChange.FilePart).Select(i => i.Change.File)]);
    }

    private void Write(Writing writing, int keep, bool keepDeleted)
    {
        if (writing.Nodes.Count > 0 || writing.Removed.Count > 0 || writing.Starts.Length > 0)
            _game.ChangeMaps(files =>
            {
                WriteNodes(writing, files);
                RemoveNodes(writing.Removed, files);
                foreach (int who in writing.Starts)
                {
                    var (map, x, y) = _over.Tree.StartOf(who);
                    _game.Tree.SetStartOf(who, writing.Renumber.Get(Maps, map), x, y);
                }
                return 0;
            }, keep, keepDeleted: keepDeleted);
        foreach (var (to, lcf) in writing.Maps) _game.WriteMap(to, lcf, keep);
        if (writing.Records.Count > 0)
        {
            foreach (var (section, to, record) in writing.Records) WriteRecord(section, to, record);
            _game.Database.Save(keep);
        }
        foreach (string file in writing.Files) _game.Put(file, File.ReadAllBytes(OnDisk.Place(_delta, file)), keep);
    }

    private void WriteNodes(Writing writing, Game.MapFileChange files)
    {
        var adding = writing.Nodes.Where(i => !_game.Tree.Maps.ContainsKey(i.To)).DistinctBy(i => i.Change.Id).ToDictionary(i => i.Change.Id);
        foreach (int id in _over.Tree.Order)
        {
            if (!adding.TryGetValue(id, out var item)) continue;
            int parent = writing.Renumber.Get(Maps, _over.Tree.Maps[id].Parent);
            _game.Tree.Put(item.To, _game.Tree.Maps.ContainsKey(parent) ? parent : 0, new ChunkList(_over.Tree.Maps[id].Raw));
            if (writing.Maps.Remove(item.To, out byte[]? lcf)) files.Create(item.To, lcf);
        }
        foreach (var item in writing.Nodes.Where(i => !adding.ContainsKey(i.Change.Id) && NodeFollows(i)))
        {
            var raw = new ChunkList(_over.Tree.Maps[item.Change.Id].Raw);
            if (raw.Int(2) is var parent && parent != 0) raw.SetInt(2, writing.Renumber.Get(Maps, parent));
            if (!DeltaFolder.Node(_game.Tree.Maps[item.To].Raw).AsSpan().SequenceEqual(DeltaFolder.Node(raw))) _game.Tree.Replace(item.To, raw);
        }
    }

    private void RemoveNodes(List<DeltaItem> removed, Game.MapFileChange files)
    {
        foreach (var item in removed.OrderByDescending(item => _game.Tree.Maps.Depth(item.To)))
        {
            if (!_game.Tree.Maps.TryGetValue(item.To, out var node)) continue;
            foreach (int child in node.Children.Where(child => !_game.Tree.Maps[child].IsArea && !removed.Exists(r => r.To == child)).ToList())
            {
                var raw = new ChunkList(_game.Tree.Maps[child].Raw);
                raw.SetInt(2, node.Parent);
                _game.Tree.Replace(child, raw);
            }
            foreach (int gone in _game.Tree.Remove(item.To)) files.Delete(gone);
        }
    }

    private void WriteRecord(DbSection section, int to, ChunkList? record)
    {
        var db = _game.Database;
        if (section.IsTable)
        {
            var table = db.Table(section);
            for (int gap = 1; gap < to; gap++) table.TryAdd(gap, []);
            if (record == null || record.Count > 0) table[to] = record ?? [];
            else table.TryAdd(to, []);
        }
        else
        {
            var single = db.Single(section);
            single.Clear();
            single.AddRange(record!);
        }
        db.Touch(section);
    }

    private Placed PlacedNow(DeltaItem item, string? plain, string? before)
    {
        var placed = new Placed(item.To, HashOf(_game, item.Change, item.To) ?? "", Base: item.Exact ? item.Change.Base ?? "" : null, BasePlain: plain);
        if (item.Change.Mergeable)
            placed = placed with { From = HashOf(_over, item.Change, item.Change.Id), Before = before ?? _before.GetValueOrDefault(Key(item.Change))?.Before };
        return item.Change.Part == DeltaChange.MapPart ? PlacedMap(item, placed)
            : item.Change.Section is { } section && item.Change.Mergeable ? PlacedRecord(item, section, placed) : placed;
    }

    private Placed PlacedMap(DeltaItem item, Placed placed)
    {
        placed = placed with { Node = MapNode(item.To) is { } node ? DeltaFolder.Hash(node) : null };
        if (item is { Action: DeltaAction.Merge, Merge: MapMerge map })
        {
            var (lcf, events, left) = map.Settled();
            _merged?.Keep(item.Change.Id, lcf);
            return placed with { Hash = DeltaFolder.Hash(lcf), Events = events, LeftOut = left, Made = placed.Hash };
        }
        if (DeltaFolder.MapBytes(_game, item.To) is { } whole) _merged?.Keep(item.Change.Id, whole);
        return placed;
    }

    private Placed PlacedRecord(DeltaItem item, DbSection section, Placed placed)
    {
        if (item is { Action: DeltaAction.Merge, Merge: RecordMerge record })
        {
            var (there, left) = record.Settled();
            _merged?.Keep(section, item.Change.Id, there);
            return placed with { Hash = DeltaFolder.Hash(DeltaFolder.Bytes(section, there)), LeftOut = left, Made = placed.Hash };
        }
        if (DeltaFolder.Record(_game, section, item.To) is { } whole) _merged?.Keep(section, item.Change.Id, new ChunkList(whole));
        return placed;
    }

    private sealed class Rollback(IEnumerable<string> paths)
    {
        private readonly List<(string Path, byte[]? Was)> _files = [.. paths.Distinct(StringComparer.OrdinalIgnoreCase).Select(path => (path, File.Exists(path) ? File.ReadAllBytes(path) : null))];

        public void Undo()
        {
            foreach (var (path, was) in _files)
                try
                {
                    if (was == null) File.Delete(path);
                    else SafeWrite.Update(path, was);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    public void KeepMerged() => _merged?.Write();
}
