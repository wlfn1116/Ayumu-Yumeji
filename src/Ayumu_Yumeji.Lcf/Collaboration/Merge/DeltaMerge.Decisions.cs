namespace Ayumu_Yumeji.Lcf;

public sealed partial class DeltaMerge
{
    private MergeContext? _context;
    private UndoList<MergeStep> _steps = new();

    private DeltaItem? Decide(DeltaChange change, bool exact)
    {
        if (Namesake(change) is { } namesake) return namesake;
        if (Earlier(change, exact, out var earlier)) return earlier;
        return _lost.TryGetValue(Key(change), out var lost) ? AskAgain(change, lost.Was, lost.Trace, exact) : StillSame(change) ?? Afresh(change, exact);
    }

    private DeltaItem? Afresh(DeltaChange change, bool exact)
    {
        bool apart = Apart(change, change.Id), held = IsHeld(change);
        if (change.Detail == DeltaFolder.UsedWithoutName)
            return DeltaFolder.Bytes(_game, change, change.Id) == null && Free(change) ? null : UsedBefore(change, sure: false) == true ? SameOrNot(change) : Conflict(change, sure: true);
        byte[]? here = DeltaFolder.Bytes(_game, change, change.Id), there = DeltaFolder.Bytes(_over, change, change.Id);
        if (!held && here != null && there != null && SameContents(change, here, there) && !(exact && AnotherBlank(change, change.Id))) return null;
        string? hash = here == null ? null : DeltaFolder.Hash(here);
        if (exact)
            switch (change.Kind)
            {
                case DeltaKind.Added:
                    if (there == null && change.Section != null) return null;
                    if ((here == null || LeftOver(change)) && (Free(change) || change.Detail == DeltaFolder.Named)) return Auto(change, DeltaAction.Take);
                    if (change.Detail == DeltaFolder.Named)
                        return new DeltaItem(change, DeltaAction.Keep, [DeltaAction.Keep, DeltaAction.Take], "This game gave the same one another name.");
                    var placed = _lost.TryGetValue(Key(change), out var lost) ? lost.Was : _before.GetValueOrDefault(Key(change));
                    bool named = !apart && !held && (placed == null || placed.To == change.Id) && SharesName(_over, _game, change);
                    return StillAt(change) is > 0 and int at ? Again(change, at) : named ? Again(change, change.Id) : Conflict(change, sure: true);
                case DeltaKind.Changed:
                    if (apart && hash == change.Base && !Unedited(change, change.Id, exact)) return Conflict(change, sure: true);
                    if (hash == change.Base || here == null && IsBlankOriginal(change) || StartsUnmoved(change)) return Retold(change) is { } told ? Auto(told, DeltaAction.Take) : null;
                    if (here == null) return DeletedHere(change, "changes");
                    if (apart) return new DeltaItem(change, DeltaAction.Keep, [DeltaAction.Keep, DeltaAction.Renumber], Both);
                    return change.Mergeable ? Combined(change, null, DeltaAction.Take, Both) : new DeltaItem(change, DeltaAction.Keep, [DeltaAction.Keep, DeltaAction.Take], Both);
                default:
                    if (here == null || change.Content != null && _game.Tree.Maps[change.Id].IsArea || RemovedBefore(change)) return null;
                    if (change.Section != null && change.Mergeable && LcfIO.ReadStruct(here) is var record && _originals.Record(change, record) is { } original &&
                        SameContents(change, here, LcfIO.StructBytes(original))) return Auto(change, DeltaAction.Remove);
                    if (hash == change.Base && Unedited(change, change.Id, exact)) return Auto(change, DeltaAction.Remove);
                    return new DeltaItem(change, DeltaAction.Keep, [DeltaAction.Keep, DeltaAction.Remove], Removes(edited: hash != change.Base || change.Content != null));
            }
        if (there == null) return null;
        var was = _unmarked ? _before.GetValueOrDefault(Key(change)) : null;
        if (was != null && was.Untouched(hash) && was.From == DeltaFolder.Hash(there)) return null;
        bool edited = was != null && !was.Untouched(hash), keeps = _older || _copy || edited;
        if (here == null && change.Part is DeltaChange.MapPart or DeltaChange.TreePart && _game.MapFiles.TryGetValue(change.Id, out string? below) && _game.IsBaseFile(below)) return DeletedHere(change, "still has");
        if (here == null && Free(change))
            return !_copy ? Auto(change, DeltaAction.Take)
                : new DeltaItem(change, DeltaAction.Keep, [DeltaAction.Keep, DeltaAction.Take], "This game doesn't have it. It was either added in the copy or deleted here.")
                    { Adds = true };
        if (here != null && !apart && !held && ((change.Part == DeltaChange.TreePart && Group(change) == null) ||
                             (Name(_game, change, change.Id) == Name(_over, change, change.Id) && (Meaningful(change, Name(_over, change, change.Id)) != null || Group(change) == null)) ||
                             (change.Part == DeltaChange.MapPart && Alike(change, change.Id))))
        {
            DeltaAction[] options = [.. keeps ? [DeltaAction.Keep, DeltaAction.Take] : (DeltaAction[])[DeltaAction.Take, DeltaAction.Keep], .. Merges(change, change.Id)];
            return new DeltaItem(change, options[0], options, edited ? Edited : "This game has another version of it, and without the base game it can't be told which one is newer.")
                { Compares = change.Mergeable };
        }
        var item = StillAt(change) is > 0 and int still ? Again(change, still) : Conflict(change, sure: held);
        if (keeps) item.Action = DeltaAction.Keep;
        return item;
    }

