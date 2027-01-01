using System.Buffers.Binary;
using System.IO.Compression;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;

namespace Ayumu_Yumeji.Lcf;

internal sealed class PngReader
{
    private const int Grey = 0, Colour = 2, Indexed = 3, GreyAlpha = 4, ColourAlpha = 6;
    private const uint Black = 0xFF000000;

    private static readonly (int X, int Y, int Across, int Down)[] Whole = [(0, 0, 1, 1)];
    private static readonly (int X, int Y, int Across, int Down)[] Interlaced =
        [(0, 0, 8, 8), (4, 0, 8, 8), (0, 4, 4, 8), (2, 0, 4, 4), (0, 2, 2, 4), (1, 0, 2, 2), (0, 1, 1, 2)];

    private readonly uint[] _palette = new uint[256];
    private readonly MemoryStream _packed;
    private readonly int _channels;
    private readonly bool _keyed, _ownAlpha;
    private int _width, _height, _depth, _kind;
    private bool _interlaced;
    private byte[]? _alpha;

    public static Picture Read(byte[] data, bool keyed, bool ownAlpha) => new PngReader(data, keyed, ownAlpha).Unpack();

    private PngReader(byte[] data, bool keyed, bool ownAlpha)
    {
        (_keyed, _ownAlpha) = (keyed, ownAlpha);
        _packed = new MemoryStream(data.Length);
        ReadChunks(data);
        PictureFile.CheckSize(_width, _height);
        _channels = _kind switch { Grey or Indexed => 1, GreyAlpha => 2, Colour => 3, ColourAlpha => 4, _ => throw new InvalidDataException("Unknown PNG color type.") };
        if (_depth is not (1 or 2 or 4 or 8 or 16)) throw new InvalidDataException("Unknown PNG bit depth.");
        PictureFile.CheckDeflated(_packed.Length, (long)_width * _height * _channels * _depth / 8);
        if (keyed) _palette[0] &= 0x00FFFFFF;
        else if (ownAlpha)
            for (int i = 0; i < Math.Min(_alpha?.Length ?? 0, _palette.Length); i++) _palette[i] = _palette[i] & 0x00FFFFFF | (uint)_alpha![i] << 24;
    }

