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
            ? item is { Known: true, Choice: false } && Doing(item)
            : item.Action is not (DeltaAction.Remove or DeltaAction.Renumber or DeltaAction.Merge) && Incoming(item, renumber) is { } now &&
              DeltaFolder.Bytes(_game, item.Change, item.To) is { } here && SameContents(item.Change, here, now) &&
              (!item.Exact || item.Known && !_lost.ContainsKey(Key(item.Change)) || !AnotherBlank(item.Change, item.To))).ToList();
        done.ForEach(Leave);
    }

    private byte[]? Incoming(DeltaItem item, Renumbering renumber) => LcfIO.Readable(() =>
    {
        var change = item.Change;
        if (change.Section is { IsTable: true } section)
            return DeltaFolder.Record(_over, section, change.Id) is { } record ? DeltaFolder.Record(section, Renumbered(section, record, Own(section, item)), _game.Database.Is2003) : null;
        if (change.Part == DeltaChange.MapPart && DeltaFolder.MapBytes(_over, change.Id) is { } lcf) return renumber.MapBytes(lcf, item.To);
        return change.Part is DeltaChange.StartPart or DeltaChange.TreePart ? EntryAfter(change, renumber, maybe: true) : DeltaFolder.Bytes(_over, change, change.Id);
    });

    private ChunkList? Own(DbSection section, DeltaItem item) => DeltaFolder.Record(_game, section, item.To);

    private int[] MovedStarts(DeltaChange change)
    {
        string[] now = DeltaFolder.Starts(_over.Tree);
        string[]? was = _originals.Starts(change);
        return [.. Enumerable.Range(0, now.Length).Where(who => was == null || was[who] != now[who])];
    }

    private (int Map, int X, int Y) StartAfter(int who, Renumbering renumber, bool maybe = false)
    {
        var (map, x, y) = _over.Tree.StartOf(who);
        return Stands(map, maybe) || !_over.Tree.Maps.ContainsKey(map) ? (renumber.Get(Maps, map), x, y) : _game.Tree.StartOf(who);
    }

    private byte[]? EntryAfter(DeltaChange change, Renumbering renumber, bool maybe)
    {
        if (change.Part == DeltaChange.TreePart) return NodeAfter(change.Id, renumber, maybe) is { } node ? DeltaFolder.Node(node) : null;
        string[] after = DeltaFolder.Starts(_game.Tree);
        foreach (int who in MovedStarts(change)) after[who] = StartAfter(who, renumber, maybe).ToString();
        return DeltaFolder.Bytes(after);
    }

    private static bool Doing(DeltaItem item) => item.Action is DeltaAction.Take or DeltaAction.Renumber or DeltaAction.Update or DeltaAction.Merge;

    private byte[]? MapNode(int id) => DeltaFolder.Node(_game.Tree, id);

    private bool Stands(int map, bool maybe = false) =>
        _items.Exists(item => (maybe ? item.Action != DeltaAction.Remove : Doing(item)) && item.Change.Part is DeltaChange.MapPart or DeltaChange.TreePart && item.Change.Id == map) ||
        Renumbering().Get(Maps, map) is var here && _game.Tree.Maps.ContainsKey(here) && !OtherKind(here, map) &&
        !_items.Exists(item => item.Change is { Part: DeltaChange.MapPart, Kind: DeltaKind.Added } && item.Change.Id == map && _game.Tree.Name(map) != _over.Tree.Name(map));

    private ChunkList? NodeAfter(int id, Renumbering renumber, bool maybe = false)
    {
        if (!_over.Tree.Maps.TryGetValue(id, out var node)) return null;
        int parent = _over.Tree.Maps.Upwards(id).Skip(1).FirstOrDefault(map => map.Id != 0 && Stands(map.Id, maybe))?.Id ?? 0;
        if (node.IsArea && parent != node.Parent) return null;
        var raw = new ChunkList(node.Raw);
        if (parent != 0) raw.SetInt(2, renumber.Get(Maps, parent));
        else raw.Drop(2);
        return raw;
    }

    private bool NodeFollows(DeltaItem item) =>
        item.Change.Part == DeltaChange.TreePart || (!item.Known || IsAnother(item.Merge)) && (item.Action == DeltaAction.Update || item.Action == DeltaAction.Take && _moved.Contains(item.Change.Id));

    private static bool IsAnother(ItemMerge? merge) => merge is MapMerge { Another: not null };

    private ChunkList? NodeOf(DeltaItem item, Renumbering renumber, bool maybe = false) =>
        Holds(_over.Tree.File.Name) || _over.Tree.Name(item.Change.Id) == item.Change.Name ? NodeAfter(item.Change.Id, renumber, maybe) : null;

    private ChunkList NewNode(DeltaItem item, int parent = 0)
    {
        var raw = MapTree.Empty("", _game.Encoding, "").Add(0, item.Change.Name.Length > 0 ? item.Change.Name : $"MAP{item.To:0000}").Raw;
        if (parent != 0) raw.SetInt(2, parent);
        return raw;
    }

    private static bool HasEntry(DeltaChange map, int to) => map.Kind == DeltaKind.Added || map.Id != to;

    private DeltaItem? Entry(DeltaItem map)
    {
        int id = map.Change.Id, to = map.Known ? map.Match : id;
        if (!HasEntry(map.Change, to) || !map.Known && _moved.Contains(id) || OtherKind(to, id) || MapNode(to) is not { } node || NodeOf(map, Renumbering(), maybe: true) is not { } raw) return null;
        var change = new DeltaChange(_over.Tree.File.Name, DeltaChange.TreePart, id, DeltaKind.Changed, _over.Tree.Name(id), DeltaFolder.NodeFields(_game, _over, id, to, raw.Int(2)), null);
        string here = DeltaFolder.Hash(node), there = DeltaFolder.Hash(DeltaFolder.Node(raw));
        var was = _before.GetValueOrDefault(Key(change));
        bool lost = was != null && here == was.Before;
        if (here == there || there == (was?.Hash ?? _before.GetValueOrDefault(Key(map.Change))?.Node) && !lost || change.Detail == DeltaFolder.SavedDifferently) return null;
        var act = to == id ? DeltaAction.Take : DeltaAction.Update;
        DeltaAction[] options = here == was?.Hash ? [act] : [DeltaAction.Keep, act];
        string why = options.Length == 1 ? "" : lost ? Gone : was != null ? Both : "This game has another version of it, and it can't be told which one is newer.";
        return new DeltaItem(change, options[0], options, why) { Match = to, Known = true };
    }

    private void FindEntries()
    {
        var maps = _items.FindAll(item => item.Change.Part == DeltaChange.MapPart);
        var renumbered = maps.Where(map => map.Options.Contains(DeltaAction.Renumber)).Select(map => map.Change.Id).ToHashSet();
        var unsure = maps.Where(map => map.Change.Kind == DeltaKind.Added || !_game.Tree.Maps.ContainsKey(map.Change.Id)).Select(map => map.Change.Id).ToHashSet();
        _entries.AddRange(_items.Where(item => item.Change.Part == DeltaChange.StartPart ? MovedStarts(item.Change).Any(who => unsure.Contains(_over.Tree.StartOf(who).Map))
            : item.Change.Part == DeltaChange.TreePart && _over.Tree.Maps.TryGetValue(item.Change.Id, out var node) && (node.IsArea || unsure.Contains(node.Parent) || renumbered.Contains(node.Id))));
        var apart = maps.Concat(_settled).Concat(_agreed).Where(map => map.Change.Part == DeltaChange.MapPart).Select(Entry).OfType<DeltaItem>().ToList();
        _entries.AddRange(apart);
        _items.InsertRange(_items.FindIndex(item => item.Unnamed) is >= 0 and var at ? at : _items.Count, apart);
        for (int place = 0; place < _items.Count && !_items[place].Unnamed; place++) _items[place].Place = place;
    }

    private bool Matters(DeltaItem entry) =>
        !(entry.Change.Part == DeltaChange.TreePart && _items.Exists(item => item.Change.Part == DeltaChange.MapPart && item.Change.Id == entry.Change.Id &&
                                                                             (item.Action == DeltaAction.Renumber || item is { Known: true, Action: DeltaAction.Keep } && item.Options.Contains(DeltaAction.Renumber) ||
                                                                              IsAnother(item.Merge) && item.Action != DeltaAction.Merge))) &&
        EntryAfter(entry.Change, Renumbering(), maybe: false) is { } after &&
        !after.AsSpan().SequenceEqual(DeltaFolder.Bytes(_game, entry.Change, entry.Known ? entry.Match : entry.Change.Id));

    private void Entries()
    {
        for (int above = 0; above <= _entries.Count; above++)
        {
            var listed = _entries.FindAll(Matters);
            if (_items.Where(_entries.Contains).SequenceEqual(listed)) return;
            List<DeltaItem> items = [.. _items.Where(item => !_entries.Contains(item)).Concat(listed).OrderBy(item => item.Place)];
            _items.Clear();
            _items.AddRange(items);
            Version++;
        }
    }

    private sealed record Writing(Renumbering Renumber, Dictionary<int, byte[]> Maps, List<(DbSection Section, int To, ChunkList? Record)> Records,
                                  List<DeltaItem> Nodes, List<DeltaItem> Swapped, List<DeltaItem> Removed, int[] Starts, List<(string From, string To)> Files, List<string> Replaced);

    public void Apply(int keep, bool keepDeleted = false, string? history = null, Action? remember = null)
    {
        if (_game.ReadOnly) throw new ReadOnlyGameException();
        Number();
        CheckReady();
        var used = ScanOf(_items.Where(Doing));
        var writing = Gather(used);
        string[] changed = [_game.Tree.File.Path, _game.Database.File.Path, .. writing.Maps.Keys.Concat(writing.Swapped.Concat(writing.Removed).Select(i => i.To)).Select(_game.MapTarget),
                            .. writing.Files.Select(file => _game.FileTarget(file.To)), .. writing.Replaced];
        var same = _settled.Concat(_agreed).Where(i => i.Change.Detail != DeltaFolder.UsedWithoutName || used.Uses(i.Change.Part, i.Change.Id));
        List<(DeltaItem Item, Placed Placed)> placing = _copy ? [] : [.. _items.Where(Doing).Select(i => (i, PlacedBy(i, writing, writes: true))),
                                                                      .. same.Select(i => (i, PlacedBy(i, writing, writes: false)))];
        var refused = _copy ? [] : _items.Where(i => i.Refused).ToDictionary(i => KeptKey(i.Change), Refusal);
        using var rollback = new MergeRollback(_game.WriteFolder, history, changed);
        try
        {
            Write(writing, keep > 0 ? keep + 1 : 0, keepDeleted, rollback);
            _game.RefreshFiles();
            if (!_copy) MarkPlacements(placing, refused, writing.Renumber);
            remember?.Invoke();
        }
        catch (Exception ex)
        {
            if (rollback.Undo((ex as FileChangedException)?.FilePath) is { Count: > 0 } left)
                throw new HalfMergedException($"{FileNotSavedException.Reason(ex).TrimEnd('.')}. {Words.Listed(left, 3)} could not be put back and {(left.Count == 1 ? "stays" : "stay")} merged.", ex);
            rollback.Done();
            throw;
        }
        rollback.Done();
        if (keep > 0 && _game.Delta == null) SafeWrite.TryMove(() => SafeWrite.DeleteOldest(changed, keep, _game.WriteFolder));
    }

    private void MarkPlacements(List<(DeltaItem Item, Placed Placed)> placing, Dictionary<string, Placed?> refused, Renumbering renumber)
    {
        foreach (string taken in _items.Where(i => i.Action != DeltaAction.Keep).Select(i => KeptKey(i.Change)).Where(_before.ContainsKey)) Placements[taken] = null;
        foreach (var (key, kept) in refused) Placements[key] = kept;
        foreach (var (item, placed) in placing) Placements[Key(item.Change)] = PlacedNow(item, placed);
        foreach (var (item, _) in placing.Where(placed => placed.Item.Change.Part == DeltaChange.MapPart)) PlaceEntry(item, renumber);
        foreach (var (item, _) in placing.Where(placed => InPlaceOfMap(placed.Item.Change, placed.Item.To))) Placements[Key(item.Change with { Part = DeltaChange.MapPart })] = null;
        foreach (var change in _items.Where(item => item.Action == DeltaAction.Remove).Select(item => item.Change))
        {
            Placements[Key(change)] = null;
            if (change.Base != null) Placements[GoneKey(change)] = new Placed(change.Id, change.Base);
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
                  .Select(g => g.DistinctBy(i => i.Change.Id).ToList()).FirstOrDefault(g => g.Count > 1) is { } twice)
            throw new IOException($"{string.Join(" and ", twice.Select(i => i.Change.What))} would both be merged as {twice[0].To:0000}. Choose something else for one of them.");
    }

    private Writing Gather(Renumbering.Unsure used)
    {
        var renumber = Renumbering();
        var maps = new Dictionary<int, byte[]>();
        foreach (var item in _items.Where(i => Doing(i) && (i.Change.Part == DeltaChange.MapPart || i.Change.Part == DeltaChange.TreePart && !_game.Tree.Maps.ContainsKey(i.To))))
            if (item is { Action: DeltaAction.Merge, Merge: MapMerge merge }) maps[item.To] = merge.ToBytes();
            else if (DeltaFolder.MapBytes(_over, item.Change.Id) is { } lcf) maps[item.To] = renumber.MapBytes(lcf, item.To);
        var nodes = _items.FindAll(i => Doing(i) && i.Change.Part is DeltaChange.MapPart or DeltaChange.TreePart && (_over.Tree.Maps.ContainsKey(i.Change.Id) || !Holds(_over.Tree.File.Name)));
        var records = new List<(DbSection Section, int To, ChunkList? Record)>();
        foreach (var item in _items.Where(i => Doing(i) || i.Action == DeltaAction.Remove).OrderBy(Doing))
            if (item.Change.Section is { } section)
                records.Add((section, item.To, item.Action == DeltaAction.Remove ? null
                    : item is { Action: DeltaAction.Merge, Merge: RecordMerge merge } ? merge.Result()
                    : Renumbered(section, DeltaFolder.Record(_over, section, item.Change.Id) ?? [], Own(section, item))));
        foreach (var item in _settled.Where(i => i.Change.Detail == DeltaFolder.UsedWithoutName && used.Uses(i.Change.Part, i.Change.Id)))
            if (item.Change.Section is { } section && !_game.Database.Table(section).ContainsKey(item.To)) records.Add((section, item.To, []));
        List<(string From, string To)> files = [.. _items.Where(i => Doing(i) && i.Change.Part == DeltaChange.FilePart).Select(i => (i.Change.File, DeltaFolder.FileFor(i.Change.File, i.To)))];
        return new Writing(renumber, maps, records, nodes, nodes.FindAll(node => OtherKind(node.To, node.Change.Id)),
            _items.FindAll(i => i.Action == DeltaAction.Remove && i.Change.Part == DeltaChange.TreePart && !nodes.Exists(node => node.To == i.To)),
            _items.Find(i => Doing(i) && i.Change.Part == DeltaChange.StartPart) is { } start ? MovedStarts(start.Change) : [],
            files, [.. _items.Where(Doing).Select(i => i.Replaces).OfType<string>().Except(files.Select(file => _game.FileTarget(file.To)), StringComparer.FromComparison(OnDisk.PathCase))]);
    }

    private void Write(Writing writing, int keep, bool keepDeleted, MergeRollback rollback)
    {
        if (writing.Nodes.Count > 0 || writing.Removed.Count > 0 || writing.Starts.Length > 0)
            _game.ChangeMaps(files =>
            {
                RemoveNodes(writing.Swapped, files, rollback);
                WriteNodes(writing, files, rollback);
                RemoveNodes(writing.Removed, files, rollback);
                foreach (int who in writing.Starts)
                {
                    var (map, x, y) = StartAfter(who, writing.Renumber);
                    _game.Tree.SetStartOf(who, map, x, y);
                }
                rollback.Step();
                return 0;
            }, keep, keepDeleted: keepDeleted);
        foreach (var (to, lcf) in writing.Maps)
        {
            Step(rollback, _game.MapTarget(to));
            _game.WriteMap(to, lcf, keep);
        }
        if (writing.Records.Count > 0)
        {
            foreach (var (section, to, record) in writing.Records) WriteRecord(section, to, record);
            rollback.Step();
            _game.Database.Save(keep);
        }
        foreach (var (from, to) in writing.Files)
        {
            Step(rollback, _game.FileTarget(to));
            _game.Put(to, File.ReadAllBytes(OnDisk.Place(_delta, from)), keep);
        }
        foreach (string path in writing.Replaced)
        {
            Step(rollback, path);
            SafeWrite.Delete(path, _game.Delta == null ? keep : 0, _game.WriteFolder);
        }
    }

    private void Step(MergeRollback rollback, string path)
    {
        rollback.Step();
        if (_found.TryGetValue(path, out var was)) FileChangedException.ThrowIfChanged(path, was, FileStamp.Of(path));
    }

    private void WriteNodes(Writing writing, Game.MapFileChange files, MergeRollback rollback)
    {
        var adding = writing.Nodes.Where(i => !_game.Tree.Maps.ContainsKey(i.To)).DistinctBy(i => i.Change.Id).ToDictionary(i => i.Change.Id);
        foreach (int id in _over.Tree.Order.Union(adding.Keys))
        {
            if (!adding.TryGetValue(id, out var item)) continue;
            var raw = NodeOf(item, writing.Renumber) ?? NewNode(item);
            _game.Tree.Put(item.To, _game.Tree.Maps.ContainsKey(raw.Int(2)) ? raw.Int(2) : 0, raw);
            if (_game.FileOf(_game.FileNameOf(item.To)) != null || !writing.Maps.Remove(item.To, out byte[]? lcf)) continue;
            rollback.Step();
            files.Create(item.To, lcf);
        }
        foreach (var item in writing.Nodes.Where(i => !adding.ContainsKey(i.Change.Id) && NodeFollows(i)).OrderBy(i => _over.Tree.Maps.Depth(i.Change.Id)))
        {
            if ((NodeOf(item, writing.Renumber) ?? (IsAnother(item.Merge) ? NewNode(item, _game.Tree.Maps[item.To].Parent) : null)) is not { } raw) continue;
            if (!DeltaFolder.Node(_game.Tree.Maps[item.To].Raw).AsSpan().SequenceEqual(DeltaFolder.Node(raw))) _game.Tree.Replace(item.To, raw);
        }
    }

    private void RemoveNodes(List<DeltaItem> removed, Game.MapFileChange files, MergeRollback rollback)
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
            foreach (int gone in _game.Tree.Remove(item.To))
            {
                Step(rollback, _game.MapTarget(gone));
                files.Delete(gone);
            }
        }
    }

    private void WriteRecord(DbSection section, int to, ChunkList? record)
    {
        var db = _game.Database;
        if (section.IsTable)
        {
            var table = db.Table(section);
            if (record == null) table.Remove(to);
            else if (record.Count > 0) table[to] = record;
            for (int id = FileLimits.Highest([to], FileLimits.MostNames); id > 0; id--)
                if (!table.ContainsKey(id)) table[id] = BlankRecord.Of(section, db.Is2003, id);
        }
        else
        {
            var single = db.Single(section);
            single.Clear();
            single.AddRange(record!);
        }
        db.Touch(section);
    }

    private Placed PlacedBy(DeltaItem item, Writing writing, bool writes)
    {
        var change = item.Change;
        var placed = new Placed(item.To, change.Part == DeltaChange.FilePart ? HashOf(_over, change, change.Id) ?? "" : "", Base: item.Exact ? change.Base ?? "" : null, BasePlain: BasePlain(item),
                                Before: writes ? HashOf(_game, change, item.To) ?? "" : null);
        if (change.Mergeable) placed = placed with { From = HashOf(_over, change, change.Id), Before = placed.Before ?? _before.GetValueOrDefault(Key(change))?.Before };
        return change.Part == DeltaChange.MapPart ? PlacedMap(item, placed, writing.Maps.GetValueOrDefault(item.To) ?? DeltaFolder.MapBytes(_game, item.To)) : placed;
    }

    private Placed PlacedNow(DeltaItem item, Placed placed)
    {
        if (item.Change.Part == DeltaChange.FilePart) return placed;
        if (item.Change.Part == DeltaChange.MapPart) return placed with { Node = MapNode(item.To) is { } node ? DeltaFolder.Hash(node) : null };
        placed = placed with { Hash = HashOf(_game, item.Change, item.To) ?? "" };
        return item.Change.Section is { } section && item.Change.Mergeable ? PlacedRecord(item, section, placed) : placed;
    }

    private void PlaceEntry(DeltaItem map, Renumbering renumber)
    {
        string key = Key(map.Change with { Part = DeltaChange.TreePart });
        if (HasEntry(map.Change, map.To) && MapNode(map.To) is { } node && NodeAfter(map.Change.Id, renumber) is { } raw && node.AsSpan().SequenceEqual(DeltaFolder.Node(raw)))
            Placements.TryAdd(key, new Placed(map.To, DeltaFolder.Hash(node), Before: _before.GetValueOrDefault(key)?.Before));
    }

    private Placed PlacedMap(DeltaItem item, Placed placed, byte[]? made)
    {
        string hash = made != null ? DeltaFolder.Hash(made) : "";
        if (item is { Action: DeltaAction.Merge, Merge: MapMerge map })
        {
            var (lcf, events, left) = map.Settled();
            _merged?.Keep(item.Change.Id, lcf);
            return placed with { Hash = DeltaFolder.Hash(lcf), Events = events, LeftOut = left, Made = hash };
        }
        if (made != null) _merged?.Keep(item.Change.Id, made);
        return placed with { Hash = hash };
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

    public void KeepMerged() => _merged?.Write();
}