    private DeltaItem Again(DeltaChange change, int at)
    {
        var was = _unmarked && _before.TryGetValue(Key(change), out var before) && before.To == at ? before : null;
        string name = Name(_game, change, at);
        bool edited = was != null && (!was.Untouched(HashOf(_game, change, at)) || change.Part == DeltaChange.MapPart && name != Name(_over, change, change.Id) && !HasItsEntry(was));
        var theirs = at == change.Id ? DeltaAction.Take : DeltaAction.Update;
        DeltaAction[] anew = Group(change) != null ? [DeltaAction.Renumber] : [], options = edited ? [DeltaAction.Keep, .. anew, theirs] : [theirs, .. anew, DeltaAction.Keep];
        return new DeltaItem(change, options[0], [.. options, .. Merges(change, at)],
                             edited ? Edited : $"This game already has {(name.Length > 0 ? name : "it")} {(at == change.Id ? "under this number" : $"as {at:0000}")}, maybe from an earlier version of {Theirs}.")
            { Match = was != null ? at : 0, Known = was != null, Compares = change.Mergeable };
    }

    private DeltaItem DeletedHere(DeltaChange change, string there) =>
        new(change, DeltaAction.Keep, [DeltaAction.Keep, Apart(change, change.Id) ? DeltaAction.Renumber : DeltaAction.Take], $"It was deleted here, but {Theirs} {there} it.");

    private bool Apart(DeltaChange change, int here) => change.Part is DeltaChange.MapPart or DeltaChange.TreePart && OtherKind(here, change.Id);

    private DeltaItem? Namesake(DeltaChange change)
    {
        if (change.Part != DeltaChange.FilePart || _game.FileOf(change.File) != null || InUse(_game, change.File) is not { } used || _game.IsRtpFile(used) || _game.IsBaseFile(used) ||
            !string.Equals(InUse(_over, change.File), _over.FileOf(change.File), StringComparison.OrdinalIgnoreCase)) return null;
        _found.TryAdd(used, FileStamp.Of(used));
        return new DeltaItem(change, DeltaAction.Keep, [DeltaAction.Keep, DeltaAction.Take], $"This game has {Path.GetFileName(used)}, and only one of the two is used.") { Replaces = used };
    }

    private static string? InUse(Game game, string file) =>
        file.Split('\\') is [var at, var name] && Resources.Folders2003.FirstOrDefault(folder => folder.Name.Equals(at, StringComparison.OrdinalIgnoreCase)) is { } folder &&
        Resources.Counts(folder.Kind, name) ? game.FilePath(folder.Name, OnDisk.NameOf(name)) : null;

