using System.Collections.Concurrent;
using System.Text;

namespace Ayumu_Yumeji.Lcf;

public sealed partial class DeltaMerge
{
    public IReadOnlyList<DeltaItem> Items => _items;
    public IReadOnlyList<string> Notes => [.. _notes, .. _rangeNotes ??= [.. RangeNotes()], .. _items.Count > 0 && _standing.Length > 0 ? new[] { _standing } : []];
    public int Same { get; private set; }
    public string Identity { get; }
    public string MadeFrom { get; }
    public Game Delta => _over;
    public Game? Base => _base;
    public string Theirs => _copy ? OtherCopy : Words.TheDelta;
    public int Version { get; private set; }
    internal const string OtherCopy = "the other copy";
    public Dictionary<string, Placed?> Placements { get; } = [];

    private readonly Game _game, _over;
    private readonly Game? _base;
    private readonly string _delta;
    private readonly MergedVersions? _merged;
    private readonly bool _renames;
    private readonly Originals _originals;
    private readonly List<DeltaItem> _items = [], _settled = [], _agreed = [], _entries = [];
    private readonly HashSet<int> _moved = [], _freed = [];
    private Dictionary<int, DeltaChange> _treeChanges = [];
    private readonly List<string> _notes = [];
    private readonly Dictionary<string, HashSet<int>> _used = [];
    private readonly Dictionary<string, Placed> _before;
    private readonly GameIndex? _index;
    private readonly Lazy<IReadOnlySet<int>> _reserved;
    private readonly Lazy<ILookup<int, RecordUse>> _turned;
    private readonly Lazy<(bool Same, bool Alike, Renumbering.Unsure? Uses)[]> _merging;
    private readonly ConcurrentDictionary<(Game Game, string Part, int Id), Renumbering.Unsure?> _scanned = [];
    private readonly Dictionary<DeltaItem, Renumbering.Unsure> _scans = [];
    private readonly Dictionary<(string Part, int Id), DeltaItem?> _unnamed = [];
    private readonly ConcurrentDictionary<int, List<(int Event, EventCommand[] Clones)>> _cloning = [];
    private readonly Dictionary<DeltaItem, (IReadOnlyList<DeltaAction> Options, string Why)> _translations = [];
    private Dictionary<string, FileStamp> _found = [];
    private Renumbering.Unsure? _uses;
    private List<(DeltaItem Item, DeltaAction Sure)> _sure = [];
    private bool _older, _copy, _unmarked, _unstored, _guessing;
    private string _numbered = "", _standing = "";

    private const string Switches = "switches", Variables = "variables", Strings = "strings", ItemsGroup = "items", ActorsGroup = "actors", Commons = "common", Maps = "map";
    private readonly string _author;
    private readonly List<DeltaChange> _writes = [];
    private IReadOnlyList<NumberRange> _ranges = [];
    private NumberRange? _range;
    private List<NumberRange> _others = [];
    private List<string>? _rangeNotes;
    private readonly HashSet<(string Group, int Id)> _given = [];

    private DeltaMerge(Game game, Game? under, Game over, string delta, string identity, DeltaMetadata? meta, GameIndex? index, IReadOnlyDictionary<string, Placed>? before,
                       string? merged, bool renames)
    {
        (_game, _base, _over, _delta, Identity, MadeFrom, _before, _index) = (game, under, over, delta, identity, meta?.Game ?? "", new(before ?? new Dictionary<string, Placed>()), index);
        (_merged, _renames) = (merged == null ? null : new MergedVersions(Path.Combine(merged, DeltaFolder.Hash(Encoding.UTF8.GetBytes(identity)))), renames);
        _author = meta?.Collaborator ?? "";
        _reserved = new(() => new[] { game, over }.SelectMany(of => of.Database.CommonEvents.Values)
                                                  .SelectMany(common => EventNumbers.Of(common.Commands, 0, game.Database.Is2003)).ToHashSet());
        _turned = new(() => RecordUses.Switches(game.Database).ToLookup(use => use.Switch, use => use.By));
        _originals = new Originals(game, under, over, meta?.Originals);
        _merging = new(MergedBefore);
        if (index == null) return;
        _used[Switches] = UsedNumbers.Of(index, game.Database, switches: true);
        _used[Variables] = UsedNumbers.Of(index, game.Database, switches: false);
    }

