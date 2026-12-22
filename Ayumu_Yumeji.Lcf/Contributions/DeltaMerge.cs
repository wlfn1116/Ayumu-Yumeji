using System.Text;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Ayumu_Yumeji.Lcf;

public enum DeltaAction { Take, Renumber, Update, Keep, Remove, Merge }

public sealed record Placed(int To, string Hash,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Node = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Dictionary<int, int>? Events = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] List<string>? LeftOut = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? From = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Made = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Before = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Base = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? BasePlain = null)
{
    internal bool Untouched(string? now) => now == (Made ?? Hash);

    internal bool SameBase(DeltaChange change) => Base != null ? Base == (change.Base ?? "") : To == change.Id || change.Kind != DeltaKind.Changed;
}

internal sealed record ItemChoice(DeltaAction Action, bool Picked, Dictionary<string, MergeChoice>? Merge, Dictionary<string, MergeChoice>? Combined)
{
    internal ItemChoice Unlike(ItemChoice other) =>
        other.Merge is not { } others ? this : this with { Merge = Merge?.Where(choice => others.TryGetValue(choice.Key, out var held) && !held.Same(choice.Value)).ToDictionary() };

    internal bool Same(ItemChoice other) => (Action, Picked) == (other.Action, other.Picked) && Unlike(other).Merge is not { Count: > 0 };
}

public sealed record MergeStep(string Name, DeltaChange? About = null, MergeChange? Change = null)
{
    internal IReadOnlyList<(string Key, ItemChoice Before, ItemChoice After)> Choices { get; init; } = [];
}

public sealed class DeltaItem(DeltaChange change, DeltaAction action, DeltaAction[] options, string why)
{
    public DeltaChange Change { get; } = change;
    public DeltaAction Action { get; internal set; } = action;
    public bool Adds { get; internal init; }
    public int To { get; internal set; } = change.Id;
    public IReadOnlyList<DeltaAction> Options { get; internal set; } = options;
    public string Why { get; internal set; } = why;
    public DeltaAction Theirs => Options.FirstOrDefault(option => option is DeltaAction.Take or DeltaAction.Update or DeltaAction.Remove, Options.Contains(DeltaAction.Merge) ? DeltaAction.Merge : Options[0]);
    public bool Choice => Options.Count > 1;
    public bool Asks => Choice && !(Options[0] == DeltaAction.Merge && Merge is { Conflicts: 0 }) && LeftOut == 0;
    public bool Waits => Action == DeltaAction.Merge && Merge != null ? Open > 0 : Asks && !_picked;
    public IReadOnlyList<MergeProblem> Warnings => Action == DeltaAction.Merge && Merge is { Open: 0 } merge ? merge.Problems : [];
    public int LeftOut => Merge is { Again: true, News: false } merge ? merge.LeftBefore : 0;
    public string Detail => Merge is { Again: true, Whole: null, News: true } merge ? merge.Detail : Change.Detail;
    public int Open => Action == DeltaAction.Merge && Merge is { } merge ? merge.Open : 0;
    public ItemMerge? Merge { get; internal set; }
    public bool Compares { get; internal init; }
    public int Match { get; internal init; }
    internal bool Known { get; init; }
    internal bool Exact { get; set; }
    internal bool Unnamed { get; init; }
    internal bool Afresh { get; set; }
    internal string? Clash { get; set; }
    internal bool Stale { get; set; }

    private bool _picked;
    private Dictionary<string, MergeChoice>? _combined;

    public void Pick(DeltaAction action)
    {
        if (!Options.Contains(action)) return;
        bool merged = Action == DeltaAction.Merge;
        if (merged) _combined = Merge?.Choices;
        (Action, _picked) = (action, true);
        if (merged && action == DeltaAction.Merge) return;
        AlignPicks();
        if (action == DeltaAction.Merge && _combined != null) Merge?.Restore(_combined);
    }

    public void Pick(MergePick whole)
    {
        var action = whole switch { MergePick.Here => DeltaAction.Keep, MergePick.Delta => Theirs, _ => DeltaAction.Merge };
        if (action != DeltaAction.Merge && Options.Contains(action))
        {
            Pick(action);
            return;
        }
        Merge?.ChooseWhole(whole);
        (Action, _picked) = (DeltaAction.Merge, true);
    }

    public void AlignAction() => (Action, _picked) = (!Choice && Merge is { AllDelta: true } ? Options[0] : DeltaAction.Merge, true);

    internal void AlignPicks() => Merge?.ChooseWhole(
        Action == DeltaAction.Merge ? MergePick.Parts : Waits ? MergePick.None : Action == DeltaAction.Keep ? MergePick.Here : Action == Theirs ? MergePick.Delta : MergePick.None);

    internal ItemChoice Held => new(Action, _picked, Merge?.Choices, _combined);

    internal void Restore(ItemChoice choice)
    {
        (Action, _picked, _combined) = (choice.Action, choice.Picked, choice.Combined);
        if (choice.Merge != null) Merge?.Restore(choice.Merge);
        else AlignPicks();
    }

    internal bool Follow(DeltaItem shown)
    {
        if (!Options.SequenceEqual(shown.Options) && !(shown._picked && Options.Contains(shown.Action)) || (Action, _picked) == (shown.Action, shown._picked)) return false;
        (Action, _picked) = (shown.Action, shown._picked);
        AlignPicks();
        return true;
    }

    internal void Offer(DeltaAction[] options, string why)
    {
        if (_picked && !options.Contains(Action)) return;
        (Options, Why) = (options, why);
        if (!_picked) Action = options[0];
    }

    internal bool Doubt(DeltaAction sure, string? why)
    {
        Options = why == null ? [sure] : [sure, DeltaAction.Take, DeltaAction.Keep];
        Why = why ?? "";
        if (Options.Contains(Action)) return false;
        (Action, _picked) = (sure, false);
        return true;
    }
}

public sealed class DeltaMerge
{
    public IReadOnlyList<DeltaItem> Items => _items;
    public IReadOnlyList<string> Notes => _items.Count > 0 && _standing.Length > 0 ? [.. _notes, _standing] : _notes;
    public int Same { get; private set; }
    public string Identity { get; }
    public string MadeFrom { get; }
    public Game Delta => _over;
    public Game? Base => _base;
    public string Theirs => _copy ? OtherCopy : Words.TheDelta;
    public int Version { get; private set; }
    internal const string OtherCopy = "the other copy";
    public Dictionary<string, Placed> Placements { get; } = [];

    private readonly Game _game, _over;
    private readonly Game? _base;
    private readonly string _delta;
    private readonly MergedVersions? _merged;
    private readonly bool _renames;
    private readonly Originals _originals;
    private readonly List<DeltaItem> _items = [], _settled = [], _agreed = [];
    private readonly HashSet<int> _moved = [];
    private readonly List<string> _notes = [];
    private readonly Dictionary<string, HashSet<int>> _used = [];
    private readonly Dictionary<string, Placed> _before;
    private readonly GameIndex? _index;
    private readonly Lazy<IReadOnlySet<int>> _reserved;
    private readonly Dictionary<DeltaItem, Renumbering.Unsure> _scans = [];
    private readonly Dictionary<(string Part, int Id), DeltaItem?> _unnamed = [];
    private List<(DeltaItem Item, DeltaAction Sure)> _sure = [];
    private bool _older, _copy, _unmarked, _unstored, _guessing;
    private string _numbered = "", _standing = "";

    private const string Switches = "switches", Variables = "variables", Strings = "strings", ItemsGroup = "items", ActorsGroup = "actors", Commons = "common", Maps = "map";