    private void DropBareEntries(List<DeltaChange> found, Func<DeltaChange, bool> exact)
    {
        var bare = found.FindAll(change => change is { Part: DeltaChange.TreePart, Kind: not DeltaKind.Removed } && !(exact(change) && change.Kind == DeltaKind.Added) &&
                                           _over.Tree.Maps.TryGetValue(change.Id, out var node) && node.IsMap && DeltaFolder.MapBytes(_over, change.Id) == null &&
                                           (_before.GetValueOrDefault(Key(change))?.To ?? change.Id) is var here && (MapNode(here) == null || OtherKind(here, change.Id)));
        if (bare.Count == 0) return;
        found.RemoveAll(bare.Contains);
        bool one = bare.Count == 1;
        _notes.Add($"{Words.Listed(bare.Select(change => (change with { Part = DeltaChange.MapPart }).What), 3)} {(one ? "isn't" : "aren't")} in this game, and {Theirs} has no " +
                   $"{(one ? "file for it, so it was" : "files for them, so they were")} left out.");
    }

    private bool AnotherBlank(DeltaChange change, int here) =>
        change is { Part: DeltaChange.MapPart, Kind: DeltaKind.Added } && Name(_game, change, here) != Name(_over, change, change.Id) && !Alike(change, here);

    private bool Unedited(DeltaChange change, int here, bool exact) =>
        change.Part != DeltaChange.TreePart || DeltaFolder.ContentHash(_game, here) is var map &&
        (map == (exact ? change.Content : null) || _before.GetValueOrDefault(Key(change with { Part = DeltaChange.MapPart })) is { Events: null } was && was.Hash == map);

    private string Removes(bool edited) => $"{Words.Capital(Theirs)} removes it, {(edited ? "but it was changed here." : "and it can't be told whether it was changed here.")}";

    private bool RemovedBefore(DeltaChange change) =>
        _before.GetValueOrDefault(GoneKey(change)) is { Hash: var gone } && gone == change.Base && Name(_game, change, change.Id) != change.Name;

    private bool LeftOver(DeltaChange change) =>
        _unstored && change.Section is { IsTable: true } section && DeltaFolder.Record(_game, section, change.Id) is { } record && RecordFields.IsUnused(section, record);

    private bool IsBlankOriginal(DeltaChange change) =>
        change.Section is { IsTable: true } section && DeltaFolder.Record(_game, section, change.Id) is { } record && DeltaFolder.Hash(LcfIO.StructBytes(record)) == change.Base;

    private bool StartsUnmoved(DeltaChange change) =>
        change.Part == DeltaChange.StartPart && _originals.Starts(change) is { } was && DeltaFolder.Starts(_game.Tree) is var here && Array.TrueForAll(MovedStarts(change), who => here[who] == was[who]);

    private DeltaChange? Retold(DeltaChange change)
    {
        bool telling = change.Part == DeltaChange.MapPart ? change.Detail != DeltaFolder.SavedDifferently : _base != null || change.Original != null;
        if (telling || DeltaFolder.Told(_game, _over, change) is not { } told) return change;
        return told.Length > 0 ? change with { Detail = told } : null;
    }

    private string Both => $"It was changed both here and in {Theirs}.";

    private string Edited => $"It was merged from {Theirs} before and has been changed here since.";

    private string NotHere => $"It was merged from {Theirs} before, but this game doesn't have it now.";

    private string Gone => $"It was merged from {Theirs} before, but this game doesn't have its changes now.";

    private const string AnotherFile = "This game has another file with this name.";

    private DeltaAction[] Merges(DeltaChange change, int here)
    {
        if (change.Part != DeltaChange.MapPart) return change.Mergeable ? [DeltaAction.Merge] : [];
        return MapOf(_game, here) is { } mine && MapOf(_over, change.Id) is { } theirs && (mine.Width, mine.Height, mine.ChipsetId) == (theirs.Width, theirs.Height, theirs.ChipsetId)
            ? [DeltaAction.Merge] : [];
    }

    private bool Alike(DeltaChange map, int to) => MapOf(_game, to) is { } here && MapOf(_over, map.Id) is { } there && Alike(here, there);

    private static bool Alike(Map here, Map there, bool edited = false)
    {
        int shared = here.Events.Values.Count(ev => there.Events.TryGetValue(ev.Id, out var other) && (ev.Same(other) || edited && MapMerge.IsSame(ev, other)));
        if (shared > 0) return shared * 2 >= Math.Min(here.Events.Count, there.Events.Count);
        if ((here.Width, here.Height) != (there.Width, there.Height)) return false;
        return !IsPlain(here) && here.Lower.Zip(there.Lower).Count(pair => pair.First == pair.Second) * 2 >= here.Lower.Length;
    }

