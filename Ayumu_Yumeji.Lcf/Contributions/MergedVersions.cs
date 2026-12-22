namespace Ayumu_Yumeji.Lcf;

internal sealed class MergedVersions
{
    private readonly string _folder, _database;
    private readonly Dictionary<int, byte[]> _maps = [];
    private readonly Lazy<DatabaseRecords> _records;
    private bool _changed;

    public MergedVersions(string folder)
    {
        (_folder, _database) = (folder, Path.Combine(folder, "RPG_RT.ldb"));
        _records = new(Read);
    }

    private DatabaseRecords Read()
    {
        try
        {
            if (File.Exists(_database)) return DatabaseRecords.Read(File.ReadAllBytes(_database));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or IndexOutOfRangeException or ArgumentException) { }
        return new DatabaseRecords([]);
    }

    private string MapFile(int id) => Path.Combine(_folder, $"Map{id:0000}.lmu");

    public byte[]? Map(int id, string hash) => File.Exists(MapFile(id)) && File.ReadAllBytes(MapFile(id)) is var lcf && DeltaFolder.Hash(lcf) == hash ? lcf : null;

    public ChunkList? Record(DbSection section, int id, string hash) =>
        _records.Value.Get(section, id) is { } record && DeltaFolder.Hash(DeltaFolder.Bytes(section, record)) == hash ? record : null;

    public void Keep(int map, byte[] lcf) => _maps[map] = lcf;

    public void Keep(DbSection section, int id, ChunkList record)
    {
        _records.Value.Put(section, id, record);
        _changed = true;
    }

    public void Write()
    {
        if (_maps.Count == 0 && !_changed) return;
        Directory.CreateDirectory(_folder);
        foreach (var (id, lcf) in _maps) SafeWrite.Update(MapFile(id), lcf);
        if (_changed) SafeWrite.Update(_database, _records.Value.ToBytes());
    }
}
