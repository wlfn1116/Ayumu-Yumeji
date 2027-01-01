using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Ayumu_Yumeji.Lcf;

[JsonSerializable(typeof(DeltaMetadata))]
[JsonSourceGenerationOptions(WriteIndented = true, UseStringEnumConverter = true)]
internal sealed partial class DeltaJson : JsonSerializerContext { }

public static partial class DeltaFolder
{
    public const string MetadataFile = "collaboration.json";
    public const string UsedWithoutName = "used without a name", Named = "named", SavedDifferently = "saved differently";

    private static readonly string[] GameFolders =
        ["Backdrop", "Battle", "Battle2", "BattleCharSet", "BattleWeapon", "CharSet", "ChipSet", "FaceSet", "Frame", "GameOver", "Language",
         "Monster", "Movie", "Music", "Panorama", "Picture", "Sound", "System", "System2", "Title"];
    private static readonly string[] SystemFiles = ["Thumbs.db", "desktop.ini"];
    private static (string Key, GameIndex Index)? _base;

    public static List<string> Files(string delta) =>
        [.. Directory.EnumerateFiles(delta, "*", SearchOption.AllDirectories)
            .Where(f => !SafeWrite.IsKept(f))
            .Select(f => OnDisk.Shared(Path.GetRelativePath(delta, f)))
            .Where(f => !IsForeign(f) && !Game.IsSave(f) && !string.Equals(f, MetadataFile, StringComparison.OrdinalIgnoreCase) && !string.Equals(f, ProjectFile.Name, StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.OrdinalIgnoreCase)];

    internal static bool IsForeign(string file) =>
        file.Split('\\') is [.. var folders, var name] &&
        (name.LastIndexOf('.') == 0 || SystemFiles.Contains(name, StringComparer.OrdinalIgnoreCase) || Array.Exists(folders, folder => folder.StartsWith('.') || folder == "__MACOSX" || MergeRollback.IsBefore(folder)));

    public static bool Overlaps(string folder, string other) =>
        OnDisk.Within(folder, other) || OnDisk.Within(other, folder);

    public static bool SameFolder(string folder, string other) => string.Equals(Full(folder), Full(other), OnDisk.PathCase);

    private static string Full(string folder) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar;

    public static bool Fits(string folder)
    {
        var names = Directory.EnumerateFileSystemEntries(folder).Select(entry => Path.GetFileName(entry)).Where(name => !IsForeign(name)).ToList();
        return names.Count == 0 || names.Exists(name => string.Equals(name, MetadataFile, StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("RPG_RT.", StringComparison.OrdinalIgnoreCase) || name.StartsWith("EASY_RT.", StringComparison.OrdinalIgnoreCase) ||
            Game.MapFileName().IsMatch(name) || GameFolders.Contains(name, StringComparer.OrdinalIgnoreCase));
    }

    internal static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes))[..16];

    internal static string? FileHash(string? path) => path != null && File.Exists(path) ? Hash(File.ReadAllBytes(path)) : null;

    internal static bool Is(string file, string path) => string.Equals(file, Path.GetFileName(path), StringComparison.OrdinalIgnoreCase);

    internal static List<DeltaChange> Compare(Game under, Game over, DeltaFiles files, bool uses, List<MapFingerprint>? originals = null, DeltaMetadata? before = null, CancellationToken cancel = default)
    {
        var changes = new List<DeltaChange>();
        foreach (string file in files.Changed)
        {
            cancel.ThrowIfCancellationRequested();
            string? mine = under.FileOf(file);
            if (Is(file, over.Database.File.Path)) changes.AddRange(Database(file, under, over));
            else if (Is(file, over.Tree.File.Path)) changes.AddRange(Tree(file, under, over));
            else if (Game.MapFileName().Match(file) is { Success: true } m)
            {
                if (MapChange(file, int.Parse(m.Groups[1].Value), under, over, originals) is { } change) changes.Add(change);
            }
            else changes.Add(new DeltaChange(file, DeltaChange.FilePart, 0, mine != null ? DeltaKind.Changed : DeltaKind.Added, "", "", FileHash(mine)));
        }
        if (uses && changes.Count > 0) Uses(under, over, changes, before, cancel);
        return changes;
    }