    public static DeltaMerge Plan(Game game, string delta, string? baseFolder = null, GameIndex? index = null,
                                  IReadOnlyDictionary<string, Dictionary<string, Placed>>? history = null, IReadOnlyList<NumberRange>? ranges = null,
                                  string? merged = null, bool renames = false, DeltaFiles? files = null, int codePage = 0)
    {
        files ??= DeltaFiles.Read(game, delta, baseFolder);
        var under = baseFolder == null ? game : Game.OpenCopy(baseFolder, GameSnapshot.Take(game), codePage);
        var over = Over(under.CodePage);
        var meta = DeltaFolder.Read(delta);
        bool copy = meta == null && IsWhole(over, files);
        if (baseFolder != null) under.Reencode(game.Encoding);
        else if (copy && Game.OpenCopy(delta, GameSnapshot.Take(game), codePage).CodePage is var page && page != game.CodePage) over = Over(page);
        string identity = meta?.Id ?? Path.GetFileName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(delta)));
        var before = copy ? null : history?.GetValueOrDefault(identity);
        var merge = new DeltaMerge(game, baseFolder == null ? null : under, over, delta, identity, meta, index, before, meta == null ? null : merged, renames)
        {
            _copy = copy, _unmarked = meta == null, _unstored = baseFolder == null && meta?.Changes.Exists(change => change is { HoldsOriginal: true, Original: null }) == true,
            _found = game.MapFiles.Keys.Select(game.MapTarget).Union(files.All.Select(game.FileTarget)).ToDictionary(path => path, FileStamp.Of),
        };
        var found = DeltaFolder.Compare(under, over, files, uses: baseFolder != null);
        DeltaFolder.DropEntriesOfNewMaps(under, found);
        if (found.Exists(change => change.Section != null)) game.Database.RequireWhole();
        if (over.Converted) found.RemoveAll(change => DeltaFolder.Is(change.File, "RPG_RT.ini"));
        var described = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (baseFolder == null && meta != null)
        {
            foreach (var file in meta.Files)
                if (files.All.Contains(file.Path) && DeltaFolder.FileHash(OnDisk.Place(delta, file.Path)) == file.Hash) described.Add(file.Path);
            bool whole = described.Count == meta.Files.Count && files.All.Count == meta.Files.Count;
            found.RemoveAll(c => described.Contains(c.File));
            found.AddRange(meta.Changes.Where(c => c.File.Length == 0 ? whole : described.Contains(c.File)));
            if (!whole) merge._notes.Add($"The {Words.Delta}'s {DeltaFolder.MetadataFile} doesn't match all of its files, so those files were compared with this game.");
            if (meta.Changes.Exists(IsMisread)) merge._notes.Add($"The {Words.Delta} is from a game with another text encoding. Pick that game as the base game, or the {Words.Delta}'s texts come in broken.");
        }
        else if (baseFolder == null && File.Exists(Path.Combine(delta, DeltaFolder.MetadataFile)))
            merge._notes.Add($"The {Words.Delta}'s {DeltaFolder.MetadataFile} can't be read, so all its files were compared with this game.");
        bool IsMisread(DeltaChange change) =>
            change.Kind != DeltaKind.Removed && !Ascii.IsValid(change.Name) && described.Contains(change.Part == DeltaChange.MapPart ? over.Tree.File.Name : change.File) &&
            Name(over, change, change.Id) is { Length: > 0 } read && read != change.Name;
        bool Exact(DeltaChange change) => baseFolder != null || change.File.Length == 0 || described.Contains(change.File);
        var lost = over.Lost.Except(under.Lost).ToList();
        if (lost.Count > 0) merge._notes.Add(Transcode.LostNote(lost, game.Encoding));
        merge.Same = files.Same;
        if (found.Exists(change => !Exact(change))) merge.Older(found.Where(change => !Exact(change)));
        bool rebased = false;
        foreach (var change in found.Where(Exact))
            if (merge._before.GetValueOrDefault(Key(change))?.SameBase(change) == false) rebased = merge._before.Remove(Key(change));
        merge._originals.Find(found.Where(change => Exact(change) && change.Section != null && change.Kind != DeltaKind.Added && change.Mergeable && merge.IsChanged(change)));
        merge.FindLost(found, Exact);
        merge.HoldNumbers(found);
        merge._freed.UnionWith(found.Where(change => Exact(change) && change is { Part: DeltaChange.TreePart, Kind: DeltaKind.Changed } && merge.OtherKind(change.Id, change.Id) &&
                                                     game.Tree.Maps[change.Id].IsArea && HashOf(game, change, change.Id) == change.Base).Select(change => change.Id));
        merge.DropBareEntries(found, Exact);
        merge._treeChanges = found.Where(change => change.Part == DeltaChange.TreePart).ToDictionary(change => change.Id);
        foreach (var change in found)
        {
            bool exact = Exact(change);
            var item = merge.Decide(change, exact);
            if (item != null) merge._items.Add(item);
            else if (exact && (change.Detail == DeltaFolder.UsedWithoutName || change.Kind != DeltaKind.Removed && (change.Mergeable || merge.Group(change) != null) && HashOf(game, change, change.Id) != null))
                merge._agreed.Add(item = Auto(change, DeltaAction.Take));
            item?.Exact = exact;
        }
        if (meta != null) merge._items.AddRange(merge.TakenBack([.. found.Select(Key)], rebased));
        foreach (var item in merge._items.Where(i => i.Change.Part == DeltaChange.MapPart))
            if (item.Action is DeltaAction.Renumber or DeltaAction.Update || item.Options is [DeltaAction.Keep, DeltaAction.Renumber, ..] || item.Match > 0 && item.Match != item.Change.Id ||
                merge.OtherKind(item.Change.Id, item.Change.Id))
                merge._moved.Add(item.Change.Id);
        merge._items.RemoveAll(i => i.Change.Part == DeltaChange.TreePart && merge._moved.Contains(i.Change.Id) &&
                                    !merge._items.Exists(map => map.Change.Part == DeltaChange.MapPart && map.Change.Id == i.Change.Id && IsAnother(map.Merge)));
        foreach (var item in merge._items.Where(i => DeltaFolder.TranslatedMap(i.Change) > 0)) merge._translations[item] = (item.Options, item.Why);
        merge._writes.AddRange(found.Where(change => change.Part is Switches or Variables));
        merge.Read(ranges ?? []);
        merge.Scan(guessing: found.Exists(change => !Exact(change)));
        merge.Question();
        merge.KeepAgain();
        merge.Assign();
        merge.Reopen();
        merge.Settle();
        merge.FindEntries();
        merge.KeepAgain();
        merge.FindRemovals(found.Find(change => change.Part == DeltaChange.StartPart));
        merge.Number();
        merge.Refresh(merge._items);
        merge.Judge();
        merge._items.ForEach(item => item.AlignPicks());
        Parallel.ForEach(merge._items, Workers.Options(), item => _ = item.Warnings);
        return merge;

        Game Over(int page)
        {
            var read = Game.Open(under.Folder, page, readOnly: true, [.. under.Deltas, delta]);
            read.Reencode(game.Encoding);
            return read;
        }
    }

    private void KeepAgain()
    {
        foreach (var item in Known().Values.Where(item => !item.KeptBefore && _before.TryGetValue(KeptKey(item.Change), out var kept) && kept == Refusal(item)))
        {
            item.KeepAgain();
            if (_translations.ContainsKey(item)) _translations[item] = (item.Options, item.Why);
        }
    }

    private void Judge()
    {
        foreach (var item in _items.Where(i => i.Merge is { Known: true, Whole: null, News: false }).ToList())
        {
            item.Clash = null;
            if (item.Merge!.LeftBefore > 0)
                (item.Action, item.Options, item.Why) = (DeltaAction.Keep, [DeltaAction.Keep, DeltaAction.Merge], "You left these changes out when you merged it before.");
            else
            {
                item.Action = DeltaAction.Merge;
                Leave(item);
            }
        }
    }

    private void Reopen()
    {
        if (!_items.Exists(Moved)) return;
        var renumber = Renumbering();
        foreach (var same in _agreed.FindAll(item => Incoming(item, renumber) is { } now && DeltaFolder.Bytes(_game, item.Change, item.To) is { } here && !SameContents(item.Change, here, now)))
        {
            _agreed.Remove(same);
            var item = Combined(same.Change, null, DeltaAction.Take, Both);
            item.Exact = true;
            _items.Add(item);
        }
    }

    private void Leave(DeltaItem item)
    {
        _items.Remove(item);
        if (item.To != item.Change.Id) _settled.Add(item);
        else if (item.Exact && Doing(item) && item.Change.Mergeable) _agreed.Add(item);
    }

    private List<DeltaItem> TakenBack(HashSet<string> listed, bool rebased)
    {
        var (items, missing) = (new List<DeltaItem>(), new List<string>());
        foreach (var (key, was) in _before)
        {
            if (was.Base == null || was.Hash.Length == 0 || listed.Contains(key) || Numbered(key) is not { Part: var part, Id: var id } merged) continue;
            bool added = was.Base.Length == 0;
            var change = added ? merged with { Part = part == DeltaChange.MapPart ? DeltaChange.TreePart : part, Kind = DeltaKind.Removed } : merged with { Base = was.Base };
            string original = was.BasePlain ?? was.Base;
            if (Now(_game, was.To) is not { } here || here == original || part == DeltaChange.MapPart && _game.Tree.Maps.TryGetValue(was.To, out var now) && now.IsArea) continue;
            var trace = Traces([new(merged with { Kind = added ? DeltaKind.Added : DeltaKind.Changed, Base = was.Base }, was with { Before = null }, Exact: true)])[0];
            if (trace is Trace.Undone or Trace.Gone || added && trace != Trace.Here && !was.Untouched(HashOf(_game, merged, was.To))) continue;
            string file = change.Section != null ? _over.Database.File.Path : change.Part == DeltaChange.MapPart ? _over.FileNameOf(id) : _over.Tree.File.Path;
            if (_base == null && !Holds(file)) missing.Add((change with { Part = part, Id = was.To, Name = Name(_game, change, was.To) }).What);
            else if ((Now(_over, id) ?? "") == original && (added ? Withdrawn(change, was) : Restored(change)) is { } item) items.Add(item);

            string? Now(Game game, int at) => was.BasePlain != null ? Plain(game, change, at) : HashOf(game, change, at);
        }
        if (missing.Count > 0 && !rebased)
        {
            bool one = missing.Count == 1;
            _notes.Add($"{Words.Listed(missing, 3)} {(one ? "was" : "were")} merged from {Theirs} before and {(one ? "isn't" : "aren't")} in it any more. " +
                       $"If {(one ? "that change was" : "those changes were")} taken back, pick the base game to compare {(one ? "it" : "them")}.");
        }
        return items;
    }

    private DeltaItem? Restored(DeltaChange change)
    {
        if (!Earlier(change with { Name = Name(_over, change, change.Id) }, exact: true, out var item) || item == null) return null;
        (item.Action, item.Options, item.Exact, item.Clash) = (DeltaAction.Keep, [DeltaAction.Keep, .. item.Options.Where(option => option != DeltaAction.Keep)], true, null);
        item.Why = $"{Words.Capital(Theirs)} changed it before and has changed it back since.";
        return item;
    }

    private DeltaItem Withdrawn(DeltaChange change, Placed was) =>
        new(change with { Name = Name(_game, change, was.To) }, DeltaAction.Keep, [DeltaAction.Keep, DeltaAction.Remove], $"{Words.Capital(Theirs)} added it before, but doesn't have it any more.")
            { Match = was.To, Known = true };

    private string Plain(DbSection section, ChunkList record) => DeltaFolder.Plain(section, record, _game.Database.Is2003);

    private string? Plain(Game game, DeltaChange change, int id) =>
        change.Section is { } section ? DeltaFolder.Record(game, section, id) is { } record ? Plain(section, record) : null
        : LcfIO.Readable(() => Load(game, id) is { } map ? MapOriginal.Of(map).Plain : null);

    private string? BasePlain(DeltaItem item)
    {
        if (item is not { Exact: true, Change: { Kind: not DeltaKind.Added } change }) return null;
        if (change.Section is { } section) return DeltaFolder.Record(_game, section, item.To) is { } here && _originals.Record(change, here) is { } original ? Plain(section, original) : null;
        return change.Part == DeltaChange.MapPart ? LcfIO.Readable(() => Load(_over, change.Id) is { } made ? _originals.Map(change, made)?.Plain : null) : null;
    }

    private string? Since(DeltaItem item) => item.Change switch
    {
        { Section: { } section, Id: var id } => Own(section, item) is { } here && DeltaFolder.Record(_over, section, id) is { } there
            ? RecordMerge.Told(section, here, Renumbered(section, there, here), Context) : null,
        { Part: DeltaChange.MapPart } => LcfIO.Readable(() => Load(_game, item.To) is { } here && Incoming(item, Renumbering()) is { } there
            ? string.Join(", ", GameCompare.MapChanges(here, Map.FromBytes(there, "", item.To, _game.Encoding, _game.Database.Is2003), Context.Tileset, Context.Tileset)) : null),
        { Part: DeltaChange.TreePart, Id: var id } => NodeAfter(id, Renumbering(), maybe: true) is { } node ? DeltaFolder.NodeFields(_game, _over, id, item.To, node.Int(2)) : null,
        { Part: DeltaChange.StartPart } change => DeltaFolder.StartFields(_game.Tree, _over.Tree,
            who => MovedStarts(change).Contains(who) ? StartAfter(who, Renumbering(), maybe: true) : _game.Tree.StartOf(who)),
        _ => null,
    };

    private bool Holds(string file) => File.Exists(OnDisk.Place(_delta, Path.GetFileName(file)));

    internal static string? HashOf(Game game, DeltaChange change, int id) => DeltaFolder.Bytes(game, change, id) is { } now ? DeltaFolder.Hash(now) : null;

    private bool IsChanged(DeltaChange change) => HashOf(_game, change, _before.GetValueOrDefault(Key(change))?.To ?? change.Id) is { } now && now != change.Base;

    private bool SameContents(DeltaChange change, byte[] a, byte[] b) =>
        a.AsSpan().SequenceEqual(b) || change.Section is { } section && RecordFields.Same(section, LcfIO.ReadStruct(a), LcfIO.ReadStruct(b), _game.Database.Is2003);

    private static bool IsWhole(Game over, DeltaFiles files) =>
        new[] { over.Database.File, over.Tree.File }.All(file => files.All.Contains(file.Name)) &&
        over.Tree.Maps.Values.All(node => !node.IsMap || files.All.Contains(over.FileNameOf(node.Id)) || over.FileOf(over.FileNameOf(node.Id)) == null);

    private void Older(IEnumerable<DeltaChange> guessed)
    {
        bool ahead = (Holds(_over.Database.File.Name) && DbSections.All.Any(section => section.IsTable &&
                         _game.Database.Table(section).Keys.Any(id => DeltaFolder.Record(section, _game.Database, id) != null && DeltaFolder.Record(section, _over.Database, id) == null))) ||
                     (Holds(_over.Tree.File.Name) && _game.Tree.Maps.Keys.Any(id => !_over.Tree.Maps.ContainsKey(id)));
        int same = 0, other = 0;
        foreach (var change in guessed)
            if (DeltaFolder.Bytes(_game, change, change.Id) != null && DeltaFolder.Bytes(_over, change, change.Id) != null)
            {
                if (Name(_game, change, change.Id) == Name(_over, change, change.Id)) same++;
                else other++;
            }
        _older = ahead && same > other;
        _standing = _copy ? "This is a whole copy of the game. Without the original it can't be told which side changed what, so this game's versions are kept unless you choose otherwise. " +
                            "If you have the original, pick it as the base game."
            : _older ? $"The {Words.Delta} is older than this game, so where both have something under the same number, this game's is kept unless you choose otherwise." : "";
    }

    private string? Group(DeltaChange change) => change.Part switch
    {
        Switches or Variables or Strings or ItemsGroup or ActorsGroup or Commons => change.Part,
        DeltaChange.MapPart when _over.Tree.Maps.ContainsKey(change.Id) => Maps,
        DeltaChange.TreePart when _over.Tree.Maps.TryGetValue(change.Id, out var node) && (node.IsArea || OtherKind(change.Id, change.Id)) => Maps,
        _ => null,
    };

    private bool OtherKind(int here, int there) =>
        _game.Tree.Maps.TryGetValue(here, out var mine) && _over.Tree.Maps.TryGetValue(there, out var theirs) && mine.IsArea != theirs.IsArea;

    internal static string Key(DeltaChange change) => $"{change.Part}:{(change.Part == DeltaChange.FilePart ? change.File : change.Id)}";

    private static DeltaChange? Numbered(string key) =>
        key.Split(':') is [not DeltaChange.FilePart and var part, var number] && int.TryParse(number, out int id) ? new("", part, id, DeltaKind.Changed, "", "", null) : null;

    private static string KeptKey(DeltaChange change) => "kept:" + Key(change);

    private static string GoneKey(DeltaChange change) => "gone:" + Key(change);

    private Placed? Refusal(DeltaItem item) => LcfIO.Readable(() => new Placed(item.Change.Id, HashOf(_over, item.Change, item.Change.Id) ?? ""));
}
