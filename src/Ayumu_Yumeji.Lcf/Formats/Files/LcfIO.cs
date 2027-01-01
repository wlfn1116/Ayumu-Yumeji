using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace Ayumu_Yumeji.Lcf;

public static class LcfIO
{
    public static string ReadHeader(ReadOnlySpan<byte> data, ref int pos)
    {
        int length = Ber.Read(data, ref pos);
        if ((uint)length > (uint)(data.Length - pos)) throw new InvalidDataException("The file has no LCF header.");
        string name = Encoding.ASCII.GetString(data.Slice(pos, length));
        pos += length;
        return name;
    }

    public static ChunkList ReadStruct(ReadOnlyMemory<byte> data, ref int pos) => ReadStruct(data, ref pos, out _);

    internal static ChunkList ReadStruct(ReadOnlyMemory<byte> data, ref int pos, out bool ended)
    {
        var span = data.Span;
        var list = new ChunkList(Fields(span, pos));
        int end = pos;
        while (NextField(span, ref pos, out int id, out int length))
        {
            list.Add(new Chunk(id, data.Slice(pos, length)));
            end = pos += length;
        }
        ended = pos > end;
        return list;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool NextField(ReadOnlySpan<byte> data, ref int pos, out int id, out int length)
    {
        id = length = 0;
        if (pos >= data.Length || (id = Ber.Read(data, ref pos)) == 0) return false;
        length = Ber.Read(data, ref pos);
        if ((uint)length > (uint)(data.Length - pos)) throw TooLong(id);
        return true;
    }

    private static InvalidDataException TooLong(int field) => new($"Field {field} runs past the end of its struct.");

    private static int Fields(ReadOnlySpan<byte> data, int pos)
    {
        int count = 0;
        while (pos < data.Length && Ber.TryRead(data, ref pos, out int id) && id != 0
               && Ber.TryRead(data, ref pos, out int length) && (uint)length <= (uint)(data.Length - pos))
        {
            pos += length;
            count++;
        }
        return count;
    }

    public static ChunkList ReadStruct(ReadOnlyMemory<byte>? data)
    {
        if (data is not { } bytes) return [];
        int pos = 0;
        var fields = ReadStruct(bytes, ref pos);
        CheckEnd(bytes, pos);
        return fields;
    }

    public static SortedDictionary<int, ChunkList> ReadArray(ReadOnlyMemory<byte> data, ref int pos)
    {
        var items = new SortedDictionary<int, ChunkList>();
        for (int left = Ber.Read(data.Span, ref pos); left > 0; left--)
        {
            int index = Ber.Read(data.Span, ref pos);
            if (!items.TryAdd(index, ReadStruct(data, ref pos))) throw Damaged;
        }
        return items;
    }

    internal static InvalidDataException Damaged => new("The file is damaged.");

    internal static void CheckEnd(ReadOnlyMemory<byte> part, int pos)
    {
        if (pos < part.Length) throw Damaged;
    }

    public static bool Failed(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or InvalidDataException or IndexOutOfRangeException or ArgumentException or OverflowException;

    public static T? Readable<T>(Func<T?> read) where T : class
    {
        try { return read(); }
        catch (Exception ex) when (Failed(ex)) { return null; }
    }

    public static SortedDictionary<int, ChunkList> ReadArray(ReadOnlyMemory<byte>? data)
    {
        if (data is not { Length: > 0 } bytes) return [];
        int pos = 0;
        var items = ReadArray(bytes, ref pos);
        CheckEnd(bytes, pos);
        return items;
    }

    public static List<KeyValuePair<int, ChunkList>> ReadItems(ReadOnlyMemory<byte>? data) =>
        ReadItems(data, static (int id, ReadOnlyMemory<byte> bytes, ref int pos) => KeyValuePair.Create(id, ReadStruct(bytes, ref pos)), static item => item.Key);

    internal delegate T ItemReader<T>(int id, ReadOnlyMemory<byte> data, ref int pos);

    internal static List<T> ReadItems<T>(ReadOnlyMemory<byte>? data, ItemReader<T> read, Func<T, int> numberOf)
    {
        if (data is not { Length: > 0 } bytes) return [];
        int pos = 0;
        int count = Ber.Read(bytes.Span, ref pos);
        var items = new List<T>(Math.Clamp(count, 0, bytes.Length - pos));
        bool ordered = true;
        for (int i = 0; i < count; i++)
        {
            int id = Ber.Read(bytes.Span, ref pos);
            if (items.Count > 0 && id <= numberOf(items[^1])) ordered = false;
            items.Add(read(id, bytes, ref pos));
        }
        CheckEnd(bytes, pos);
        if (ordered) return items;
        items = [.. items.OrderBy(numberOf)];
        for (int i = 1; i < items.Count; i++)
            if (numberOf(items[i]) == numberOf(items[i - 1])) throw Damaged;
        return items;
    }

    public static void WriteStruct(Stream to, ChunkList chunks, bool terminate = true)
    {
        foreach (var chunk in chunks)
        {
            Ber.Write(to, chunk.Id);
            Ber.Write(to, chunk.Data.Length);
            to.Write(chunk.Data.Span);
        }
        if (terminate) to.WriteByte(0);
    }

    public static byte[] StructBytes(ChunkList chunks)
    {
        using var ms = new MemoryStream();
        WriteStruct(ms, chunks);
        return ms.ToArray();
    }

    public static byte[] ArrayBytes(IReadOnlyList<ChunkList> items)
    {
        var numbered = new SortedDictionary<int, ChunkList>();
        for (int i = 0; i < items.Count; i++) numbered[i + 1] = items[i];
        return ArrayBytes(numbered);
    }

    public static byte[] ArrayBytes(SortedDictionary<int, ChunkList> items)
    {
        using var ms = new MemoryStream();
        Ber.Write(ms, items.Count);
        foreach (var (index, chunks) in items)
        {
            Ber.Write(ms, index);
            WriteStruct(ms, chunks);
        }
        return ms.ToArray();
    }

    public static void FillGaps(SortedDictionary<int, ChunkList> items)
    {
        for (int id = FileLimits.Highest(items.Keys, PlayerLimits.MostShort); id > 0; id--) items.TryAdd(id, []);
    }

    public static void WriteHeader(Stream to, string name)
    {
        Ber.Write(to, name.Length);
        to.Write(Encoding.ASCII.GetBytes(name));
    }

    public static T[] Numbers<T>(ReadOnlyMemory<byte>? data) where T : unmanaged, IBinaryInteger<T>
    {
        if (data is not { } bytes) return [];
        var values = MemoryMarshal.Cast<byte, T>(bytes.Span).ToArray();
        CheckEnd(bytes, values.Length * Unsafe.SizeOf<T>());
        LittleEndian(MemoryMarshal.AsBytes(values.AsSpan()), Unsafe.SizeOf<T>());
        return values;
    }

    public static byte[] NumberBytes<T>(ReadOnlySpan<T> values) where T : unmanaged, IBinaryInteger<T>
    {
        var data = MemoryMarshal.AsBytes(values).ToArray();
        LittleEndian(data, Unsafe.SizeOf<T>());
        return data;
    }

    public static int[] Numbers(ReadOnlySpan<byte> data, int width)
    {
        int[] values = new int[data.Length / width];
        for (int i = 0; i < values.Length; i++)
            values[i] = width switch
            {
                1 => data[i],
                2 => BinaryPrimitives.ReadInt16LittleEndian(data[(i * 2)..]),
                _ => BinaryPrimitives.ReadInt32LittleEndian(data[(i * 4)..]),
            };
        return values;
    }

    public static byte[] NumberBytes(ReadOnlySpan<int> values, int width)
    {
        byte[] data = new byte[values.Length * width];
        for (int i = 0; i < values.Length; i++)
            if (width == 1) data[i] = unchecked((byte)values[i]);
            else if (width == 2) BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(i * 2), unchecked((short)values[i]));
            else BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(i * 4), values[i]);
        return data;
    }

    private static void LittleEndian(Span<byte> data, int size)
    {
        if (BitConverter.IsLittleEndian) return;
        for (int at = 0; at < data.Length; at += size) data.Slice(at, size).Reverse();
    }
}