    internal static void DropEntriesOfNewMaps(Game under, List<DeltaChange> changes, List<DeltaChange>? newer = null)
    {
        var maps = changes.Where(c => c.Part == DeltaChange.MapPart && c.Kind == DeltaKind.Added).Select(c => c.Id).ToHashSet();
        changes.RemoveAll(IsEntry);
        newer?.RemoveAll(IsEntry);

        bool IsEntry(DeltaChange change) => change.Part == DeltaChange.TreePart && maps.Contains(change.Id) && !under.Tree.Maps.ContainsKey(change.Id);
    }

    private static readonly Lock Cached = new(), Storing = new();

    internal static GameIndex BaseIndex(Game under, CancellationToken cancel)
    {
        string maps = string.Join('|', under.MapFiles.OrderBy(map => map.Key).Select(map => $"{map.Key} {FileStamp.Of(map.Value)}"));
        string key = $"{Path.GetFullPath(under.Folder)}|{under.Database.File.Stamp}|{under.Tree.File.Stamp}|{Hash(Encoding.UTF8.GetBytes(maps))}";
        lock (Cached)
            if (_base is { } kept && kept.Key == key) return kept.Index;
        var index = GameIndex.Build(GameSnapshot.Take(under), cancel: cancel);
        lock (Cached) _base = (key, index);
        return index;
    }

    public static void Forget()
    {
        lock (Cached) _base = null;
    }

    private static void Uses(Game under, Game over, List<DeltaChange> changes, DeltaMetadata? before, CancellationToken cancel)
    {
        var known = (before?.Newer ?? []).FindAll(change => change.InPatch).Concat(before?.Changes ?? []).ToList();
        var mine = known.Where(change => change.InPatch || change.Kind != DeltaKind.Added || DeltaMerge.SharesName(over, under, change)).Select(change => (change.Part, change.Id)).ToHashSet();
        var first = BaseIndex(under, cancel);
        var maps = new List<Map>();
        foreach (var change in changes.Where(c => c.Part == DeltaChange.MapPart))
            try { maps.Add(over.LoadMap(change.Id)); }
            catch (Exception ex) when (LcfIO.Failed(ex)) { }
        var after = GameIndex.Of(maps, over.Database.CommonEvents, over.Encoding, over.Database.Is2003, over.Database.Raw.Get(DbSections.Troops.Chunk));
        foreach (var (section, used, was) in new (DbSection, ICollection<int>, ICollection<int>)[]
                 {
                     (DbSections.Switches, Switches(after, over), Switches(first, under)), (DbSections.Variables, after.Variables.Keys, first.Variables.Keys),
                     (DbSections.StringVariables, after.Strings.Keys, first.Strings.Keys),
                 })
        {
            var made = known.Where(change => change.Part == section.Key && change.Kind == DeltaKind.Added && change.Detail != Named).Select(change => change.Id).ToHashSet();
            bool IsNew(int id) => !was.Contains(id) || made.Contains(id) && !Users(first, under, section, id).Any(mine.Contains);
            for (int i = 0; i < changes.Count; i++)
                if (changes[i] is { Kind: DeltaKind.Added } change && change.Part == section.Key && !IsNew(change.Id)) changes[i] = change with { Detail = Named };
            foreach (int id in used.Where(id => id > 0 && IsNew(id)).Order())
                if (Record(section, over.Database, id) == null && !changes.Exists(c => c.Part == section.Key && c.Id == id))
                    changes.Add(new DeltaChange("", section.Key, id, DeltaKind.Added, "", UsedWithoutName, null));
        }
    }

    private static IEnumerable<(string Part, int Id)> Users(GameIndex index, Game game, DbSection section, int id) =>
        index.Uses(section, id).Select(use => use.At.Map > 0 ? (DeltaChange.MapPart, use.At.Map) : ((use.At.InBattle ? DbSections.Troops : DbSections.CommonEvents).Key, use.At.Event))
            .Concat(RecordUses.Switches(game.Database).Where(use => section == DbSections.Switches && use.Switch == id).Select(use => (use.By.Section.Key, use.By.Id)));

