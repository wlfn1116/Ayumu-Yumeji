using System.Collections.Concurrent;
using System.Xml;

namespace Ayumu_Yumeji.Lcf;

internal sealed class Originals(Game game, Game? under, Game over, IReadOnlyList<MapFingerprint>? prints)
{
    private readonly Dictionary<(DbSection Section, int Id), ChunkList> _records = [];
    private readonly ConcurrentDictionary<int, byte[]?> _maps = new();
    private readonly Dictionary<int, MapFingerprint> _prints = (prints ?? []).DistinctBy(print => print.Map).ToDictionary(print => print.Map);

    public void Find(IEnumerable<DeltaChange> records)
    {
        if (under != null) return;
        var missing = new List<DeltaChange>();
        foreach (var change in records)
            if (Stored(change) is { } was && LcfIO.Readable(() => LcfIO.ReadStruct(was)) is { } record) _records[(change.Section!, change.Id)] = record;
            else missing.Add(change);
        foreach (string path in Versions(game.Database.File.Name))
        {
            if (missing.Count == 0) return;
            if (Read(path, LcfPart.Database) is { } lcf && LcfIO.Readable(() => DatabaseRecords.Read(lcf)) is { } database)
                missing.RemoveAll(change => LcfIO.Readable(() => database.Get(change.Section!, change.Id)) is { } was && Is(change, was) &&
                                            _records.TryAdd((change.Section!, change.Id), was));
        }
    }

    public ChunkList? Record(DeltaChange change, ChunkList here) =>
        under != null ? DeltaFolder.Record(under, change.Section!, change.Id) : _records.GetValueOrDefault((change.Section!, change.Id)) ?? (Is(change, here) ? here : null);

    public MapOriginal? Map(DeltaChange change, Map made) => LcfIO.Readable(() =>
        _maps.GetOrAdd(change.Id, _ => MapFile(change)) is { } lcf ? MapOriginal.Of(Lcf.Map.FromBytes(lcf, "", change.Id, game.Encoding, game.Database.Is2003))
        : _prints.TryGetValue(change.Id, out var print) ? MapOriginal.Of(print, made, game.Encoding, game.Database.Is2003) : null);

    public string[]? Starts(DeltaChange change) =>
        under != null ? DeltaFolder.Starts(under.Tree) : Stored(change) is { } was ? DeltaFolder.Starts(was) : null;

    private byte[]? MapFile(DeltaChange change) =>
        under != null ? DeltaFolder.MapBytes(under, change.Id)
            : Stored(change) ?? Versions(game.FileNameOf(change.Id)).Select(path => Read(path, LcfPart.Map)).FirstOrDefault(lcf => lcf != null && Is(change, lcf));

    private byte[]? Stored(DeltaChange change) =>
        change.Original is { } packed && StoredOriginal.Unpack(packed, DeltaFolder.Bytes(over, change, change.Id) ?? []) is { } was && Is(change, was) ? was : null;

    private static bool Is(DeltaChange change, ChunkList record) => Is(change, DeltaFolder.Bytes(change.Section!, record));

    private static bool Is(DeltaChange change, byte[] was) => DeltaFolder.Hash(was) == change.Base;

    private IEnumerable<string> Versions(string file)
    {
        foreach (string layer in game.Layers.Where(Directory.Exists))
        {
            string path = OnDisk.Place(layer, file);
            if (layer != game.Layers[0] && File.Exists(path)) yield return path;
            foreach (string backup in SafeWrite.Backups(path)) yield return backup;
        }
    }

    private byte[]? Read(string path, LcfPart part)
    {
        try { return ProjectFiles.Lcf(SafeWrite.BackedUp(path) ?? path, File.ReadAllBytes(path), part, game.Encoding, game.Database.Is2003); }
        catch (Exception ex) when (LcfIO.Failed(ex) || ex is XmlException) { return null; }
    }
}
