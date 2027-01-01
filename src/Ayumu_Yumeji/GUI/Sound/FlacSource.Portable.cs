using System.Numerics;

namespace Ayumu_Yumeji.GUI;

internal sealed class FlacSource : DecodedSource
{
    private const int StreamInfo = 0, HeaderSize = 4, LeftSide = 8, RightSide = 9, MidSide = 10;

    private readonly byte[] _file;
    private readonly int _bits, _start;
    private int _byte, _bit;
    private long[][] _block = [];
    private int _length, _at, _depth;

    public FlacSource(byte[] file) : this(file, Info(file)) { }

    private FlacSource(byte[] file, (int Rate, int Channels, int Bits, long Frames, int Start) info) : base(info.Channels) =>
        (_file, Rate, _bits, Frames, _start, _byte) = (file, info.Rate, info.Bits, info.Frames, info.Start, info.Start);

    private static (int Rate, int Channels, int Bits, long Frames, int Start) Info(byte[] file)
    {
        (int Rate, int Channels, int Bits, long Frames, int Start) info = default;
        for (int at = HeaderSize, last = 0; last == 0;)
        {
            int kind = file[at] & 0x7F, size = file[at + 1] << 16 | file[at + 2] << 8 | file[at + 3];
            last = file[at] >> 7;
            at += HeaderSize;
            if (kind == StreamInfo)
            {
                ulong packed = 0;
                for (int i = 10; i < 18; i++) packed = packed << 8 | file[at + i];
                info = ((int)(packed >> 44), (int)(packed >> 41 & 7) + 1, (int)(packed >> 36 & 31) + 1, (long)(packed & 0xFFFFFFFFF), 0);
            }
            at += size;
            info.Start = at;
        }
        return info.Rate > 0 ? info : throw new InvalidDataException("The FLAC file has no stream information.");
    }

    protected override int Decode(Span<float> samples)
    {
        int done = 0;
        while (done + Channels <= samples.Length)
        {
            if (_at == _length && !Next()) break;
            float scale = 1f / (1L << (_depth - 1));
            for (; _at < _length && done + Channels <= samples.Length; _at++)
                for (int channel = 0; channel < Channels; channel++) samples[done++] = _block[channel][_at] * scale;
        }
        return done;
    }

    public override void Rewind() => (_byte, _bit, _at, _length) = (_start, 0, 0, 0);

    private uint Bits(int count)
    {
        uint value = 0;
        while (count > 0)
        {
            int left = 8 - _bit, take = Math.Min(left, count);
            value = value << take | (uint)(_file[_byte] >> (left - take)) & ((1u << take) - 1);
            _bit += take;
            count -= take;
            if (_bit < 8) continue;
            _bit = 0;
            _byte++;
        }
        return value;
    }

    private long Signed(int count) => count > 32 ? Signed(count - 32) << 32 | Bits(32) : count == 0 ? 0 : (int)(Bits(count) << (32 - count)) >> (32 - count);

    private int Zeros()
    {
        int zeros = 0;
        while (true)
        {
            int rest = _file[_byte] << _bit & 0xFF;
            if (rest != 0)
            {
                int more = BitOperations.LeadingZeroCount((uint)rest) - 24;
                Skip(more + 1);
                return zeros + more;
            }
            zeros += 8 - _bit;
            Skip(8 - _bit);
        }
    }

    private void Skip(int bits)
    {
        _bit += bits;
        _byte += _bit >> 3;
        _bit &= 7;
    }

    private bool Next()
    {
        try { return Frame(); }
        catch (IndexOutOfRangeException)
        {
            (_at, _length) = (0, 0);
            return false;
        }
    }