    private static HashSet<int> Switches(GameIndex index, Game game) => [.. index.Switches.Keys, .. RecordUses.Switches(game.Database).Select(use => use.Switch)];

    internal static bool HasMap(Game game, int id) =>
        game.MapFiles.TryGetValue(id, out string? path) && File.Exists(path) && (game.Tree.Maps.TryGetValue(id, out var node) ? !node.IsArea : !game.IsBaseFile(path));

    internal static byte[]? MapBytes(Game game, int id) => HasMap(game, id) ? game.ReadMapBytes(id) : null;

    private static DeltaChange? MapChange(string file, int id, Game under, Game over, List<MapFingerprint>? originals)
    {
        string name = over.Tree.Name(id) is { Length: > 0 } named ? named : under.Tree.Name(id);
        if (MapBytes(under, id) is not { } was) return new DeltaChange(file, DeltaChange.MapPart, id, DeltaKind.Added, name, "", null);
        string detail;
        try
        {
            var (before, after) = (under.LoadMap(id), over.LoadMap(id));
            detail = string.Join(", ", GameCompare.MapChanges(before, after, under.Database.ChipsetName, over.Database.ChipsetName));
            if (detail.Length == 0) return null;
            originals?.Add(MapFingerprint.Of(before, after));
        }
        catch (Exception ex) when (LcfIO.Failed(ex)) { detail = SavedDifferently; }
        return new DeltaChange(file, DeltaChange.MapPart, id, DeltaKind.Changed, name, detail, Hash(was));
    }

    internal static ChunkList? Record(Game game, DbSection section, int id) =>
        section.IsTable ? game.Database.Table(section).GetValueOrDefault(id) : game.Database.Single(section);

    internal static byte[]? Record(DbSection section, Database database, int id) =>
        database.Table(section).TryGetValue(id, out var record) ? Record(section, record, database.Is2003) : null;

    internal static byte[]? Record(DbSection section, ChunkList record, bool is2003) => RecordFields.IsBlank(section, record, is2003) ? null : LcfIO.StructBytes(record);

    private static MergeContext BaseContext(Game under, Game over) => new(Words.TheDelta, over.Encoding, over.Database.Is2003)
    {
        Ours = "the base game", NameOf = (table, id) => over.NameOf(table, id) is { Length: > 0 } name ? name : under.NameOf(table, id),
    };

    public static ItemMerge? Between(Game under, Game over, DeltaChange change) =>
        change.Section is not { } section ? MapMerge.Between(under, over, change.Id, _ => BaseContext(under, over))
        : Record(under, section, change.Id) is { } was && Record(over, section, change.Id) is { } now ? RecordMerge.Between(section, was, now, BaseContext(under, over)) : null;

    internal static string? Told(Game under, Game over, DeltaChange change) => change switch
    {
        { Part: DeltaChange.MapPart } => LcfIO.Readable(() => string.Join(", ", GameCompare.MapChanges(under.LoadMap(change.Id), over.LoadMap(change.Id), under.Database.ChipsetName, over.Database.ChipsetName))),
        { Part: DeltaChange.StartPart } => StartFields(under.Tree, over.Tree),
        { Part: DeltaChange.TreePart } when under.Tree.Maps.ContainsKey(change.Id) && over.Tree.Maps.ContainsKey(change.Id) => NodeFields(under, over, change.Id),
        { Section: { } section } when Record(under, section, change.Id) is { } was && Record(over, section, change.Id) is { } now => RecordMerge.Told(section, was, now, BaseContext(under, over)),
        _ => null,
    };

    private static IEnumerable<DeltaChange> Database(string file, Game before, Game after)
    {
        var (under, over, context) = (before.Database, after.Database, BaseContext(before, after));
        under.RequireWhole();
        over.RequireWhole();
        foreach (var section in DbSections.All)
        {
            if (section.Only2003 && !over.Is2003) continue;
            if (!section.IsTable)
            {
                var (was, now) = (under.Single(section), over.Single(section));
                if (!RecordFields.Same(section, was, now, over.Is2003))
                    yield return new DeltaChange(file, section.Key, 0, DeltaKind.Changed, "", RecordMerge.Told(section, was, now, context), Hash(Bytes(section, was)));
                continue;
            }
            var (old, made) = (under.Table(section), over.Table(section));
            foreach (int id in old.Keys.Union(made.Keys).Order())
            {
                byte[]? b = Record(section, under, id), d = Record(section, over, id);
                if (KindOf(b, d) is not { } kind || kind == DeltaKind.Changed && RecordFields.Same(section, old[id], made[id], over.Is2003)) continue;
                string name = (d == null ? under : over).Name(section, id);
                string detail = kind == DeltaKind.Changed ? RecordMerge.Told(section, old[id], made[id], context) : "";
                yield return new DeltaChange(file, section.Key, id, kind, name, detail, b == null ? null : Hash(b));
            }
        }
    }