    private static bool IsPlain(Map map) => !map.Lower.Distinct().Skip(1).Any();

    private bool Earlier(DeltaChange change, bool exact, out DeltaItem? item)
    {
        item = null;
        if (!_before.TryGetValue(Key(change), out var was) || !IsTrusted(change, was)) return false;
        var act = change.Kind == DeltaKind.Removed ? DeltaAction.Remove : was.To == change.Id ? DeltaAction.Take : DeltaAction.Update;
        if (act == DeltaAction.Update && Group(change) == null && change.Part != DeltaChange.FilePart) return false;
        if (Apart(change, was.To))
        {
            if (HashOf(_game, change, was.To) == was.Hash) return false;
            item = new DeltaItem(change, DeltaAction.Keep, [DeltaAction.Keep, DeltaAction.Renumber], NotHere) { Match = was.To, Known = true };
            return true;
        }
        string? hash = HashOf(_game, change, was.To);
        if (act == DeltaAction.Remove && hash == null) return false;
        bool merges = act != DeltaAction.Remove && change.Mergeable, untouched = (hash ?? "") == was.Hash && was.Events == null;
        bool newer = act != DeltaAction.Remove && hash != null && change.Detail != DeltaFolder.UsedWithoutName;
        if (change.Detail == DeltaFolder.UsedWithoutName || untouched && (act != DeltaAction.Remove || Unedited(change, was.To, exact)))
            item = new DeltaItem(change, act, [act], "") { Match = was.To, Known = true, Newer = newer, Stale = newer, Compares = merges };
        else if (merges && hash != null) item = Combined(change, was, act, was.Untouched(hash) ? $"It was merged from {Theirs} before." : Edited, exact);
        else
            item = new DeltaItem(change, DeltaAction.Keep, [DeltaAction.Keep, act],
                                 hash == null ? NotHere : untouched ? Removes(edited: exact && change.Content != null) : Edited)
                { Match = was.To, Known = true, Newer = newer, Stale = newer };
        return true;
    }

    private bool InPlaceOfMap(DeltaChange change, int to) =>
        change.Part == DeltaChange.TreePart && _over.Tree.Maps.TryGetValue(change.Id, out var node) && node.IsArea && _before.GetValueOrDefault(Key(change with { Part = DeltaChange.MapPart }))?.To == to;

    private bool StillThere(DeltaChange change, Placed was) => change.Detail == DeltaFolder.UsedWithoutName ? UsedBefore(change, sure: was.To == change.Id) ?? was.To != change.Id
        : was.To != change.Id && Meaningful(change, Name(_over, change, change.Id)) is { } name && name == Name(_game, change, was.To);

    private static DeltaItem Auto(DeltaChange change, DeltaAction action) =>
        new(change, action, [action], "") { Compares = change.Compares };

    private DeltaItem Combined(DeltaChange change, Placed? was, DeltaAction act, string why, bool exact = true)
    {
        var merge = Combine(change, was?.To ?? change.Id, was, exact);
        var (options, because) = Offered(merge, act, why);
        return new(change, options[0], options, because) { Match = was?.To ?? 0, Known = was != null, Newer = was != null, Compares = merge != null, Merge = merge, Clash = why };
    }

    private (DeltaAction[] Options, string Why) Offered(ItemMerge? merge, DeltaAction act, string clash) => merge switch
    {
        MapMerge { Another: { } another } => ([DeltaAction.Keep, DeltaAction.Renumber, act, .. merge.Whole == null ? [DeltaAction.Merge] : (DeltaAction[])[]], another),
        not { Whole: null } => ([DeltaAction.Keep, act], merge?.Whole ?? clash),
        MapMerge { Known: true } => ([DeltaAction.Merge, DeltaAction.Keep, act], clash),
        { Known: true } when merge.Changes.All(change => change.Side == MergeSide.Delta && !change.LeftBefore) => ([act], ""),
        { Known: true, Again: false } when !merge.Changes.Any(change => change.Clashes) => ([DeltaAction.Keep, act, DeltaAction.Merge], $"{Both.TrimEnd('.')}, in different places."),
        _ => ([DeltaAction.Keep, act, DeltaAction.Merge], clash),
    };