    private DeltaMerge(Game game, Game? under, Game over, string delta, string identity, DeltaMetadata? meta, GameIndex? index, IReadOnlyDictionary<string, Placed>? before,
                       string? merged, bool renames)
    {
        (_game, _base, _over, _delta, Identity, MadeFrom, _before, _index) = (game, under, over, delta, identity, meta?.Game ?? "", new(before ?? new Dictionary<string, Placed>()), index);
        (_merged, _renames) = (merged == null ? null : new MergedVersions(Path.Combine(merged, DeltaFolder.Hash(Encoding.UTF8.GetBytes(identity)))), renames);
        _reserved = new(() => new[] { game, over }.SelectMany(of => of.Database.CommonEvents.Values)
                                                  .SelectMany(common => EventNumbers.Of(common.Commands, 0, game.Database.Is2003)).ToHashSet());
        _originals = new Originals(game, under, over, meta?.Originals);
        if (index == null) return;
        _used[Switches] = NumberAllocator.Used(index, switches: true, game.Database.SwitchCount);
        _used[Variables] = NumberAllocator.Used(index, switches: false, game.Database.VariableCount);
    }

    private NumberRange? _range;
    private readonly HashSet<(string Group, int Id)> _given = [];

    public static DeltaMerge Plan(Game game, string delta, string? baseFolder = null, GameIndex? index = null,
                                  IReadOnlyDictionary<string, Dictionary<string, Placed>>? history = null, IReadOnlyList<NumberRange>? ranges = null,
                                  string? merged = null, bool renames = false, DeltaFiles? files = null, int codePage = 0)
    {
        files ??= DeltaFiles.Read(game, delta, baseFolder);
        var under = baseFolder == null ? game : Game.OpenCopy(baseFolder, game, codePage);
        var over = Over(under.CodePage);
        var meta = DeltaFolder.Read(delta);
        bool copy = meta == null && IsWhole(over, files);
        if (baseFolder != null) under.Reencode(game.Encoding);
        else if (copy && Game.OpenCopy(delta, game, codePage).CodePage is var page && page != game.CodePage) over = Over(page);
        string identity = meta?.Id ?? Path.GetFileName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(delta)));
        var before = copy ? null : history?.GetValueOrDefault(identity);
        var merge = new DeltaMerge(game, baseFolder == null ? null : under, over, delta, identity, meta, index, before, meta == null ? null : merged, renames)
            { _copy = copy, _unmarked = meta == null, _unstored = baseFolder == null && meta?.Changes.TrueForAll(change => change.Original == null) == true };
        var found = DeltaFolder.Compare(under, over, files, uses: baseFolder != null);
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
        }
        bool Exact(DeltaChange change) => baseFolder != null || change.File.Length == 0 || described.Contains(change.File);
        var lost = over.Lost.Except(under.Lost).ToList();
        if (lost.Count > 0) merge._notes.Add(Transcode.LostNote(lost, game.Encoding));
        merge.Same = files.Same;
        if (found.Exists(change => !Exact(change))) merge.Older(found.Where(change => !Exact(change)));
        bool rebased = false;
        foreach (var change in found.Where(Exact))
            if (merge._before.GetValueOrDefault(Key(change))?.SameBase(change) == false) rebased = merge._before.Remove(Key(change));
        merge._originals.Find(found.Where(change => Exact(change) && change.Section != null && change.Kind != DeltaKind.Added && change.Mergeable && merge.IsChanged(change)));
        foreach (var change in found)
        {
            bool exact = Exact(change);
            var item = merge.Decide(change, exact);
            if (item != null) merge._items.Add(item);
            else if (exact && change.Kind != DeltaKind.Removed && change.Mergeable && HashOf(game, change, change.Id) != null) merge._agreed.Add(item = Auto(change, DeltaAction.Take));
            item?.Exact = exact;
        }
        if (meta != null) merge._items.AddRange(merge.TakenBack([.. found.Select(Key)], rebased));
        foreach (var item in merge._items.Where(i => i.Change.Part == DeltaChange.MapPart))
            if (item.Action is DeltaAction.Renumber or DeltaAction.Update || item.Match > 0 && item.Match != item.Change.Id) merge._moved.Add(item.Change.Id);
        merge._items.RemoveAll(i => i.Change.Part == DeltaChange.TreePart && merge._moved.Contains(i.Change.Id));
        merge._range = meta?.Contributor is { Length: > 0 } author ? ranges?.FirstOrDefault(range => range.Name == author) : null;
        if (merge._range is { } own && own.Outside(found) is { } outside) merge._notes.Add($"{own.Name} writes outside their range: {outside}.");
        merge.Assign();
        if (merge._range is { } theirs && merge._items.Exists(i => i.Action == DeltaAction.Renumber && merge.Group(i.Change) is Switches or Variables &&
                                                                  !theirs.Holds(merge.Group(i.Change) == Switches, i.To)))
            merge._notes.Add($"{theirs.Name}'s range is full, so some of their numbers go after the highest one.");
        merge.Scan(guessing: found.Exists(change => !Exact(change)));
        merge.Question();
        merge.Assign();
        merge.Reopen();
        merge.Settle();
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

    private void Judge()
    {
        foreach (var item in _items.Where(i => i.Merge is { Known: true, Whole: null, News: false }).ToList())
        {
            item.Clash = null;
            if (Missing(item) is { } missing)
            {
                (item.Action, item.Options, item.Merge, item.Afresh) = (DeltaAction.Keep, [DeltaAction.Keep, DeltaAction.Merge], missing, true);
                item.Why = $"It was merged from {Theirs} before, but this game doesn't have its changes now.";
            }
            else if (item.Merge!.LeftBefore > 0)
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
            if (was.Base == null || listed.Contains(key) || key.Split(':') is not [not DeltaChange.FilePart and var part, var number] || !int.TryParse(number, out int id)) continue;
            bool added = was.Base.Length == 0;
            var change = new DeltaChange("", added && part == DeltaChange.MapPart ? DeltaChange.TreePart : part, id, added ? DeltaKind.Removed : DeltaKind.Changed, "", "", added ? null : was.Base);
            string original = was.BasePlain ?? was.Base;
            if (Now(_game, was.To) is not { } here || here == original) continue;
            string file = change.Section != null ? _over.Database.Path : change.Part == DeltaChange.MapPart ? _over.FileNameOf(id) : _over.Tree.Path;
            if (_base == null && !File.Exists(OnDisk.Place(_delta, Path.GetFileName(file)))) missing.Add((change with { Part = part, Id = was.To, Name = Name(_game, change, was.To) }).What);
            else if ((Now(_over, id) ?? "") == original && (added ? Withdrawn(change, was) : Restored(change, was)) is { } item) items.Add(item);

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

    private DeltaItem? Restored(DeltaChange change, Placed was)
    {
        if (!Earlier(change with { Name = Name(_over, change, change.Id), Detail = Since(change, was) }, exact: true, out var item) || item == null) return null;
        (item.Action, item.Options, item.Exact, item.Clash) = (DeltaAction.Keep, [DeltaAction.Keep, .. item.Options.Where(option => option != DeltaAction.Keep)], true, null);
        item.Why = $"{Words.Capital(Theirs)} changed it before and has changed it back since.";
        return item;
    }

    private DeltaItem Withdrawn(DeltaChange change, Placed was) =>
        new(change with { Name = Name(_game, change, was.To) }, DeltaAction.Keep, [DeltaAction.Keep, DeltaAction.Remove], $"{Words.Capital(Theirs)} added it before, but doesn't have it any more.")
            { Match = was.To, Known = true };

    private string Plain(DbSection section, ChunkList record) => DeltaFolder.Hash(LcfIO.StructBytes(RecordFields.Plain(section, record, _game.Database.Is2003)));

    private string? Plain(Game game, DeltaChange change, int id) =>
        change.Section is { } section ? DeltaFolder.Record(game, section, id) is { } record ? Plain(section, record) : null
        : LcfIO.Readable(() => Load(game, id) is { } map ? MapOriginal.Of(map).Plain : null);

    private string? BasePlain(DeltaItem item)
    {
        if (item is not { Exact: true, Change: { Kind: not DeltaKind.Added } change }) return null;
        if (change.Section is { } section) return DeltaFolder.Record(_game, section, item.To) is { } here && _originals.Record(change, here) is { } original ? Plain(section, original) : null;
        return change.Part == DeltaChange.MapPart ? LcfIO.Readable(() => Load(_over, change.Id) is { } made ? _originals.Map(change, made)?.Plain : null) : null;
    }

    private string Since(DeltaChange change, Placed was)
    {
        if (change.Section is { } section)
            return _merged?.Record(section, change.Id, was.Hash) is { } record && DeltaFolder.Record(_over, section, change.Id) is { } now ? RecordMerge.Told(section, record, Renumbered(section, now), Context) : "";
        return LcfIO.Readable(() => _merged?.Map(change.Id, was.Hash) is { } lcf && Load(_over, change.Id) is { } there
            ? string.Join(", ", GameCompare.MapChanges(Map.FromBytes(lcf, "", change.Id, _game.Encoding, _game.Database.Is2003), there, _over.Database.ChipsetName, _over.Database.ChipsetName)) : null) ?? "";
    }

    private ItemMerge? Missing(DeltaItem item)
    {
        if (!item.Merge!.Again || _before.GetValueOrDefault(Key(item.Change)) is not { } was || HashOf(_game, item.Change, was.To) is not { } now || was.Untouched(now)) return null;
        return Combine(item.Change, was.To, was, item.Exact, afresh: true) is { Whole: null } merge && merge.News && (now == was.Before || item.Merge.LeftBefore == 0 && merge.Untaken())
            ? merge : null;
    }

    private static string? HashOf(Game game, DeltaChange change, int id) => DeltaFolder.Bytes(game, change, id) is { } now ? DeltaFolder.Hash(now) : null;

    private bool IsChanged(DeltaChange change) => HashOf(_game, change, _before.GetValueOrDefault(Key(change))?.To ?? change.Id) is { } now && now != change.Base;

    private bool SameContents(DeltaChange change, byte[] a, byte[] b) =>
        a.AsSpan().SequenceEqual(b) || change.Section is { } section && RecordFields.Same(section, LcfIO.ReadStruct(a), LcfIO.ReadStruct(b), _game.Database.Is2003);

    private static bool IsWhole(Game over, DeltaFiles files) =>
        new[] { over.Database.Path, over.Tree.Path }.All(path => files.All.Contains(Path.GetFileName(path))) &&
        over.Tree.Maps.Values.All(node => !node.IsMap || files.All.Contains(over.FileNameOf(node.Id)) || over.FileOf(over.FileNameOf(node.Id)) == null);

    private void Older(IEnumerable<DeltaChange> guessed)
    {
        string database = Path.GetFileName(_over.Database.Path), tree = Path.GetFileName(_over.Tree.Path);
        bool ahead = (File.Exists(OnDisk.Place(_delta, database)) && DbSections.All.Any(section => section.IsTable &&
                         _game.Database.Table(section).Keys.Any(id => DeltaFolder.Record(section, _game.Database, id) != null && DeltaFolder.Record(section, _over.Database, id) == null))) ||
                     (File.Exists(OnDisk.Place(_delta, tree)) && _game.Tree.Maps.Keys.Any(id => !_over.Tree.Maps.ContainsKey(id)));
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
        DeltaChange.TreePart when _over.Tree.Maps.TryGetValue(change.Id, out var node) && node.IsArea => Maps,
        _ => null,
    };

    private static string Key(DeltaChange change) => $"{change.Part}:{(change.Part == DeltaChange.FilePart ? change.File : change.Id)}";

    private DeltaItem? Decide(DeltaChange change, bool exact)
    {
        if (Earlier(change, exact, out var earlier)) return earlier;
        if (change.Detail == DeltaFolder.UsedWithoutName)
            return DeltaFolder.Bytes(_game, change, change.Id) == null && Free(change) ? null : Conflict(change, sure: true);
        byte[]? here = DeltaFolder.Bytes(_game, change, change.Id), there = DeltaFolder.Bytes(_over, change, change.Id);
        if (here != null && there != null && SameContents(change, here, there)) return null;
        string? hash = here == null ? null : DeltaFolder.Hash(here);
        if (exact)
            switch (change.Kind)
            {
                case DeltaKind.Added:
                    if (there == null && change.Section != null) return null;
                    if ((here == null || LeftOver(change)) && (Free(change) || change.Detail == DeltaFolder.Named)) return Auto(change, DeltaAction.Take);
                    if (change.Detail == DeltaFolder.Named)
                        return new DeltaItem(change, DeltaAction.Keep, [DeltaAction.Keep, DeltaAction.Take], "This game gave the same one another name.");
                    if (Meaningful(change, Name(_over, change, change.Id)) is { } name && name == Name(_game, change, change.Id))
                        return new DeltaItem(change, DeltaAction.Take,
                                             [DeltaAction.Take, .. Group(change) != null ? [DeltaAction.Renumber] : (DeltaAction[])[], DeltaAction.Keep, .. Merges(change, change.Id)],
                                             $"This game already has {name} under this number, maybe from an earlier version of {Theirs}.")
                            { Compares = change.Mergeable };
                    return Conflict(change, sure: true);
                case DeltaKind.Changed:
                    if (hash == change.Base || here == null && IsBlankOriginal(change)) return Retold(change) is { } told ? Auto(told, DeltaAction.Take) : null;
                    if (here == null) return new DeltaItem(change, DeltaAction.Keep, [DeltaAction.Keep, DeltaAction.Take], $"It was deleted here, but {Theirs} changes it.");
                    return change.Mergeable ? Combined(change, null, DeltaAction.Take, Both) : new DeltaItem(change, DeltaAction.Keep, [DeltaAction.Keep, DeltaAction.Take], Both);
                default:
                    if (here == null) return null;
                    if (change.Section != null && change.Mergeable && LcfIO.ReadStruct(here) is var record && _originals.Record(change, record) is { } original &&
                        SameContents(change, here, LcfIO.StructBytes(original))) return Auto(change, DeltaAction.Remove);
                    string? mine = change.Part == DeltaChange.TreePart ? DeltaFolder.ContentHash(_game, change.Id) : null;
                    if (hash == change.Base && mine == change.Content) return Auto(change, DeltaAction.Remove);
                    return new DeltaItem(change, DeltaAction.Keep, [DeltaAction.Keep, DeltaAction.Remove],
                                         $"{Words.Capital(Theirs)} removes it, " + (hash == change.Base && change.Content == null ? "and it can't be told whether it was changed here." : "but it was changed here."));
            }
        if (there == null) return null;
        var was = _unmarked ? _before.GetValueOrDefault(Key(change)) : null;
        if (was != null && was.Untouched(hash) && was.From == DeltaFolder.Hash(there)) return null;
        bool edited = was != null && !was.Untouched(hash), keeps = _older || _copy || edited;
        if (here == null && Free(change))
            return !_copy ? Auto(change, DeltaAction.Take)
                : new DeltaItem(change, DeltaAction.Keep, [DeltaAction.Keep, DeltaAction.Take], "This game doesn't have it. It was either added in the copy or deleted here.")
                    { Adds = true };
        if (here != null && ((change.Part == DeltaChange.TreePart && Group(change) == null) ||
                             (Name(_game, change, change.Id) == Name(_over, change, change.Id) && (Meaningful(change, Name(_over, change, change.Id)) != null || Group(change) == null)) ||
                             (change.Part == DeltaChange.MapPart && Alike(change.Id))))
        {
            DeltaAction[] options = [.. keeps ? [DeltaAction.Keep, DeltaAction.Take] : (DeltaAction[])[DeltaAction.Take, DeltaAction.Keep], .. Merges(change, change.Id)];
            return new DeltaItem(change, options[0], options, edited ? Edited : "This game has another version of it, and without the base game it can't be told which one is newer.")
                { Compares = change.Mergeable };
        }
        var conflict = Conflict(change, sure: false);
        if (keeps) conflict.Action = DeltaAction.Keep;
        return conflict;
    }

    private bool LeftOver(DeltaChange change) =>
        _unstored && change.Section is { IsTable: true } section && DeltaFolder.Record(_game, section, change.Id) is { } record && RecordFields.IsUnused(section, record);

    private bool IsBlankOriginal(DeltaChange change) =>
        change.Section is { IsTable: true } section && DeltaFolder.Record(_game, section, change.Id) is { } record && DeltaFolder.Hash(LcfIO.StructBytes(record)) == change.Base;

    private DeltaChange? Retold(DeltaChange change)
    {
        bool telling = change.Part == DeltaChange.MapPart ? change.Detail != DeltaFolder.SavedDifferently : _base != null || change.Original != null;
        if (telling || DeltaFolder.Told(_game, _over, change) is not { } told) return change;
        return told.Length > 0 ? change with { Detail = told } : null;
    }

    private string Both => $"It was changed both here and in {Theirs}.";

    private string Edited => $"It was merged from {Theirs} before and has been changed here since.";

    private DeltaAction[] Merges(DeltaChange change, int here)
    {
        if (change.Part != DeltaChange.MapPart) return change.Mergeable ? [DeltaAction.Merge] : [];
        return MapOf(_game, here) is { } mine && MapOf(_over, change.Id) is { } theirs && (mine.Width, mine.Height, mine.ChipsetId) == (theirs.Width, theirs.Height, theirs.ChipsetId)
            ? [DeltaAction.Merge] : [];
    }

    private bool Alike(int map)
    {
        if (MapOf(_game, map) is not { } here || MapOf(_over, map) is not { } there) return false;
        int shared = here.Events.Values.Count(ev => there.Events.TryGetValue(ev.Id, out var other) && ev.Same(other));
        if (shared > 0) return shared * 2 >= Math.Min(here.Events.Count, there.Events.Count);
        if ((here.Width, here.Height) != (there.Width, there.Height)) return false;
        return here.Lower.Distinct().Skip(1).Any() && here.Lower.Zip(there.Lower).Count(pair => pair.First == pair.Second) * 2 >= here.Lower.Length;
    }

    private bool Earlier(DeltaChange change, bool exact, out DeltaItem? item)
    {
        item = null;
        if (!_before.TryGetValue(Key(change), out var was) || _unmarked && !StillThere(change, was)) return false;
        var act = change.Kind == DeltaKind.Removed ? DeltaAction.Remove : was.To == change.Id ? DeltaAction.Take : DeltaAction.Update;
        if (act == DeltaAction.Update && Group(change) == null) return false;
        string? hash = HashOf(_game, change, was.To);
        if (act == DeltaAction.Remove && hash == null) return false;
        bool merges = act != DeltaAction.Remove && change.Mergeable;
        if (change.Detail == DeltaFolder.UsedWithoutName || hash == was.Hash && was.Events == null)
            item = new DeltaItem(change, act, [act], "") { Match = was.To, Known = true, Compares = merges };
        else if (merges && hash != null) item = Combined(change, was, act, was.Untouched(hash) ? $"It was merged from {Theirs} before." : Edited, exact);
        else
            item = new DeltaItem(change, DeltaAction.Keep, [DeltaAction.Keep, act], hash == null ? $"It was merged from {Theirs} before and has been deleted here since." : Edited)
                { Match = was.To, Known = true };
        return true;
    }

    private bool StillThere(DeltaChange change, Placed was) => was.To != change.Id &&
        (change.Detail == DeltaFolder.UsedWithoutName || Meaningful(change, Name(_over, change, change.Id)) is { } name && name == Name(_game, change, was.To));

    private static DeltaItem Auto(DeltaChange change, DeltaAction action) =>
        new(change, action, [action], "") { Compares = change.Compares };

    private DeltaItem Combined(DeltaChange change, Placed? was, DeltaAction act, string why, bool exact = true)
    {
        var merge = Combine(change, was?.To ?? change.Id, was, exact);
        var (options, because) = Offered(merge, act, why);
        return new(change, options[0], options, because) { Match = was?.To ?? 0, Known = was != null, Compares = merge != null, Merge = merge, Clash = why };
    }

    private (DeltaAction[] Options, string Why) Offered(ItemMerge? merge, DeltaAction act, string clash) => merge switch
    {
        not { Whole: null } => ([DeltaAction.Keep, act], merge?.Whole ?? clash),
        MapMerge { Known: true } => ([DeltaAction.Merge, DeltaAction.Keep, act], clash),
        { Known: true } when merge.Changes.All(change => change.Side == MergeSide.Delta && !change.LeftBefore) => ([act], ""),
        { Known: true, Again: false } when !merge.Changes.Any(change => change.Clashes) => ([DeltaAction.Keep, act, DeltaAction.Merge], $"{Both.TrimEnd('.')}, in different places."),
        _ => ([DeltaAction.Keep, act, DeltaAction.Merge], clash),
    };

    private ItemMerge? Combine(DeltaChange change, int here, Placed? was, bool exact, bool afresh = false) => LcfIO.Readable<ItemMerge>(() =>
        change.Section is { } section ? CombineRecord(section, change, here, was, exact, afresh) : CombineMap(change, here, was, exact, afresh));

    private MapMerge? CombineMap(DeltaChange change, int here, Placed? was, bool exact, bool afresh)
    {
        if (DeltaFolder.MapBytes(_game, here) is not { } mine || DeltaFolder.MapBytes(_over, change.Id) is not { } made) return null;
        var renumber = Renumbering();
        Map Read(byte[] lcf) => Map.FromBytes(lcf, "", change.Id, _game.Encoding, _game.Database.Is2003);
        byte[]? merged = was == null || afresh ? null : _merged?.Map(change.Id, was.Hash);
        var original = merged != null ? MapOriginal.Of(Read(merged)) : exact ? _originals.Map(change, Read(made)) : null;
        return new MapMerge(here, mine, made, lcf => renumber.MapBytes(lcf, here), original, was, merged != null, _renames, _reserved.Value, Context);
    }

    private MergeContext? _context;

    private MergeContext Context => _context ??= new(Theirs, _game.Encoding, _game.Database.Is2003)
    {
        ManiacLoops = _game.Runtime.ManiacLoops, NameOf = NameOf,
        Commons = () => _items.Where(item => Doing(item) && item.Change.Part == Commons).Select(item => _over.Database.CommonEvents.GetValueOrDefault(item.Change.Id)).OfType<CommonEvent>(),
    };

    private string NameOf(string table, int id) => _game.Database.NameOf(table, id) is { Length: > 0 } name ? name
        : _items.Concat(_settled).FirstOrDefault(item => item.Change.Section?.Struct == table && Doing(item) && item.To == id) is { } item ? _over.Database.NameOf(table, item.Change.Id) : "";

    private RecordMerge? CombineRecord(DbSection section, DeltaChange change, int here, Placed? was, bool exact, bool afresh)
    {
        if (DeltaFolder.Record(_game, section, here) is not { } mine || DeltaFolder.Record(_over, section, change.Id) is not { } made) return null;
        var there = Renumbered(section, made);
        var merged = was == null || afresh ? null : _merged?.Record(section, change.Id, was.Hash);
        var original = merged ?? (exact && change.Kind == DeltaKind.Changed ? _originals.Record(change, mine) : null);
        return new RecordMerge(section, original, mine, there, made, was?.LeftOut, merged != null, Context);
    }

    private ChunkList Renumbered(DbSection section, ChunkList record)
    {
        var renumbered = new ChunkList(record);
        Renumbering().Record(renumbered, LcfSchema.Struct(section.Struct));
        return renumbered;
    }

    public ItemMerge? Compare(DeltaItem item)
    {
        item.Stale = false;
        if (!item.Compares) return null;
        int here = item.Match > 0 ? item.Match : item.Change.Id;
        var merge = Combine(item.Change, here, item.Known ? _before.GetValueOrDefault(Key(item.Change)) : null, item.Exact, item.Afresh);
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
        Compare(item);
        return true;
    }

    private void Refresh(IEnumerable<DeltaItem> items) => Parallel.ForEach(items.Where(item => item.Stale).ToList(), Workers.Options(), item => Refresh(item));

    private UndoList<MergeStep> _steps = new();

    public MergeStep? Next(bool again) => _steps.Next(again);

    private Dictionary<string, DeltaItem> Known() =>
        _items.Concat(_unnamed.Values.OfType<DeltaItem>()).DistinctBy(item => Key(item.Change)).ToDictionary(item => Key(item.Change));

    public void Decide(MergeStep step, int most, Action choose)
    {
        var before = Known().ToDictionary(item => item.Key, item => item.Value.Held);
        choose();
        Number();
        var now = Known();
        var changed = new List<(string, ItemChoice, ItemChoice)>();
        foreach (var (key, was) in before)
            if (now.GetValueOrDefault(key)?.Held is { } held && !held.Same(was)) changed.Add((key, was.Unlike(held), held.Unlike(was)));
        if (changed.Count > 0) _steps.Add(step with { Choices = changed }, most);
    }

    public MergeStep? TakeBack(bool again)
    {
        if (_steps.Next(again) is not { } step) return null;
        var items = Known();
        foreach (var (key, before, after) in step.Choices)
        {
            if (!items.TryGetValue(key, out var item)) continue;
            var choice = again ? after : before;
            if (choice.Merge is { Count: > 0 }) Refresh(item);
            item.Restore(choice);
        }
        _steps.Move(again);
        Number();
        return step;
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
               _items.Zip(shown._items).All(pair => pair.First.Change == pair.Second.Change && pair.First.Options.SequenceEqual(pair.Second.Options));
    }

    private DeltaItem Conflict(DeltaChange change, bool sure)
    {
        string here = Name(_game, change, change.Id) is { Length: > 0 } name ? $" ({name})" : "";
        bool Compares(int id) => change.Part == DeltaChange.MapPart ? _game.MapFiles.ContainsKey(id) : change.Mergeable && DeltaFolder.Bytes(_game, change, id) != null;
        if (Group(change) == null)
            return new DeltaItem(change, DeltaAction.Keep, [DeltaAction.Keep, DeltaAction.Take, .. sure || !Compares(change.Id) ? [] : Merges(change, change.Id)],
                                 $"This game uses the number for something else{here}, and what refers to it can't be followed.") { Compares = !sure && Compares(change.Id) };
        if (Match(change) is int at)
            return new DeltaItem(change, DeltaAction.Renumber, [DeltaAction.Renumber, DeltaAction.Update, DeltaAction.Take, DeltaAction.Keep, .. Compares(at) ? Merges(change, at) : []],
                                 $"This game uses the number for something else{here}. It has {Name(_over, change, change.Id)} as {at:0000}, " +
                                 $"which may be the same one from an earlier version of {Theirs}.") { Match = at, Compares = Compares(at) };
        if (sure) return new DeltaItem(change, DeltaAction.Renumber, [DeltaAction.Renumber], "");
        return new DeltaItem(change, DeltaAction.Renumber, [DeltaAction.Renumber, DeltaAction.Take, DeltaAction.Keep, .. Compares(change.Id) ? Merges(change, change.Id) : []],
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
        return same.Count == 1 && !_items.Exists(i => i.Match == same[0] && Group(i.Change) == group) ? same[0] : null;
    }

    private static string? Meaningful(DeltaChange change, string name) =>
        name.Length == 0 || (change.Part is DeltaChange.MapPart or DeltaChange.TreePart && name == $"MAP{change.Id:0000}") ? null : name;

    private bool Free(DeltaChange change) => Group(change) switch
    {
        Maps => !_game.Tree.Maps.ContainsKey(change.Id) && _game.FileOf(_game.FileNameOf(change.Id)) == null,
        Switches or Variables or Strings => !Taken(change.Part, change.Id) || Uses(change.Part, change.Id) == Place.Shared,
        _ => true,
    };

    private bool Taken(string group, int id) =>
        _used.TryGetValue(group, out var used) ? used.Contains(id) : group == Strings && _index != null && _index.StringUses(id).Any();

    private Dictionary<int, List<Use>> Table(string group) => group switch
    {
        Switches => _index!.Switches,
        Variables => _index!.Variables,
        _ => _index!.Strings,
    };

    private enum Place { Shared, Overwritten, Unknown }

    private readonly Dictionary<int, (Map? Here, Map? There)> _maps = [];

    private Place Uses(string group, int id)
    {
        if (_index == null || !Table(group).TryGetValue(id, out var uses)) return Place.Unknown;
        var found = Place.Unknown;
        foreach (var at in uses.Select(use => use.At).Distinct())
        {
            bool known, same;
            if (at.Map <= 0)
            {
                var section = at.InCommonEvent ? DbSections.CommonEvents : DbSections.Troops;
                known = File.Exists(OnDisk.Place(_delta, Path.GetFileName(_over.Database.Path)));
                same = DeltaFolder.Record(section, _game.Database, at.Event) is { } here && DeltaFolder.Record(section, _over.Database, at.Event) is { } there && here.AsSpan().SequenceEqual(there);
            }
            else
            {
                known = File.Exists(OnDisk.Place(_delta, _game.FileNameOf(at.Map)));
                if (!_maps.TryGetValue(at.Map, out var pair)) _maps[at.Map] = pair = (MapOf(_game, at.Map), MapOf(_over, at.Map));
                same = pair.Here?.Events.GetValueOrDefault(at.Event) is { } mine && pair.There?.Events.GetValueOrDefault(at.Event) is { } theirs && mine.Same(theirs);
            }
            if (known && same) return Place.Shared;
            if (known) found = Place.Overwritten;
        }
        return found;
    }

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
        _given.Add((group, id));
        return next[group] = id;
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

    private Renumbering? _renumbering;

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
        foreach (var list in Content(change)) scan.Scan(list);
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

    private static Map? Load(Game game, int id) =>
        DeltaFolder.MapBytes(game, id) is { } lcf ? Map.FromBytes(lcf, "", id, game.Encoding, game.Database.Is2003) : null;

    private static Map? MapOf(Game game, int id) => LcfIO.Readable(() => Load(game, id));

    private IEnumerable<EventCommand[]> Content(DeltaChange change)
    {
        if (change.Section is { } section && DeltaFolder.Record(_over, section, change.Id) is { } record) return Lcf.Renumbering.Lists(record, LcfSchema.Struct(section.Struct));
        if (change.Part == DeltaChange.MapPart && Load(_over, change.Id) is { } map)
            return [.. map.Events.Values.SelectMany(ev => ev.Pages).Select(page => page.Commands)];
        return [];
    }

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
        return DeltaFolder.Bytes(_over, change, change.Id);
    });

    private static bool Doing(DeltaItem item) => item.Action is DeltaAction.Take or DeltaAction.Renumber or DeltaAction.Update or DeltaAction.Merge;

    private byte[]? MapNode(int id) => DeltaFolder.Node(_game.Tree, id);

    private bool NodeFollows(DeltaItem item) =>
        item.Action == DeltaAction.Update || item.Change.Part == DeltaChange.TreePart || item.Action == DeltaAction.Take && _moved.Contains(item.Change.Id) ||
        item.Action == DeltaAction.Merge && item.To != item.Change.Id && MapNode(item.To) is { } now &&
        _before.GetValueOrDefault(Key(item.Change))?.Node == DeltaFolder.Hash(now);

    public void Apply(int keep, bool keepDeleted = false)
    {
        if (_game.ReadOnly) throw new ReadOnlyGameException();
        Number();
        foreach (var item in _items.Where(i => i.Action == DeltaAction.Merge))
            if (Compare(item) is not { Open: 0 }) throw new IOException($"{item.Change.What} still has changes to choose.");
        foreach (var (path, under, stamp) in new[] { (_game.Database.Path, _game.Database.Under, _game.Database.Stamp), (_game.Tree.Path, _game.Tree.Under, _game.Tree.Stamp) })
            if (FileStamp.Of(path, under) is var now && now != stamp) throw new FileChangedException(path, deleted: stamp.Exists && !now.Exists);
        if (_items.Concat(_settled).Where(i => Doing(i) && i.Change.Part != DeltaChange.FilePart).GroupBy(i => (Group(i.Change) ?? i.Change.Part, i.To))
                  .FirstOrDefault(g => g.Count() > 1) is { } twice)
            throw new IOException($"{string.Join(" and ", twice.Select(i => i.Change.What))} would both be merged as {twice.Key.To:0000}. Choose something else for one of them.");
        var renumber = Renumbering();
        var maps = new Dictionary<int, byte[]>();
        foreach (var item in _items.Where(i => Doing(i) && i.Change.Part == DeltaChange.MapPart))
            if (item.Action == DeltaAction.Merge) maps[item.To] = item.Merge!.ToBytes();
            else if (DeltaFolder.MapBytes(_over, item.Change.Id) is { } lcf) maps[item.To] = renumber.MapBytes(lcf, item.To);
        var records = new List<(DbSection Section, int To, ChunkList? Record)>();
        foreach (var item in _items.Where(i => Doing(i) || i.Action == DeltaAction.Remove))
        {
            if (item.Change.Section is not { } section) continue;
            records.Add((section, item.To, item.Action == DeltaAction.Remove ? null
                : item is { Action: DeltaAction.Merge, Merge: RecordMerge merge } ? merge.Result()
                : Renumbered(section, DeltaFolder.Record(_over, section, item.Change.Id) ?? [])));
        }
        var nodes = _items.Where(i => Doing(i) && i.Change.Part is DeltaChange.MapPart or DeltaChange.TreePart && _over.Tree.Maps.ContainsKey(i.Change.Id)).ToList();
        var removed = _items.Where(i => i.Action == DeltaAction.Remove && i.Change.Part == DeltaChange.TreePart).ToList();
        bool start = _items.Exists(i => Doing(i) && i.Change.Part == DeltaChange.StartPart);
        var files = _items.Where(i => Doing(i) && i.Change.Part == DeltaChange.FilePart).Select(i => i.Change.File).ToList();
        var undo = new Rollback([_game.Tree.Path, _game.Database.Path, .. maps.Keys.Concat(removed.Select(i => i.To)).Select(_game.MapTarget), .. files.Select(file => OnDisk.Place(_game.WriteFolder, file))]);
        var before = _items.Where(i => Doing(i) && i.Change.Mergeable).ToDictionary(i => i, i => HashOf(_game, i.Change, i.To));
        var placing = _items.Where(Doing).Concat(_settled).Concat(_agreed).Select(i => (Item: i, Plain: BasePlain(i))).ToList();
        try { Write(); }
        catch
        {
            undo.Undo();
            throw;
        }
        _game.RefreshFiles();
        if (_copy) return;
        foreach (var (item, plain) in placing)
        {
            string made = HashOf(_game, item.Change, item.To) ?? "";
            var placed = new Placed(item.To, made, Base: item.Exact ? item.Change.Base ?? "" : null, BasePlain: plain);
            if (item.Change.Mergeable)
                placed = placed with { From = HashOf(_over, item.Change, item.Change.Id), Before = before.GetValueOrDefault(item) ?? _before.GetValueOrDefault(Key(item.Change))?.Before };
            if (item.Change.Part == DeltaChange.MapPart)
            {
                placed = placed with { Node = MapNode(item.To) is { } node ? DeltaFolder.Hash(node) : null };
                if (item is { Action: DeltaAction.Merge, Merge: MapMerge map })
                {
                    var (lcf, events, left) = map.Settled();
                    placed = placed with { Hash = DeltaFolder.Hash(lcf), Events = events, LeftOut = left, Made = made };
                    _merged?.Keep(item.Change.Id, lcf);
                }
                else if (DeltaFolder.MapBytes(_game, item.To) is { } whole) _merged?.Keep(item.Change.Id, whole);
            }
            else if (item.Change.Section is { } section && item.Change.Mergeable)
            {
                if (item is { Action: DeltaAction.Merge, Merge: RecordMerge record })
                {
                    var (there, left) = record.Settled();
                    placed = placed with { Hash = DeltaFolder.Hash(DeltaFolder.Bytes(section, there)), LeftOut = left, Made = made };
                    _merged?.Keep(section, item.Change.Id, there);
                }
                else if (DeltaFolder.Record(_game, section, item.To) is { } whole) _merged?.Keep(section, item.Change.Id, new ChunkList(whole));
            }
            Placements[Key(item.Change)] = placed;
        }

        void Write()
        {
            if (nodes.Count > 0 || removed.Count > 0 || start)
                _game.ChangeMaps(files =>
                {
                    var adding = nodes.Where(i => !_game.Tree.Maps.ContainsKey(i.To)).ToDictionary(i => i.Change.Id);
                    foreach (int id in _over.Tree.Order)
                    {
                        if (!adding.TryGetValue(id, out var item)) continue;
                        int parent = renumber.Get(Maps, _over.Tree.Maps[id].Parent);
                        _game.Tree.Put(item.To, _game.Tree.Maps.ContainsKey(parent) ? parent : 0, new ChunkList(_over.Tree.Maps[id].Raw));
                        if (maps.Remove(item.To, out byte[]? lcf)) files.Create(item.To, lcf);
                    }
                    foreach (var item in nodes.Where(i => !adding.ContainsKey(i.Change.Id) && NodeFollows(i)))
                    {
                        var raw = new ChunkList(_over.Tree.Maps[item.Change.Id].Raw);
                        if (raw.Int(2) is var parent && parent != 0) raw.SetInt(2, renumber.Get(Maps, parent));
                        if (!DeltaFolder.Node(_game.Tree.Maps[item.To].Raw).AsSpan().SequenceEqual(DeltaFolder.Node(raw))) _game.Tree.Replace(item.To, raw);
                    }
                    foreach (var item in removed)
                    {
                        if (!_game.Tree.Maps.TryGetValue(item.To, out var node)) continue;
                        foreach (int child in node.Children.Where(child => !removed.Exists(r => r.To == child)).ToList())
                        {
                            var raw = new ChunkList(_game.Tree.Maps[child].Raw);
                            raw.SetInt(2, node.Parent);
                            _game.Tree.Replace(child, raw);
                        }
                        foreach (int gone in _game.Tree.Remove(item.To)) files.Delete(gone);
                    }
                    if (start)
                        for (int who = 0; who < 4; who++)
                        {
                            var (map, x, y) = _over.Tree.StartOf(who);
                            _game.Tree.SetStartOf(who, renumber.Get(Maps, map), x, y);
                        }
                    return 0;
                }, keep, keepDeleted: keepDeleted);
            foreach (var (to, lcf) in maps) _game.WriteMap(to, lcf, keep);
            if (records.Count > 0)
            {
                var db = _game.Database;
                foreach (var (section, to, record) in records)
                {
                    if (!section.IsTable)
                    {
                        var single = db.Single(section);
                        single.Clear();
                        single.AddRange(record!);
                    }
                    else
                    {
                        var table = db.Table(section);
                        for (int gap = 1; gap < to; gap++) table.TryAdd(gap, []);
                        if (record == null || record.Count > 0) table[to] = record ?? [];
                        else table.TryAdd(to, []);
                    }
                    db.Touch(section);
                }
                db.Save(keep);
            }
            foreach (string file in files) _game.Put(file, File.ReadAllBytes(OnDisk.Place(_delta, file)), keep);
        }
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

internal sealed partial class Renumbering(Dictionary<string, Dictionary<int, int>> numbers, Encoding encoding, bool is2003)
{
    public int Get(string group, int id) => numbers.TryGetValue(group, out var map) && map.TryGetValue(id, out int to) ? to : id;

    private static string? Group(ParamKind kind) => kind switch
    {
        ParamKind.Switch => "switches", ParamKind.Variable => "variables", ParamKind.StringVariable => "strings", ParamKind.Item => "items", ParamKind.Actor => "actors",
        ParamKind.CommonEvent => "common", ParamKind.Place => "map", _ => null,
    };

    private static string? Group(ExpressionKind kind) => kind switch
    {
        ExpressionKind.Variable => "variables", ExpressionKind.Switch => "switches", ExpressionKind.Actor => "actors", ExpressionKind.Item => "items", _ => null,
    };

    private static string? Group(string of) => of switch
    {
        "Switch" => "switches", "Variable" => "variables", "StringVariable" => "strings", "Item" => "items", "Actor" => "actors", "CommonEvent" => "common", _ => null,
    };

    private static string? Listed(FieldDef field) =>
        field.Kind == FieldKind.Equipment ? "items" : field.Kind == FieldKind.Numbers && field.Index == "Actor" ? "actors" : null;

    private int[]? Allowed(ReadOnlyMemory<byte> data)
    {
        var moves = numbers["actors"].Where(move => move.Key >= 1 && move.Value >= 1 && move.Key != move.Value).ToList();
        int[] was = [.. data.ToArray().Select(allowed => (int)allowed)];
        int Held(int actor) => actor <= was.Length ? was[actor - 1] : 1;
        var now = new List<int>(was);
        while (now.Count < moves.Select(move => move.Value).DefaultIfEmpty().Max()) now.Add(1);
        foreach (var move in moves.Where(move => move.Key <= now.Count && !moves.Exists(other => other.Value == move.Key)))
            now[move.Key - 1] = 1;
        foreach (var move in moves) now[move.Value - 1] = Held(move.Key);
        while (now.Count > was.Length && now[^1] == 1) now.RemoveAt(now.Count - 1);
        return now.SequenceEqual(was) ? null : [.. now];
    }

    private static bool Moved(SortedDictionary<int, ChunkList> rows, Dictionary<int, int> actors)
    {
        var moves = actors.Where(move => move.Key != move.Value && rows.ContainsKey(move.Key)).Select(move => (move.Value, Row: rows[move.Key])).ToList();
        if (moves.Count == 0) return false;
        foreach (int actor in actors.Keys) rows.Remove(actor);
        foreach (var (to, row) in moves) rows[to] = row;
        for (int gap = rows.Keys.Max(); gap > 0; gap--) rows.TryAdd(gap, []);
        return true;
    }

    private static bool Says(int code) => code is Cmd.ShowMessage or Cmd.MessageLine or Cmd.ShowChoice or Cmd.ChoiceCase;

    [GeneratedRegex(@"\\[Vv]\[(\d+)\]")]
    private static partial Regex VariableCode();

    [GeneratedRegex(@"\\[Vv]\[\\[Vv]\[")]
    private static partial Regex NestedCode();

    public EventCommand Command(EventCommand c)
    {
        int[] args = c.Args;
        int[]? copy = null;
        void Set(int at, int value)
        {
            if (at >= args.Length || (copy ?? args)[at] == value) return;
            copy ??= [.. args];
            copy[at] = value;
        }
        if (CommandForms.Of(c.Code, is2003) is { } def)
            foreach (var param in def.Params)
                if ((!param.Only2003 || is2003) && param.Used(args) && Group(param.Kind) is { } group && param.At(args) is >= 0 and var at && at < args.Length)
                    Set(at, Get(group, args[at]));
        if (c.Code == Cmd.CloneMapEvent && c.Arg(0) == 0) Set(1, Get("map", c.Arg(1)));
        if (c.Code is Cmd.Switch or Cmd.Variable && c.Arg(0) == 0) Set(2, Get(c.Code == Cmd.Switch ? "switches" : "variables", c.Arg(2)));
        if (c.Code == Cmd.OpenShop)
            for (int at = 4; at < args.Length; at++) Set(at, Get("items", args[at]));
        if (c.Code == Cmd.MoveEvent && args.Length > 4)
        {
            var steps = MoveRoute.StepsFromArgs(args, 4, encoding);
            if (Steps(steps)) copy = [.. (copy ?? args).AsSpan(0, 4), .. MoveRoute.ArgsFromSteps(steps, encoding)];
        }
        if (CommandExpressions.Renumbered(copy == null ? c : new EventCommand(c.Code, c.Indent, c.RawText, copy), Expression) is { } moved) copy = moved;
        byte[] text = Says(c.Code) ? Text(c.RawText) : c.Code == Cmd.ShowStringPicture ? Pieces(c, Set) : c.RawText;
        return copy == null && ReferenceEquals(text, c.RawText) ? c : new EventCommand(c.Code, c.Indent, text, copy ?? args);
    }

    private int Expression(ExpressionKind kind, int id) => Group(kind) is { } group ? Get(group, id) : id;

    private string? Decoded(byte[] raw)
    {
        if (raw.Length == 0) return null;
        string text = encoding.GetString(raw);
        return encoding.GetBytes(text).AsSpan().SequenceEqual(raw) ? text : null;
    }

    private byte[] Pieces(EventCommand c, Action<int, int> set)
    {
        if (Decoded(c.RawText) is not { } whole) return c.RawText;
        var (modes, texts) = TextPieces.Split(whole);
        bool moved = false;
        foreach (var (segment, mode, id) in TextPieces.References(modes, texts, c.Arg(TextPieces.FirstReference)))
        {
            if (Get(mode == 1 ? "strings" : "variables", id) is var to && to == id) continue;
            moved = true;
            if (segment == 0) set(TextPieces.FirstReference, to);
            else texts[segment] = TextPieces.Reference(to);
        }
        return moved ? encoding.GetBytes(TextPieces.Join(modes, texts)) : c.RawText;
    }

    private byte[] Text(byte[] raw)
    {
        if (!numbers.ContainsKey("variables") || Decoded(raw) is not { } text) return raw;
        string now = VariableCode().Replace(text, m => int.TryParse(m.Groups[1].ValueSpan, out int was) && Get("variables", was) is var to && to != was
            ? $"{m.Value[..3]}{to}]" : m.Value);
        return now == text ? raw : encoding.GetBytes(now);
    }

    private bool Steps(List<MoveStep> steps)
    {
        bool changed = false;
        for (int i = 0; i < steps.Count; i++)
            if (steps[i].HasSwitch && Get("switches", steps[i].A) is var to && to != steps[i].A)
                (steps[i], changed) = (steps[i] with { A = to }, true);
        return changed;
    }

    public EventCommand[] Commands(EventCommand[] list, out bool changed)
    {
        var result = new EventCommand[list.Length];
        changed = false;
        for (int i = 0; i < list.Length; i++)
        {
            result[i] = Command(list[i]);
            changed |= !ReferenceEquals(result[i], list[i]);
        }
        return result;
    }

    public bool Record(ChunkList record, StructDef def)
    {
        bool any = false;
        for (int i = 0; i < record.Count; i++)
        {
            if (def.Field(record[i].Id) is not { } field) continue;
            try { any |= Moved(record, i, field); }
            catch (Exception ex) when (ex is InvalidDataException or IndexOutOfRangeException or ArgumentException) { }
        }
        return any;
    }

    private bool Moved(ChunkList record, int i, FieldDef field)
    {
        var (id, data) = record[i];
        switch (field.Kind)
        {
            case FieldKind.Reference when data.Length > 0 && Group(field.Of) is { } group:
                int was = Ber.ReadInt(data.Span), now = Get(group, was);
                if (now == was) return false;
                record[i] = new Chunk(id, Ber.Bytes(now));
                return true;
            case FieldKind.Equipment or FieldKind.Numbers when Listed(field) is { } listed && numbers.ContainsKey(listed):
                short[] held = LcfIO.Numbers<short>(data);
                bool moved = false;
                for (int at = 0; at < held.Length; at++)
                    if (Get(listed, held[at]) is var to && to != held[at]) (held[at], moved) = ((short)to, true);
                if (moved) record[i] = new Chunk(id, LcfIO.NumberBytes<short>(held));
                return moved;
            case FieldKind.Bits when field.Index == "Actor" && numbers.ContainsKey("actors"):
                if (Allowed(data) is not { } allowed) return false;
                LcfValue.SetNumbers(record, field, allowed);
                return true;
            case FieldKind.Commands:
                var commands = Commands(EventCommand.ReadList(data), out bool changed);
                if (changed) LcfValue.SetCommands(record, field, commands);
                return changed;
            case FieldKind.Struct:
                var inner = LcfIO.ReadStruct(data);
                if (!Record(inner, LcfSchema.Struct(field.Of))) return false;
                record[i] = new Chunk(id, LcfIO.StructBytes(inner));
                return true;
            case FieldKind.Records:
                var rows = LcfIO.ReadArray(data);
                bool row = field.Index == "Actor" && numbers.TryGetValue("actors", out var actors) && Moved(rows, actors);
                foreach (var r in rows.Values) row |= Record(r, LcfSchema.Struct(field.Of));
                if (row) record[i] = new Chunk(id, LcfIO.ArrayBytes(rows));
                return row;
            default: return false;
        }
    }

    public static IEnumerable<EventCommand[]> Lists(ChunkList record, StructDef def)
    {
        foreach (var (id, data) in record)
        {
            if (def.Field(id) is not { } field) continue;
            if (field.Kind == FieldKind.Commands) yield return EventCommand.ReadList(data);
            else if (field.Kind == FieldKind.Struct)
                foreach (var list in Lists(LcfIO.ReadStruct(data), LcfSchema.Struct(field.Of))) yield return list;
            else if (field.Kind == FieldKind.Records)
                foreach (var r in LcfIO.ReadArray(data).Values)
                    foreach (var list in Lists(r, LcfSchema.Struct(field.Of))) yield return list;
        }
    }

    public byte[] MapBytes(byte[] lcf, int id)
    {
        if (numbers.Count == 0) return lcf;
        var map = Map.FromBytes(lcf, "", id, encoding, is2003);
        bool any = false;
        foreach (var ev in map.Events.Values)
        {
            bool changed = false;
            foreach (var page in ev.Pages)
            {
                var was = page.Condition;
                var now = was with
                {
                    SwitchA = Get("switches", was.SwitchA), SwitchB = Get("switches", was.SwitchB),
                    Variable = Get("variables", was.Variable), Item = Get("items", was.Item), Actor = Get("actors", was.Actor),
                };
                if (now != was) (page.Condition, changed) = (now, true);
                var commands = Commands(page.Commands, out bool moved);
                if (moved) (page.Commands, changed) = (commands, true);
                var route = page.Route(encoding);
                if (Steps(route.Steps))
                {
                    page.SetRoute(route, encoding);
                    changed = true;
                }
            }
            if (!changed) continue;
            map.Touch(ev);
            any = true;
        }
        return any ? map.ToBytes() : lcf;
    }

    internal sealed class Unsure(Encoding encoding, bool is2003)
    {
        private const string MapNumbers = "stores map numbers in variables";
        private readonly Dictionary<string, string> _all = [];
        private readonly List<(string Group, int From, int To, string Why)> _ranges = [];
        public HashSet<int> Switches { get; } = [];
        public HashSet<int> Variables { get; } = [];
        public HashSet<int> Strings { get; } = [];

        private HashSet<int>? Numbers(ParamKind kind) => kind switch
        {
            ParamKind.Switch => Switches, ParamKind.Variable => Variables, ParamKind.StringVariable => Strings, _ => null,
        };

        private static string Plural(string group) => group == "strings" ? "string variables" : group;

        public void Add(Unsure other)
        {
            foreach (var (group, why) in other._all) _all.TryAdd(group, why);
            _ranges.AddRange(other._ranges);
            Switches.UnionWith(other.Switches);
            Variables.UnionWith(other.Variables);
            Strings.UnionWith(other.Strings);
        }

        private void Reaches(string group) => _all.TryAdd(group, $"reaches {Plural(group)} through a number held in another variable");

        private static bool Alternative(ParamDef a, ParamDef b) =>
            a.Index == b.Index && a.When.Length == b.When.Length &&
            a.When.Zip(b.When).Count(pair => pair.First.Slot != pair.Second.Slot || !pair.First.Values.AsSpan().SequenceEqual(pair.Second.Values)) == 1;

        private void Together(string group, int from, int to) =>
            _ranges.Add((group, from, to, $"sets {Plural(group)} {from} to {to} together"));

        private void Held(CommandDef def, ParamDef param, EventCommand c, HashSet<int> numbers)
        {
            string group = Group(param.Kind)!;
            int id = param.Read(c.Args);
            numbers.Add(id);
            if (param.Points || param.Through) Reaches(Array.Exists(def.Params, other => other.Kind == ParamKind.StringVariable && Alternative(other, param)) ? "strings" : group);
            else if (param.Writes && param.Run < 0) _all.TryAdd(group, $"sets a block of {Plural(group)} of no fixed size");
            else if (param.Writes && param.Until >= 0 && id > 0) Together(group, id, c.Arg(param.Until));
            else if (param.Writes && param.Run > 1 && id > 0) Together(group, id, id + param.Run - 1);
        }

        private void Worked(ExpressionUses uses)
        {
            Variables.UnionWith(uses.ReadVariables);
            Variables.UnionWith(uses.WriteVariables);
            Switches.UnionWith(uses.ReadSwitches);
            Switches.UnionWith(uses.WriteSwitches);
            foreach (var kind in uses.ByNumber)
                if (Group(kind) is { } group) _all.TryAdd(group, $"reaches {Plural(group)} through a number worked out in an expression");
        }

        public void Scan(EventCommand[] list)
        {
            foreach (var c in list)
            {
                if (CommandForms.Of(c.Code, is2003) is { } def)
                    foreach (var param in def.Params)
                    {
                        if ((param.Only2003 && !is2003) || !param.Used(c.Args)) continue;
                        if (Numbers(param.Kind) is { } numbers) Held(def, param, c, numbers);
                        if (param.Kind == ParamKind.Variable && Array.Exists(def.Params, other => other.Kind == ParamKind.Actor && Alternative(other, param)))
                            _all.TryAdd("actors", "picks actors by a number held in a variable");
                    }
                foreach (var uses in CommandExpressions.Of(c)) Worked(uses);
                switch (c.Code)
                {
                    case Cmd.Switch when c.Arg(0) == 2: _all.TryAdd("switches", "turns switches on and off by a number held in a variable"); break;
                    case Cmd.Switch when c.Arg(0) == 1: Together("switches", c.Arg(1), c.Arg(2)); break;
                    case Cmd.Variable when c.Arg(0) == 2 || c.Arg(4) == 2: Reaches("variables"); break;
                    case Cmd.Variable when c.Arg(0) == 1: Together("variables", c.Arg(1), c.Arg(2)); break;
                    case Cmd.Variable when c.Arg(4) == 6 && c.Arg(6) == 0: _all.TryAdd("map", MapNumbers); break;
                    case Cmd.Item when c.Arg(1) == 1:
                    case Cmd.Equipment when c.Arg(2) == 0 && c.Arg(3) == 1:
                        _all.TryAdd("items", "picks items by a number held in a variable"); break;
                    case Cmd.CloneMapEvent when c.Arg(0) != 0:
                    case Cmd.MemorizeLocation or Cmd.RecallLocation:
                    case Cmd.SetVehicleLocation when c.Arg(1) == 1:
                        _all.TryAdd("map", MapNumbers); break;
                    case var code when Says(code) && NestedCode().IsMatch(c.Text(encoding)):
                        _all.TryAdd("variables", "shows a variable picked by another variable in a message"); break;
                }
            }
        }

        public string? Covers(string group, int id) =>
            _all.GetValueOrDefault(group) ?? _ranges.Find(r => r.Group == group && Math.Min(r.From, r.To) <= id && id <= Math.Max(r.From, r.To)).Why;
    }
}
