using System.Buffers.Binary;

namespace Ayumu_Yumeji.GUI;

internal struct RangeDecoder(ArraySegment<byte> input)
{
    private const int OddsBits = 11, Learning = 5;

    private uint _range = uint.MaxValue, _code = BinaryPrimitives.ReadUInt32BigEndian(input.AsSpan(1));
    private int _at = 5;

    public static ushort[] Even(int count)
    {
        var odds = new ushort[count];
        Array.Fill(odds, (ushort)(1 << OddsBits - 1));
        return odds;
    }

    private void Fill()
    {
        if (_range >= 1 << 24) return;
        _range <<= 8;
        _code = _code << 8 | input[_at++];
    }

    public int Bit(ref ushort odds)
    {
        Fill();
        uint bound = (_range >> OddsBits) * odds;
        if (_code < bound)
        {
            _range = bound;
            odds += (ushort)((1 << OddsBits) - odds >> Learning);
            return 0;
        }
        _range -= bound;
        _code -= bound;
        odds -= (ushort)(odds >> Learning);
        return 1;
    }

    public int Bits(Span<ushort> odds, int count)
    {
        int found = 1;
        for (int i = 0; i < count; i++) found = found << 1 | Bit(ref odds[found]);
        return found - (1 << count);
    }

    public int BitsBackwards(Span<ushort> odds, int count)
    {
        int value = 0;
        for (int i = 0, node = 1; i < count; i++)
        {
            int bit = Bit(ref odds[node]);
            node = node << 1 | bit;
            value |= bit << i;
        }
        return value;
    }

    public int EvenBits(int count)
    {
        int value = 0;
        for (int i = 0; i < count; i++)
        {
            Fill();
            _range >>= 1;
            bool one = _code >= _range;
            if (one) _code -= _range;
            value = value << 1 | (one ? 1 : 0);
        }
        return value;
    }
}
