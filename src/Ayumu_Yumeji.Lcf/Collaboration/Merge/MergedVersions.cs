namespace Ayumu_Yumeji.Lcf;

internal sealed class MergedVersions
{
    private readonly string _folder, _database;
    private readonly Dictionary<int, byte[]> _maps = [];
    private readonly List<(DbSection Section, int Id, ChunkList Record)> _kept = [];
    private readonly Lazy<DatabaseRecords> _records;

    public MergedVersions(string folder)
    {
        (_folder, _database) = (folder, Path.Combine(folder, "RPG_RT.ldb"));
        _records = new(() => LcfIO.Readable(Stored) ?? new DatabaseRecords([]));
    }

    private DatabaseRecords Stored() =>
        File.Exists(_database) && File.ReadAllBytes(_database) is var lcf ? LcfIO.Readable(() => DatabaseRecords.Read(lcf)) ?? new DatabaseRecords([]) : new DatabaseRecords([]);

    private string MapFile(int id) => Path.Combine(_folder, $"Map{id:0000}.lmu");

    public byte[]? Map(int id, string hash) => File.Exists(MapFile(id)) && File.ReadAllBytes(MapFile(id)) is var lcf && DeltaFolder.Hash(lcf) == hash ? lcf : null;

    public ChunkList? Record(DbSection section, int id, string hash) =>
        _records.Value.Get(section, id) is { } record && DeltaFolder.Hash(DeltaFolder.Bytes(section, record)) == hash ? record : null;

    public void Keep(int map, byte[] lcf) => _maps[map] = lcf;

    public void Keep(DbSection section, int id, ChunkList record) => _kept.Add((section, id, record));

    public void Write()
    {
        if (_maps.Count == 0 && _kept.Count == 0) return;
        Directory.CreateDirectory(_folder);
        foreach (var (id, lcf) in _maps) SafeWrite.Update(MapFile(id), lcf);
        if (_kept.Count == 0) return;
        var records = Stored();
        foreach (var (section, id, record) in _kept) records.Put(section, id, record);
        SafeWrite.Update(_database, records.ToBytes());
    }
}