    private static DeltaKind? KindOf(byte[]? was, byte[]? now) =>
        was == null ? now == null ? null : DeltaKind.Added : now == null ? DeltaKind.Removed : was.AsSpan().SequenceEqual(now) ? null : DeltaKind.Changed;

    internal static byte[] Bytes(DbSection section, ChunkList record) => LcfIO.StructBytes(section == DbSections.System ? record.Except([RecordFields.SaveCount]) : record);

    internal static byte[]? Bytes(Game game, DeltaChange change, int id)
    {
        if (change.Section is { } section) return section.IsTable ? Record(section, game.Database, id) : Bytes(section, game.Database.Single(section));
        return change.Part switch
        {
            DeltaChange.TreePart => Node(game.Tree, id),
            DeltaChange.StartPart => Bytes(Starts(game.Tree)),
            DeltaChange.MapPart => MapBytes(game, id),
            _ => game.FileOf(FileFor(change.File, id)) is { } path ? File.ReadAllBytes(path) : null,
        };
    }

    [GeneratedRegex(@"^(languages?\\[^\\]+\\map)([0-9]{4})(\.po)$", RegexOptions.IgnoreCase)]
    private static partial Regex MapTranslation();

    internal static int TranslatedMap(DeltaChange change) =>
        change.Part == DeltaChange.FilePart && MapTranslation().Match(change.File) is { Success: true } m ? int.Parse(m.Groups[2].Value) : 0;

    internal static string FileFor(string file, int map) => map == 0 ? file : MapTranslation().Replace(file, $"${{1}}{map:0000}$3");

    private static readonly int[] EditorOnly = [3, 5, 6, 7];

    internal static byte[]? Node(MapTree tree, int id) => tree.Maps.TryGetValue(id, out var info) ? Node(info.Raw) : null;

    internal static byte[] Node(ChunkList raw)
    {
        var node = new ChunkList(raw);
        node.RemoveAll(chunk => EditorOnly.Contains(chunk.Id));
        return LcfIO.StructBytes(node);
    }

    internal static IEnumerable<int> Starting => Enumerable.Range(0, MapTree.VehicleNames.Length + 1);

    internal static string[] Starts(MapTree tree) => [.. Starting.Select(who => tree.StartOf(who).ToString())];

    internal static string StartName(int who) => who == 0 ? "Player" : MapTree.VehicleNames[who - 1];

    internal static string[] Starts(byte[] stored) => Encoding.ASCII.GetString(stored).Split(';');

    internal static byte[] Bytes(string[] starts) => Encoding.ASCII.GetBytes(string.Join(';', starts));

    internal static string? ContentHash(Game game, int map) => MapBytes(game, map) is { } lcf ? Hash(lcf) : null;

    private static IEnumerable<DeltaChange> Tree(string file, Game before, Game after)
    {
        var (under, over) = (before.Tree, after.Tree);
        foreach (int id in under.Maps.Keys.Union(over.Maps.Keys).Where(id => id != 0).Order())
        {
            byte[]? b = Node(under, id), d = Node(over, id);
            if (KindOf(b, d) is not { } kind) continue;
            string name = (d == null ? under : over).Name(id);
            yield return new DeltaChange(file, DeltaChange.TreePart, id, kind, name, kind == DeltaKind.Changed ? NodeFields(before, after, id) : "",
                                         b == null ? null : Hash(b), d == null || over.Maps[id].IsArea ? ContentHash(before, id) : null);
        }
        if (!Starts(under).SequenceEqual(Starts(over)))
            yield return new DeltaChange(file, DeltaChange.StartPart, 0, DeltaKind.Changed, "", StartFields(under, over), Hash(Bytes(Starts(under))));
    }

