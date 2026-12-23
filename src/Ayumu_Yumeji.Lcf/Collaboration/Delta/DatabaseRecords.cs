using System.Collections.Concurrent;

namespace Ayumu_Yumeji.Lcf;

internal sealed class DatabaseRecords(ChunkList top)
{
    private const string Header = "LcfDataBase";

    private readonly ConcurrentDictionary<DbSection, SortedDictionary<int, ChunkList>> _tables = new();

    public static DatabaseRecords Read(byte[] lcf) => new(LcfFile.Read(lcf, Header, "").Top);

    private SortedDictionary<int, ChunkList> Table(DbSection section) => _tables.GetOrAdd(section, of => LcfIO.ReadArray(top.Get(of.Chunk)));

    public ChunkList? Get(DbSection section, int id) =>
        section.IsTable ? Table(section).GetValueOrDefault(id) : top.Get(section.Chunk) is { } single ? LcfIO.ReadStruct(single) : null;

    public void Put(DbSection section, int id, ChunkList record)
    {
        if (section.IsTable) Table(section)[id] = record;
        else top.Set(section.Chunk, LcfIO.StructBytes(record));
    }

    public byte[] ToBytes()
    {
        foreach (var (section, table) in _tables) top.Set(section.Chunk, LcfIO.ArrayBytes(table));
        using var lcf = new MemoryStream();
        LcfIO.WriteHeader(lcf, Header);
        LcfIO.WriteStruct(lcf, top);
        return lcf.ToArray();
    }
}
