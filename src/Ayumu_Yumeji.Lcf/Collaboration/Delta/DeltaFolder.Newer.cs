namespace Ayumu_Yumeji.Lcf;

public static partial class DeltaFolder
{
    private static (List<DeltaChange> Own, List<DeltaChange> Newer) Parted(DeltaMetadata before, List<DeltaFile> files, List<DeltaChange> changes, List<MapFingerprint> originals, Game under, Game over)
    {
        var anyCase = StringComparer.OrdinalIgnoreCase;
        var (mine, theirs) = (ByKey(before.Changes), ByKey(before.Newer ?? []));
        var stored = before.Files.DistinctBy(file => file.Path, anyCase).ToDictionary(file => file.Path, anyCase);
        var untouched = Paths(files.Where(file => stored.GetValueOrDefault(file.Path)?.Hash == file.Hash));
        var replaced = Paths(files.Where(IsReplaced));
        if (replaced.Count > 0) replaced.UnionWith(Paths(files.Where(file => !stored.ContainsKey(file.Path))));
        var (own, newer) = (new List<DeltaChange>(), new List<DeltaChange>());
        foreach (var change in changes)
        {
            string key = DeltaMerge.Key(change);
            bool isReplaced = replaced.Contains(change.File);
            var was = theirs.GetValueOrDefault(key) ?? mine.GetValueOrDefault(key);
            string name = was != null && change.Part == DeltaChange.MapPart && !over.Tree.Maps.ContainsKey(change.Id) ? was.Name : change.Name;
            if (was is { InPatch: true }) was = !isReplaced ? null : was.Base == null && change.Base != null ? was with { Base = "" } : was;
            var now = change with { Name = name, Content = change.Content == null ? null : was?.Content ?? change.Content };
            bool isOwn = was == null ? !isReplaced && !IsUnlisted(change) : was.Base == change.Base;
            if (isOwn || change is { Part: DeltaChange.TreePart, Detail: SavedDifferently } || Since(now, was) is not { } since)
            {
                own.Add(now);
                continue;
            }
            if (since.Base != "" || theirs.ContainsKey(key)) newer.Add(since);
            if (change.Part == DeltaChange.MapPart) originals.RemoveAll(print => print.Map == change.Id);
            if (since.Base != DeltaMerge.HashOf(over, change, change.Id)) own.Add(since.Kind == DeltaKind.Changed ? since with { Detail = change.Detail } : since);
        }
        var (paths, differing) = (Paths(files), changes.Select(DeltaMerge.Key).ToHashSet(anyCase));
        newer.AddRange(ByKey(theirs.Values.Concat(mine.Values)).Where(entry => paths.Contains(entry.Value.File) && !differing.Contains(entry.Key) && HasMoved(entry.Value))
            .Select(entry => entry.Value with { Kind = KindOf(entry.Value.Base, DeltaMerge.HashOf(over, entry.Value, entry.Value.Id)), InPatch = true }));
        return (own, newer);

        HashSet<string> Paths(IEnumerable<DeltaFile> of) => of.Select(file => file.Path).ToHashSet(anyCase);

        Dictionary<string, DeltaChange> ByKey(IEnumerable<DeltaChange> listed) => listed.DistinctBy(DeltaMerge.Key, anyCase).ToDictionary(DeltaMerge.Key, anyCase);

        bool HasMoved(DeltaChange change) => DeltaMerge.HashOf(under, change, change.Id) != change.Base;

        bool IsReplaced(DeltaFile file) => stored.GetValueOrDefault(file.Path) is { } was &&
            (was.Under != null ? was.Under != file.Under : ChangesIn(file, mine.Values).Any(HasMoved) || ChangesIn(file, changes).Any(change => change.Kind != DeltaKind.Changed && IsUnlisted(change)));

        IEnumerable<DeltaChange> ChangesIn(DeltaFile file, IEnumerable<DeltaChange> listed) => listed.Where(change => anyCase.Equals(change.File, file.Path));

        bool IsUnlisted(DeltaChange change) =>
            untouched.Contains(change.File) && stored[change.File].Under == null && mine.GetValueOrDefault(DeltaMerge.Key(change))?.File is null or "" && !IsEntryOfNewMap(change);

        bool IsEntryOfNewMap(DeltaChange change) => change is { Part: DeltaChange.TreePart, Kind: DeltaKind.Added } &&
            mine.GetValueOrDefault(DeltaMerge.Key(change with { Part = DeltaChange.MapPart })) is { Kind: DeltaKind.Added };

        DeltaChange? Since(DeltaChange change, DeltaChange? was)
        {
            byte[]? now = Bytes(over, change, change.Id);
            string? hash = now == null ? null : Hash(now), made = was != null ? was.Base : replaced.Contains(change.File) && untouched.Contains(change.File) ? hash : change.Base == null ? null : "";
            byte[]? original = made == hash ? now : was == null ? null : StoredOriginal.Of(was, over);
            if (made == change.Base || IsSame(under, change, original)) return null;
            bool holds = original != null && change.Part is not (DeltaChange.TreePart or DeltaChange.FilePart);
            return change with
            {
                Kind = KindOf(made, hash), Detail = made == null ? was?.Detail ?? "" : "", Base = made, Original = holds ? StoredOriginal.Pack(original!, []) : null
            };
        }
    }

    private static DeltaKind KindOf(string? was, string? now) => was == null ? DeltaKind.Added : now == null ? DeltaKind.Removed : DeltaKind.Changed;

    private static bool IsSame(Game game, DeltaChange change, byte[]? original) =>
        Plain(game, change, original) is { } plain && plain == Plain(game, change, Bytes(game, change, change.Id));

    private static string? Plain(Game game, DeltaChange change, byte[]? contents) => contents == null ? null : LcfIO.Readable(() =>
        change.Section is { } section ? Plain(section, LcfIO.ReadStruct(contents), game.Database.Is2003)
        : change.Part == DeltaChange.MapPart ? MapOriginal.Of(Map.FromBytes(contents, "", change.Id, game.Encoding, game.Database.Is2003)).Plain : null);

    internal static string Plain(DbSection section, ChunkList record, bool is2003) => Hash(LcfIO.StructBytes(RecordFields.Plain(section, record, is2003)));
}
