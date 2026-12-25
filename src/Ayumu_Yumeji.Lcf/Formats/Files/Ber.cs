using System.Runtime.CompilerServices;

namespace Ayumu_Yumeji.Lcf;

// LCF's variable-length integers: 7 bits per byte, most significant first, high bit set on every byte but the last.
// Values are 32-bit, and negative numbers are stored as their unsigned form.
public static class Ber
{
    internal const byte LeadingZeros = 0x80;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int Read(ReadOnlySpan<byte> data, ref int pos) => TryRead(data, ref pos, out int value) ? value : throw Damaged(data, pos);

    private static InvalidDataException Damaged(ReadOnlySpan<byte> data, int pos)
    {
        bool cut = true;
        for (int i = Math.Max(pos, 0); cut && i < data.Length; i++) cut = data[i] >= 0x80;
        return new InvalidDataException(cut ? "The file ends in the middle of a number." : "The file holds a number longer than 32 bits.");
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool TryRead(ReadOnlySpan<byte> data, ref int pos, out int value)
    {
        int at = pos;
        if ((uint)at < (uint)data.Length)
        {
            int first = data[at++];
            if (first < 0x80)
            {
                (pos, value) = (at, first);
                return true;
            }
            if ((uint)at < (uint)data.Length && data[at] < 0x80)
            {
                (pos, value) = (at + 1, (first & 0x7F) << 7 | data[at]);
                return true;
            }
        }
        if (ReadLong(data, pos) is not { } read)
        {
            value = 0;
            return false;
        }
        (pos, value) = read;
        return true;
    }

    private static (int End, int Value)? ReadLong(ReadOnlySpan<byte> data, int pos)
    {
        uint bits = 0;
        for (int i = pos; (uint)i < (uint)data.Length; i++)
        {
            byte b = data[i];
            if ((bits & 0xFE000000) != 0) break;
            bits = (bits << 7) | (uint)(b & 0x7F);
            if ((b & 0x80) == 0) return (i + 1, unchecked((int)bits));
        }
        return null;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int ReadInt(ReadOnlySpan<byte> data)
    {
        int pos = 0, value = Read(data, ref pos);
        return pos == data.Length ? value : throw LcfIO.Damaged;
    }

    public static void Write(Stream to, int value)
    {
        uint v = unchecked((uint)value);
        Span<byte> buf = stackalloc byte[5];
        int n = 0;
        buf[n++] = (byte)(v & 0x7F);
        v >>= 7;
        while (v != 0)
        {
            buf[n++] = (byte)((v & 0x7F) | 0x80);
            v >>= 7;
        }
        for (int i = n - 1; i >= 0; i--) to.WriteByte(buf[i]);
    }

    public static byte[] Bytes(int value)
    {
        using var ms = new MemoryStream(5);
        Write(ms, value);
        return ms.ToArray();
    }

    public static int Size(int value)
    {
        uint v = unchecked((uint)value);
        int n = 1;
        while ((v >>= 7) != 0) n++;
        return n;
    }
}