    private bool Frame()
    {
        if (_byte + 6 > _file.Length || _file[_byte] != 0xFF || (_file[_byte + 1] & 0xFC) != 0xF8) return false;
        Bits(16);
        int sizeCode = (int)Bits(4), rateCode = (int)Bits(4), layout = (int)Bits(4), depthCode = (int)Bits(3);
        Bits(1);
        for (int more = BitOperations.LeadingZeroCount(~(Bits(8) << 24)); more > 1; more--) Bits(8);
        _length = sizeCode switch
        {
            1 => 192, >= 2 and <= 5 => 576 << (sizeCode - 2), 6 => (int)Bits(8) + 1, 7 => (int)Bits(16) + 1, >= 8 => 256 << (sizeCode - 8), _ => throw new InvalidDataException("The FLAC file is damaged."),
        };
        if (rateCode >= 12) Bits(rateCode == 12 ? 8 : 16);
        Bits(8);
        _depth = depthCode switch { 1 => 8, 2 => 12, 4 => 16, 5 => 20, 6 => 24, 7 => 32, _ => _bits };
        int channels = layout < LeftSide ? layout + 1 : 2;
        if (channels != Channels || layout > MidSide) throw new InvalidDataException("The FLAC file is damaged.");
        if (_block.Length != channels || _block[0].Length < _length) _block = [.. Enumerable.Range(0, channels).Select(_ => new long[_length])];
        for (int channel = 0; channel < channels; channel++)
            Part(_block[channel].AsSpan(0, _length), _depth + (layout == RightSide ? channel == 0 ? 1 : 0 : layout >= LeftSide && channel == 1 ? 1 : 0));
        Join(layout);
        if (_bit > 0) Skip(8 - _bit);
        Bits(16);
        _at = 0;
        return true;
    }

    private void Join(int layout)
    {
        if (layout < LeftSide) return;
        long[] first = _block[0], second = _block[1];
        for (int i = 0; i < _length; i++)
            (first[i], second[i]) = layout switch
            {
                LeftSide => (first[i], first[i] - second[i]),
                RightSide => (first[i] + second[i], second[i]),
                _ => (((first[i] << 1 | second[i] & 1) + second[i]) >> 1, ((first[i] << 1 | second[i] & 1) - second[i]) >> 1),
            };
    }

    private void Part(Span<long> samples, int depth)
    {
        Bits(1);
        int kind = (int)Bits(6), wasted = Bits(1) == 1 ? Zeros() + 1 : 0;
        depth -= wasted;
        if (kind == 0) samples.Fill(Signed(depth));
        else if (kind == 1)
            for (int i = 0; i < samples.Length; i++) samples[i] = Signed(depth);
        else if (kind is >= 8 and <= 12) Foretold(samples, depth, kind - 8, fixedOrder: true);
        else if (kind >= 32) Foretold(samples, depth, kind - 31, fixedOrder: false);
        else throw new InvalidDataException("The FLAC file is damaged.");
        if (wasted > 0)
            for (int i = 0; i < samples.Length; i++) samples[i] <<= wasted;
    }

    private static readonly int[][] FixedFactors = [[], [1], [2, -1], [3, -3, 1], [4, -6, 4, -1]];

    private void Foretold(Span<long> samples, int depth, int order, bool fixedOrder)
    {
        for (int i = 0; i < order; i++) samples[i] = Signed(depth);
        int precision = fixedOrder ? 0 : (int)Bits(4) + 1, shift = fixedOrder ? 0 : (int)Signed(5);
        Span<int> factors = stackalloc int[order];
        if (fixedOrder) FixedFactors[order].CopyTo(factors);
        else
            for (int i = 0; i < order; i++) factors[i] = (int)Signed(precision);
        Rest(samples, order);
        for (int i = order; i < samples.Length; i++)
        {
            long sum = 0;
            for (int j = 0; j < factors.Length; j++) sum += factors[j] * samples[i - 1 - j];
            samples[i] += sum >> shift;
        }
    }

    private void Rest(Span<long> samples, int order)
    {
        int wide = Bits(2) == 0 ? 4 : 5, parts = 1 << (int)Bits(4), size = samples.Length / parts;
        for (int part = 0, at = order; part < parts; part++)
        {
            int factor = (int)Bits(wide), end = (part + 1) * size;
            if (factor == (1 << wide) - 1)
            {
                int raw = (int)Bits(5);
                for (; at < end; at++) samples[at] = Signed(raw);
                continue;
            }
            for (; at < end; at++)
            {
                uint value = (uint)Zeros() << factor | Bits(factor);
                samples[at] = (int)(value >> 1) ^ -(int)(value & 1);
            }
        }
    }
}