    private ItemMerge? Combine(DeltaChange change, int here, Placed? was, bool exact) => LcfIO.Readable<ItemMerge>(() =>
        change.Section is { } section ? CombineRecord(section, change, here, was, exact) : CombineMap(change, here, was, exact));

    private MapMerge? CombineMap(DeltaChange change, int here, Placed? was, bool exact)
    {
        if (DeltaFolder.MapBytes(_game, here) is not { } mine || DeltaFolder.MapBytes(_over, change.Id) is not { } made) return null;
        var renumber = Renumbering();
        Map Read(byte[] lcf) => Map.FromBytes(lcf, "", change.Id, _game.Encoding, _game.Database.Is2003);
        byte[]? merged = was == null || _lost.ContainsKey(Key(change)) ? null : _merged?.Map(change.Id, was.Hash);
        var original = merged != null ? MapOriginal.Of(Read(merged)) : exact ? _originals.Map(change, Read(made)) : null;
        if (_unmarked && exact && _before.TryGetValue(Key(change), out var before)) was ??= before with { LeftOut = null };
        return new MapMerge(here, mine, made, lcf => renumber.MapBytes(lcf, here), original, was, merged != null, _renames, _reserved.Value, Context,
                            Name(_game, change, here) == change.Name ? null : Another);

        string? Another(MergePick by) => HasOriginalEntry(change, here, by) ? null
            : $"{(by == MergePick.Here ? "This game" : Words.Capital(Theirs))} may have another map {(by == MergePick.Here && here != change.Id ? $"as {here:0000}" : "under this number")} now: " +
              "the name is different and most of the original map is gone.";
    }

    private bool HasOriginalEntry(DeltaChange map, int here, MergePick by) =>
        _treeChanges.TryGetValue(map.Id, out var change) ? by == MergePick.Here && HashOf(_game, change, here) == change.Base : by == MergePick.Delta && map.Kind == DeltaKind.Changed;

    private MergeContext Context => _context ??= new(Theirs, _game.Encoding, _game.Database.Is2003)
    {
        ManiacLoops = _game.Runtime.ManiacLoops, NameOf = NameOf, Outside = () => _items.Where(Doing).SelectMany(Outside),
    };

    private IEnumerable<(string Who, EventCommand[] Commands)> Outside(DeltaItem item)
    {
        if (item.Change.Part == Commons && _over.Database.CommonEvents.TryGetValue(item.Change.Id, out var common))
            yield return (Told(new(0, common.Id, 0, 0)), Renumbering().Commands(common.Commands, out _));
        if (item.Change.Part != DeltaChange.MapPart) yield break;
        foreach (var (ev, clones) in _cloning.GetOrAdd(item.Change.Id, Cloning))
            yield return (Told(new(item.Change.Id, ev, 0, 0)), Renumbering().Commands(clones, out _));
    }

    private List<(int Event, EventCommand[] Clones)> Cloning(int map) => LcfIO.Readable(() =>
    {
        if (DeltaFolder.MapBytes(_over, map) is not { } lcf || lcf.AsSpan().IndexOf(Ber.Bytes(Cmd.CloneMapEvent)) < 0) return null;
        var events = Map.FromBytes(lcf, "", map, _over.Encoding, _over.Database.Is2003).Events.Values;
        return events.Select(ev => (ev.Id, Clones: ev.Pages.SelectMany(page => page.Commands).Where(FromElsewhere).ToArray())).Where(ev => ev.Clones.Length > 0).ToList();

        bool FromElsewhere(EventCommand c) => c.Code == Cmd.CloneMapEvent && c.Arg(0) == 0 && c.Arg(1) != 0 && c.Arg(1) != map;
    }) ?? [];

    private string NameOf(string table, int id) => _game.NameOf(table, id) is { Length: > 0 } name ? name
        : _items.Concat(_settled).FirstOrDefault(item => item.Change.Section?.Struct == table && Doing(item) && item.To == id) is { } item ? _over.NameOf(table, item.Change.Id) : "";