    private void ReadChunks(byte[] data)
    {
        for (int pos = 8; pos + 8 <= data.Length;)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(pos)), body = pos + 8;
            if (length < 0 || length > data.Length - body) break;
            switch (Encoding.ASCII.GetString(data, pos + 4, 4))
            {
                case "IHDR":
                    _width = BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(body));
                    _height = BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(body + 4));
                    (_depth, _kind, _interlaced) = (data[body + 8], data[body + 9], data[body + 12] != 0);
                    break;
                case "PLTE":
                    for (int i = 0; i < Math.Min(length / 3, _palette.Length); i++)
                        _palette[i] = Picture.Rgba(data[body + i * 3], data[body + i * 3 + 1], data[body + i * 3 + 2]);
                    break;
                case "tRNS":
                    _alpha = data[body..(body + length)];
                    break;
                case "IDAT":
                    _packed.Write(data, body, length);
                    break;
                case "IEND":
                    return;
            }
            pos = body + length + 4;
        }
    }

    private Picture Unpack()
    {
        uint[] pixels = new uint[_width * _height];
        _packed.Position = 0;
        using var inflate = new ZLibStream(_packed, CompressionMode.Decompress);
        foreach (var (x, y, across, down) in _interlaced ? Interlaced : Whole)
        {
            int width = (_width - x + across - 1) / across, height = (_height - y + down - 1) / down;
            if (width <= 0 || height <= 0) continue;
            int bits = _channels * _depth, stride = (int)(((long)width * bits + 7) / 8);
            byte[] row = new byte[stride + 1], above = new byte[stride + 1];
            for (int line = 0; line < height; line++)
            {
                if (inflate.ReadAtLeast(row, row.Length, throwOnEndOfStream: false) < row.Length) throw new InvalidDataException("The PNG file is incomplete.");
                Unfilter(row[0], row.AsSpan(1), above.AsSpan(1), Math.Max(1, bits / 8));
                Put(row.AsSpan(1), width, pixels.AsSpan((y + line * down) * _width + x), across);
                (row, above) = (above, row);
            }
        }
        if (!_keyed && !_ownAlpha && _kind is not (Indexed or Colour))
            for (int i = 0; i < pixels.Length; i++) pixels[i] = Picture.Over(pixels[i], Black, pixels[i] >> 24);
        return new Picture(_width, _height, pixels) { Blends = _kind is GreyAlpha or ColourAlpha && pixels.AsSpan().ContainsAnyInRange(0x01000000u, 0xFEFFFFFFu) };
    }

    private static void Unfilter(int filter, Span<byte> row, ReadOnlySpan<byte> above, int step)
    {
        switch (filter)
        {
            case 1:
                for (int i = step; i < row.Length; i++) row[i] += row[i - step];
                break;
            case 2:
                var wide = MemoryMarshal.Cast<byte, Vector<byte>>(row);
                var wideAbove = MemoryMarshal.Cast<byte, Vector<byte>>(above);
                for (int i = 0; i < wide.Length; i++) wide[i] += wideAbove[i];
                for (int i = wide.Length * Vector<byte>.Count; i < row.Length; i++) row[i] += above[i];
                break;
            case 3:
                for (int i = 0; i < row.Length; i++) row[i] += (byte)(((i >= step ? row[i - step] : 0) + above[i]) / 2);
                break;
            case 4:
                for (int i = 0; i < Math.Min(step, row.Length); i++) row[i] += above[i];
                for (int i = step; i < row.Length; i++) row[i] += (byte)Paeth(row[i - step], above[i], above[i - step]);
                break;
        }
    }

    private static int Paeth(int a, int b, int c)
    {
        int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }

    private void Put(ReadOnlySpan<byte> row, int width, Span<uint> pixels, int across)
    {
        if (_kind == Indexed && _depth == 8)
            for (int x = 0; x < width; x++) pixels[x * across] = _palette[row[x]];
        else if (_kind == ColourAlpha && _depth == 8 && across == 1) row.CopyTo(MemoryMarshal.AsBytes(pixels[..width]));
        else
            for (int x = 0; x < width; x++) pixels[x * across] = Pixel(row, x);
    }

    private int Sample(ReadOnlySpan<byte> row, int index)
    {
        if (_depth == 8) return row[index];
        if (_depth == 16) return row[index * 2];
        int most = (1 << _depth) - 1, value = row[index * _depth / 8] >> 8 - _depth - index * _depth % 8 & most;
        return _kind == Indexed ? value : value * 255 / most;
    }

    private uint Pixel(ReadOnlySpan<byte> row, int x)
    {
        if (_kind == Indexed) return _palette[Sample(row, x)];
        int first = x * _channels;
        byte red = (byte)Sample(row, first);
        if (_kind == Grey)
        {
            bool clear = _keyed && !_ownAlpha && red == 0 || _alpha is { Length: >= 2 } && _depth <= 8 && _alpha[1] * 255 / ((1 << _depth) - 1) == red;
            return Picture.Rgba(red, red, red, clear ? (byte)0 : (byte)255);
        }
        byte green = (byte)Sample(row, first + 1);
        if (_kind == GreyAlpha) return Picture.Rgba(red, red, red, green);
        byte blue = (byte)Sample(row, first + 2);
        if (_kind == ColourAlpha) return Picture.Rgba(red, green, blue, (byte)Sample(row, first + 3));
        bool hidden = _ownAlpha && _alpha is { Length: >= 6 } && _depth == 8 && _alpha[1] == red && _alpha[3] == green && _alpha[5] == blue;
        return Picture.Rgba(red, green, blue, hidden ? (byte)0 : (byte)255);
    }
}
