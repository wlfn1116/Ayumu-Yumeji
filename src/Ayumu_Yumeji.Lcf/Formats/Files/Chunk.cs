using System.Text;

namespace Ayumu_Yumeji.Lcf;

public readonly record struct Chunk(int Id, ReadOnlyMemory<byte> Data);

public sealed class ChunkList : List<Chunk>
{
    public ChunkList() { }
    public ChunkList(int capacity) : base(capacity) { }
    public ChunkList(IEnumerable<Chunk> chunks) : base(chunks) { }

    public ReadOnlyMemory<byte>? Get(int id)
    {
        for (int i = Count - 1; i >= 0; i--)
            if (this[i].Id == id) return this[i].Data;
        return null;
    }

    public bool Has(int id) => Get(id) != null;

    public int Int(int id, int fallback = 0) => Get(id) is { Length: > 0 } d ? Ber.ReadInt(d.Span) : fallback;

    public bool Flag(int id, bool fallback = false) => Int(id, fallback ? 1 : 0) != 0;

    internal void RequireNumbers(params ReadOnlySpan<int> ids)
    {
        foreach (int id in ids) Int(id);
    }

    public string Str(int id, Encoding encoding) => Get(id) is { } d ? encoding.GetString(d.Span) : "";

    public void Set(int id, ReadOnlyMemory<byte> data)
    {
        for (int i = Count - 1; i >= 0; i--)
            if (this[i].Id == id)
            {
                this[i] = new Chunk(id, data);
                return;
            }
        int at = Count;
        for (int i = 0; i < Count; i++)
            if (this[i].Id > id)
            {
                at = i;
                break;
            }
        Insert(at, new Chunk(id, data));
    }

    public void Set(int id, byte[] data) => Set(id, (ReadOnlyMemory<byte>)data);

    public void SetInt(int id, int value) => Set(id, Ber.Bytes(value));

    public void Drop(int id) => RemoveAll(c => c.Id == id);

    public ChunkList Except(int[] ids) => [.. this.Where(c => Array.IndexOf(ids, c.Id) < 0)];

    internal void Replace(int[] except, ChunkList from)
    {
        RemoveAll(chunk => Array.IndexOf(except, chunk.Id) < 0);
        foreach (var chunk in from.Except(except)) Set(chunk.Id, chunk.Data);
    }

    public bool Same(ChunkList other)
    {
        if (Count != other.Count) return false;
        for (int i = 0; i < Count; i++)
        {
            var (a, b) = (this[i], other[i]);
            if (a.Id != b.Id || (!a.Data.Equals(b.Data) && !a.Data.Span.SequenceEqual(b.Data.Span))) return false;
        }
        return true;
    }
}