    private RecordMerge? CombineRecord(DbSection section, DeltaChange change, int here, Placed? was, bool exact)
    {
        if (DeltaFolder.Record(_game, section, here) is not { } mine || DeltaFolder.Record(_over, section, change.Id) is not { } made) return null;
        var there = Renumbered(section, made, mine);
        var merged = was == null || _lost.ContainsKey(Key(change)) ? null : _merged?.Record(section, change.Id, was.Hash);
        var original = merged ?? (exact && change.Kind == DeltaKind.Changed ? _originals.Record(change, mine) : null);
        return new RecordMerge(section, original, mine, there, made, was?.LeftOut, merged != null, Context);
    }

    private ChunkList Renumbered(DbSection section, ChunkList record, ChunkList? here, Renumbering? by = null)
    {
        var renumbered = new ChunkList(record);
        (by ?? Renumbering()).Record(renumbered, LcfSchema.Struct(section.Struct), here);
        return renumbered;
    }

    public ItemMerge? Compare(DeltaItem item)
    {
        item.Stale = false;
        if (!item.Compares) return null;
        int here = item.Match > 0 ? item.Match : item.Change.Id;
        string key = Key(item.Change);
        var merge = Combine(item.Change, here, item.Known ? _before.GetValueOrDefault(key) ?? _lost.GetValueOrDefault(key).Was : null, item.Exact);
        if (merge != null && item.Merge is { } shown) merge.Follow(shown);
        item.Merge = merge;
        bool merged = item.Action == DeltaAction.Merge;
        if (item.Clash is { } clash && Offered(merge, item.Theirs, clash) is var (options, why)) item.Offer(options, why);
        if (!merged || item.Action != DeltaAction.Merge) item.AlignPicks();
        return merge;
    }

    public bool Refresh(DeltaItem item)
    {
        if (!item.Stale) return false;
        item.Stale = false;
        if (item.Since != null || item is { Newer: true, Merge: null }) item.Since = Since(item);
        if (item.Merge != null) Compare(item);
        return true;
    }

    public bool Refresh() => _items.Find(item => item is { Stale: true, Merge: not null }) is { } next && Refresh(next);

    private void Refresh(IEnumerable<DeltaItem> items) => Parallel.ForEach(items.Where(item => item.Stale).ToList(), Workers.Options(), item => Refresh(item));

    public MergeStep? Next(bool again) => _steps.Next(again);

    private Dictionary<string, DeltaItem> Known() =>
        _items.Concat(_entries).Concat(_unnamed.Values.OfType<DeltaItem>()).DistinctBy(item => Key(item.Change)).ToDictionary(item => Key(item.Change));

    public void Decide(MergeStep step, int most, Action choose)
    {
        var before = Known().ToDictionary(item => item.Key, item => (Item: item.Value, item.Value.Held));
        string numbered = _numbered;
        choose();
        var chosen = before.ToDictionary(item => item.Key, item => item.Value.Item.Held);
        Number();
        bool renumbered = _numbered != numbered;
        var changed = new List<(string, ItemChoice, ItemChoice)>();
        foreach (var (key, (item, was)) in before)
            if (renumbered && was.Action == DeltaAction.Merge || !item.Held.Same(was)) changed.Add((key, renumbered ? was : was.Unlike(chosen[key]), chosen[key].Unlike(was)));
        if (changed.Count > 0) _steps.Add(step with { Choices = changed }, most);
    }

    public MergeStep? TakeBack(bool again)
    {
        if (_steps.Next(again) is not { } step) return null;
        var known = Known();
        var choices = step.Choices.Where(made => known.ContainsKey(made.Key)).Select(made => (Item: known[made.Key], To: again ? made.After : made.Before)).ToList();
        Restore();
        _steps.Move(again);
        Number();
        if (!again) Restore();
        return step;

        void Restore()
        {
            Refresh(choices.Where(choice => choice.To.Merge is { Count: > 0 }).Select(choice => choice.Item));
            foreach (var (item, to) in choices) item.Restore(to);
        }
    }