    internal static string StartFields(MapTree under, MapTree over, Func<int, (int Map, int X, int Y)>? after = null)
    {
        after ??= over.StartOf;
        return string.Join(", ", Starting.Where(who => under.StartOf(who) != after(who))
            .Select(who => Words.Changed(StartName(who), Spot(under, who, under.StartOf(who)), Spot(over, who, after(who)))));

        static string Spot(MapTree tree, int who, (int Map, int X, int Y) at) => at.Map > 0 ? $"{Words.Numbered(at.Map, tree.Name(tree.StartOf(who).Map))} at {at.X}, {at.Y}" : "";
    }

    internal static string NodeFields(Game under, Game over, int id, int? here = null, int? parent = null, bool named = true)
    {
        var (was, now) = (under.Tree.Maps[here ?? id], over.Tree.Maps[id]);
        var said = new List<string>();
        Say("Name", named && was.Name != now.Name, was.Name, now.Name);
        Say("Place in the tree", was.Parent != (parent ?? now.Parent), Under(under, was), Under(over, now));
        Say("Encounters", !was.Encounters.SequenceEqual(now.Encounters), Troops(under, was), Troops(over, now));
        Say("Encounter rate", was.EncounterSteps != now.EncounterSteps, $"{was.EncounterSteps}", $"{now.EncounterSteps}");
        Say("BGM", (was.MusicType, was.Bgm) != (now.MusicType, now.Bgm), Music(was, now), Music(now, was));
        Say("Battle background", (was.BackgroundType, was.Background) != (now.BackgroundType, now.Background), Picked(MapText.BackgroundTypes, was.BackgroundType, was.Background),
            Picked(MapText.BackgroundTypes, now.BackgroundType, now.Background));
        foreach (var (name, of) in new (string, Func<MapInfo, int>)[] { ("Teleport", info => info.Teleport), ("Escape", info => info.Escape), ("Save", info => info.Save) })
            Say(name, of(was) != of(now), Words.Named(MapText.Access, of(was)), Words.Named(MapText.Access, of(now)));
        Say("Area", was.Area != now.Area, Corners(was), Corners(now));
        return said.Count > 0 ? string.Join(", ", said) : SavedDifferently;

        void Say(string name, bool differs, string before, string after)
        {
            if (differs) said.Add(Words.Changed(name, before, after));
        }

        static string Under(Game game, MapInfo info) => info.Parent > 0 ? $"under {Words.Numbered(info.Parent, game.Tree.Name(info.Parent))}" : "at the top";

        static string Troops(Game game, MapInfo info) => Words.Listed(info.Encounters.Select(troop => Words.Numbered(troop, game.Database.Name(DbSections.Troops, troop))), 3);

        static string Picked(string[] types, int type, string file) => type == 2 ? file : Words.Named(types, type);

        static string How(Sound bgm) => $"{(bgm.FadeIn != 0 ? $", fade in {bgm.FadeIn} ms" : "")}, volume {bgm.Volume}, tempo {bgm.Tempo}, balance {bgm.Balance}";

        static string Music(MapInfo info, MapInfo other) =>
            Picked(MapText.MusicTypes, info.MusicType, info.Music) + (info.MusicType == 2 && (info.MusicType, info.Music) == (other.MusicType, other.Music) ? How(info.Bgm) : "");

        static string Corners(MapInfo info) => $"{info.Area.Left}, {info.Area.Top} to {info.Area.Right}, {info.Area.Bottom}";
    }

