namespace Ayumu_Yumeji.Lcf;

internal struct StoredFields(ReadOnlyMemory<byte> data)
{
    private readonly ReadOnlyMemory<byte> _data = data;
    private ChunkList? _all;

    public StoredFields(ChunkList all) : this(ReadOnlyMemory<byte>.Empty) => _all = all;

    public readonly StoredFields Copy() => _all is { } all ? new StoredFields([.. all]) : this;

    public ChunkList All => _all ?? Interlocked.CompareExchange(ref _all, LcfIO.ReadStruct(_data), null) ?? _all!;

    public readonly ReadOnlyMemory<byte>? Get(int id)
    {
        if (_all != null) return _all.Get(id);
        int pos = 0;
        var fields = new StructView(_data, ref pos);
        if (!fields.Has(id)) return null;
        return fields.Get(id);
    }
}
