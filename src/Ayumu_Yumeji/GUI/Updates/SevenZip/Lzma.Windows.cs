using System.Buffers.Binary;

namespace Ayumu_Yumeji.GUI;

internal sealed class Lzma
{
    private const int States = 12, Positions = 16, LiteralOdds = 0x300, LeastLength = 2, LengthKinds = 4, Slots = 64, NearSlots = 14, AlignBits = 4, Matched = 7;

    private sealed class Lengths
    {
        private readonly ushort[] _kind = RangeDecoder.Even(2), _short = RangeDecoder.Even(Positions << 3), _middle = RangeDecoder.Even(Positions << 3), _long = RangeDecoder.Even(256);

        public int Read(ref RangeDecoder range, int position)
        {
            if (range.Bit(ref _kind[0]) == 0) return range.Bits(_short.AsSpan(position << 3, 8), 3);
            if (range.Bit(ref _kind[1]) == 0) return 8 + range.Bits(_middle.AsSpan(position << 3, 8), 3);
            return 16 + range.Bits(_long, 8);
        }
    }

    private readonly byte[] _output;
    private int _to, _start;

    private int _literalBits, _literalMask, _positionMask;
    private ushort[] _literal = [], _match = [], _again = [], _notLast = [], _notSecond = [], _notThird = [], _longLast = [], _slot = [], _near = [], _align = [];
    private Lengths _length = new(), _lengthAgain = new();
    private int _state, _last, _second, _third, _fourth;

    private Lzma(int size) => _output = new byte[size];

    public static byte[] Unpack(ArraySegment<byte> packed, byte[] properties, int size)
    {
        var lzma = new Lzma(size);
        lzma.Use(properties[0]);
        lzma.Run(packed, size);
        return lzma._output;
    }

    public static byte[] UnpackChunks(ArraySegment<byte> packed, int size)
    {
        var lzma = new Lzma(size);
        ushort Word(int at) => BinaryPrimitives.ReadUInt16BigEndian(packed.AsSpan(at));
        for (int at = 0, kind; (kind = packed[at]) != 0;)
        {
            int reset = kind >> 5 & 3;
            if (kind == 1 || kind >= 0x80 && reset == 3) lzma._start = lzma._to;
            if (kind < 0x80)
            {
                int plain = Word(at + 1) + 1;
                packed.AsSpan(at + 3, plain).CopyTo(lzma._output.AsSpan(lzma._to));
                lzma._to += plain;
                at += 3 + plain;
                continue;
            }
            int unpacked = ((kind & 0x1F) << 16) + Word(at + 1) + 1, length = Word(at + 3) + 1;
            at += 5;
            if (reset >= 2) lzma.Use(packed[at++]);
            else if (reset == 1) lzma.StartOver();
            lzma.Run(packed.Slice(at, length), lzma._to + unpacked);
            at += length;
        }
        return lzma._output;
    }

    private void Use(byte properties)
    {
        (_literalBits, int rest) = (properties % 9, properties / 9);
        (_literalMask, _positionMask) = ((1 << rest % 5) - 1, (1 << rest / 5) - 1);
        StartOver();
    }

    private void StartOver()
    {
        _literal = RangeDecoder.Even(LiteralOdds * (_literalMask + 1) << _literalBits);
        (_match, _longLast) = (RangeDecoder.Even(States * Positions), RangeDecoder.Even(States * Positions));
        (_again, _notLast, _notSecond, _notThird) = (RangeDecoder.Even(States), RangeDecoder.Even(States), RangeDecoder.Even(States), RangeDecoder.Even(States));
        (_slot, _near, _align) = (RangeDecoder.Even(LengthKinds * Slots), RangeDecoder.Even(1 + 128 - NearSlots), RangeDecoder.Even(1 << AlignBits));
        (_length, _lengthAgain) = (new Lengths(), new Lengths());
        (_state, _last, _second, _third, _fourth) = (0, 0, 0, 0, 0);
    }

    private void Run(ArraySegment<byte> packed, int end)
    {
        var range = new RangeDecoder(packed);
        while (_to < end)
        {
            int position = _to - _start & _positionMask, state = _state * Positions + position, length;
            if (range.Bit(ref _match[state]) == 0)
            {
                Literal(ref range);
                continue;
            }
            if (range.Bit(ref _again[_state]) == 0)
            {
                length = _length.Read(ref range, position);
                (_fourth, _third, _second, _last) = (_third, _second, _last, Distance(ref range, length));
                _state = _state < Matched ? 7 : 10;
            }
            else
            {
                if (range.Bit(ref _notLast[_state]) != 0) TakeEarlier(ref range);
                else if (range.Bit(ref _longLast[state]) == 0)
                {
                    _state = _state < Matched ? 9 : 11;
                    Copy(1);
                    continue;
                }
                length = _lengthAgain.Read(ref range, position);
                _state = _state < Matched ? 8 : 11;
            }
            Copy(length + LeastLength);
        }
        if (_to != end) throw new InvalidDataException(PackedFile.Damaged);
    }

    private void Literal(ref RangeDecoder range)
    {
        int at = _to - _start, before = at > 0 ? _output[_to - 1] : 0, symbol = 1;
        var odds = _literal.AsSpan(LiteralOdds * (((at & _literalMask) << _literalBits) + (before >> 8 - _literalBits)), LiteralOdds);
        if (_state >= Matched)
            for (int match = _output[_to - _last - 1], expected, bit; symbol < 0x100; match <<= 1)
            {
                expected = match >> 7 & 1;
                bit = range.Bit(ref odds[(1 + expected << 8) + symbol]);
                symbol = symbol << 1 | bit;
                if (bit != expected) break;
            }
        while (symbol < 0x100) symbol = symbol << 1 | range.Bit(ref odds[symbol]);
        _output[_to++] = (byte)symbol;
        _state = _state < 4 ? 0 : _state < 10 ? _state - 3 : _state - 6;
    }

    private void TakeEarlier(ref RangeDecoder range)
    {
        if (range.Bit(ref _notSecond[_state]) == 0) (_last, _second) = (_second, _last);
        else if (range.Bit(ref _notThird[_state]) == 0) (_last, _second, _third) = (_third, _last, _second);
        else (_last, _second, _third, _fourth) = (_fourth, _last, _second, _third);
    }

    private int Distance(ref RangeDecoder range, int length)
    {
        int slot = range.Bits(_slot.AsSpan(Math.Min(length, LengthKinds - 1) * Slots, Slots), 6);
        if (slot < 4) return slot;
        int count = (slot >> 1) - 1, distance = (2 | slot & 1) << count;
        return slot < NearSlots
            ? distance + range.BitsBackwards(_near.AsSpan(distance - slot), count)
            : distance + (range.EvenBits(count - AlignBits) << AlignBits) + range.BitsBackwards(_align, AlignBits);
    }

    private void Copy(int length)
    {
        int from = _to - _last - 1;
        if (_last < 0 || from < _start) throw new InvalidDataException(PackedFile.Damaged);
        if (_last >= length - 1)
        {
            _output.AsSpan(from, length).CopyTo(_output.AsSpan(_to));
            _to += length;
        }
        else for (int i = 0; i < length; i++) _output[_to++] = _output[from++];
    }
}