    public bool Follow(DeltaMerge shown)
    {
        _steps = shown._steps;
        var before = shown.Known();
        bool same = true, more = true;
        for (int round = 0; more && round < 4; round++)
        {
            more = false;
            foreach (var (key, item) in Known())
                if (before.TryGetValue(key, out var chosen)) more |= item.Follow(chosen);
            if (more) Number();
        }
        foreach (var item in _items.ToList())
        {
            if (!before.TryGetValue(Key(item.Change), out var chosen) || chosen.Merge is not { } merge) continue;
            same &= Compare(item)?.Follow(merge) == true;
            if (chosen.Action == DeltaAction.Merge && item.Merge is { Whole: null }) item.AlignAction();
        }
        Number();
        Refresh(_items);
        return same && _items.Count == shown._items.Count &&
               _items.Zip(shown._items).All(pair => (pair.First.Change, pair.First.To) == (pair.Second.Change, pair.Second.To) && pair.First.Options.SequenceEqual(pair.Second.Options));
    }

    private DeltaItem Conflict(DeltaChange change, bool sure)
    {
        string here = Name(_game, change, change.Id) is { Length: > 0 } name ? $" ({name})" : "";
        bool Compares(int id) => change.Part == DeltaChange.MapPart ? _game.MapFiles.ContainsKey(id) : change.Mergeable && DeltaFolder.Bytes(_game, change, id) != null;
        if (Group(change) == null)
            return new DeltaItem(change, DeltaAction.Keep, [DeltaAction.Keep, DeltaAction.Take, .. sure || !Compares(change.Id) ? [] : Merges(change, change.Id)],
                                 change.Part == DeltaChange.FilePart ? AnotherFile : $"This game uses the number for something else{here}, and what refers to it can't be followed.")
                { Compares = !sure && Compares(change.Id) };
        DeltaAction[] take = Apart(change, change.Id) ? [] : [DeltaAction.Take];
        if (Match(change) is int at)
            return new DeltaItem(change, DeltaAction.Renumber, [DeltaAction.Renumber, DeltaAction.Update, .. take, DeltaAction.Keep, .. Compares(at) ? Merges(change, at) : []],
                                 $"This game uses the number for something else{here}. It has {Name(_over, change, change.Id)} as {at:0000}, " +
                                 $"which may be the same one from an earlier version of {Theirs}.") { Match = at, Compares = Compares(at) };
        if (sure) return new DeltaItem(change, DeltaAction.Renumber, [DeltaAction.Renumber], "");
        if (here.Length == 0 && change.Part is Switches or Variables or Strings && Uses(change.Part, change.Id) != Place.Overwritten)
            return new DeltaItem(change, DeltaAction.Take, [DeltaAction.Take, DeltaAction.Renumber, DeltaAction.Keep],
                                 $"This game uses it without a name, and it can't be told whether {Theirs} means the same thing.");
        return new DeltaItem(change, DeltaAction.Renumber, [DeltaAction.Renumber, .. take, DeltaAction.Keep, .. Compares(change.Id) ? Merges(change, change.Id) : []],
                             $"This game uses the number for something else{here}. Without the base game it can't be told whether {Theirs} added it or changed it.")
            { Compares = Compares(change.Id) };
    }

    private int? Match(DeltaChange change)
    {
        if (Meaningful(change, Name(_over, change, change.Id)) is not { } name || Group(change) is not { } group) return null;
        var same = (change.Section is { IsTable: true } section
                ? _game.Database.Table(section).Keys.Where(id => _game.Database.Name(section, id) == name)
                : _game.Tree.Maps.Values.Where(node => node.Name == name && node.Type == _over.Tree.Maps[change.Id].Type).Select(node => node.Id))
            .Where(id => id != change.Id).Take(2).ToList();
        return same.Count == 1 && Name(_over, change, same[0]) != name && !_held.Contains((group, same[0])) && !_items.Exists(i => i.Match == same[0] && i.Change.Id != change.Id && Group(i.Change) == group)
            ? same[0] : null;
    }

    internal static bool SharesName(Game one, Game other, DeltaChange change) =>
        Meaningful(change, Name(one, change, change.Id)) is { } name && name == Name(other, change, change.Id);

    private static string? Meaningful(DeltaChange change, string name) =>
        name.Length == 0 || (change.Part is DeltaChange.MapPart or DeltaChange.TreePart && name == $"MAP{change.Id:0000}") ? null : name;
}