    public static DeltaMetadata Describe(Game under, Game over, string? collaborator = null, DeltaMetadata? before = null, CancellationToken cancel = default)
    {
        string delta = over.Delta ?? throw new ArgumentException($"The game has no {Words.Delta} folder.");
        before ??= Listed(delta);
        var compared = DeltaFiles.Read(under.Layers, delta, cancel: cancel);
        var differing = compared.Changed.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var files = new List<DeltaFile>();
        foreach (string file in Files(delta))
        {
            cancel.ThrowIfCancellationRequested();
            if (FileHash(OnDisk.Place(delta, file)) is { } hash) files.Add(new DeltaFile(file, hash, differing.Contains(file) ? FileHash(under.FileOf(file)) ?? "" : hash));
        }
        var originals = new List<MapFingerprint>();
        var changes = Compare(under, over, compared, uses: true, originals, before, cancel);
        var newer = new List<DeltaChange>();
        if (before != null) (changes, newer) = Parted(before, files, changes, originals, under, over);
        DropEntriesOfNewMaps(under, changes, newer);
        Parallel.For(0, changes.Count, Workers.Options(cancel), at => changes[at] = Packed(changes[at]));
        return new DeltaMetadata(1, before?.Id ?? Guid.NewGuid().ToString("N"), under.Title, files, changes, collaborator,
                                 Originals: originals.Count > 0 ? originals : null, Newer: newer.Count > 0 ? newer : null);

        DeltaChange Packed(DeltaChange change) => change.HoldsOriginal && Bytes(under, change, change.Id) is { } was && Hash(was) == change.Base
            ? change with { Original = StoredOriginal.Pack(was, Bytes(over, change, change.Id) ?? []) } : change;
    }

    public static void Write(string delta, DeltaMetadata metadata, CancellationToken cancel = default) =>
        Store(delta, was => metadata with
        {
            Id = was?.Id ?? metadata.Id,
            Project = was?.Project,
            Collaborator = (metadata.Collaborator ?? was?.Collaborator) is { Length: > 0 } name ? name : null
        }, cancel);

    public static void WriteProject(string delta, ProjectData? project, string game) =>
        Store(delta, was => (was ?? new DeltaMetadata(1, Guid.NewGuid().ToString("N"), game, [], [])) with { Project = project });

    private static void Store(string delta, Func<DeltaMetadata?, DeltaMetadata> change, CancellationToken cancel = default)
    {
        lock (Storing)
        {
            cancel.ThrowIfCancellationRequested();
            DeltaMetadata? was;
            try { was = Stored(delta); }
            catch (JsonException) { throw new IOException($"{MetadataFile} is damaged or from a newer version, so it was left as it is."); }
            SafeWrite.Update(Path.Combine(delta, MetadataFile), JsonSerializer.SerializeToUtf8Bytes(change(was), DeltaJson.Default.DeltaMetadata));
        }
    }

    public static DeltaMetadata? Read(string delta)
    {
        try { return Stored(delta); }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }

    private static DeltaMetadata? Listed(string delta)
    {
        try { return Stored(delta); }
        catch (JsonException) { return null; }
    }

    internal static ProjectData? Project(string delta) => Stored(delta)?.Project;

    internal static bool HasProject(string delta)
    {
        try { return Project(delta) != null; }
        catch (JsonException) { return true; }
    }

    private static DeltaMetadata? Stored(string delta)
    {
        string path = Path.Combine(delta, MetadataFile);
        if (!File.Exists(path)) return null;
        using var stored = File.OpenRead(path);
        return Sound(JsonSerializer.Deserialize(stored, DeltaJson.Default.DeltaMetadata)) ?? throw new JsonException();
    }

    private static DeltaMetadata? Sound(DeltaMetadata? metadata)
    {
        bool sound = metadata is { Format: 1, Id: not null, Game: not null, Files: not null, Changes: not null } &&
                     metadata.Files.TrueForAll(file => file is { Path: not null }) &&
                     metadata.Changes.Concat(metadata.Newer ?? []).All(change => change is { File: not null, Part: not null, Name: not null, Detail: not null });
        return !sound ? null : metadata! with
        {
            Files = [.. metadata.Files!.Select(file => file with { Path = OnDisk.Shared(file.Path) }).Where(file => file.Hash != null && !IsForeign(file.Path))],
            Changes = Shared(metadata.Changes!),
            Originals = metadata.Originals?.FindAll(MapFingerprint.IsSound),
            Newer = metadata.Newer is { } newer ? Shared(newer) : null,
        };

        static List<DeltaChange> Shared(List<DeltaChange> changes) =>
            [.. changes.Select(change => change with { File = OnDisk.Shared(change.File) }).Where(change => !IsForeign(change.File)).DistinctBy(change => (change.File, change.Part, change.Id))];
    }
}
