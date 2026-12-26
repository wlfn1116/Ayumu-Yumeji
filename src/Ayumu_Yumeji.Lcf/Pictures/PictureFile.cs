using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;

namespace Ayumu_Yumeji.Lcf;

public static class PictureFile
{
    private const int MostDeflated = 1032;

    // keyed makes palette entry 0 transparent, as the engine does for chipsets, charsets and keyed pictures.
    public static Picture? Load(string path, bool keyed, bool ownAlpha = false) => Decode(File.ReadAllBytes(path), keyed, ownAlpha);

    public static Picture? Decode(byte[] data, bool keyed, bool ownAlpha = false) => LcfIO.Readable(() =>
        data is [0x89, (byte)'P', (byte)'N', (byte)'G', ..] && data.Length > 8 ? PngReader.Read(data, keyed, ownAlpha)
        : IsXyz(data) && data.Length > 8 ? Xyz(data, keyed)
        : data is [(byte)'B', (byte)'M', ..] && data.Length > 26 ? Bmp(data, keyed)
        : null);

    internal static bool IsXyz(ReadOnlySpan<byte> start) => start.StartsWith("XYZ1"u8);

    internal static void CheckSize(int width, int height)
    {
        if (width <= 0 || height <= 0) throw new InvalidDataException("The picture's size is out of range.");
        CheckPixels(width, height, FileLimits.PicturePixels);
    }

    internal static void CheckPixels(int width, int height, long most)
    {
        if ((long)width * height > most)
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"The picture has {width} x {height} pixels, more than the {most:N0} allowed in Settings under Performance."));
    }

    internal static void CheckDeflated(long packed, long raw)
    {
        if (raw > packed * MostDeflated) throw new InvalidDataException("The picture file is incomplete.");
    }

    private static (int Width, int Height, byte[] Raw) XyzParts(byte[] data)
    {
        int width = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(4)), height = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(6));
        CheckSize(width, height);
        return (width, height, Inflate(data, 8, 768 + width * height));
    }

    private static Picture Xyz(byte[] data, bool keyed)
    {
        var (width, height, raw) = XyzParts(data);
        var palette = new uint[256];
        for (int i = 0; i < 256; i++) palette[i] = Picture.Rgba(raw[i * 3], raw[i * 3 + 1], raw[i * 3 + 2]);
        if (keyed) palette[0] &= 0x00FFFFFF;
        var pixels = new uint[width * height];
        for (int i = 0; i < pixels.Length; i++) pixels[i] = palette[raw[768 + i]];
        return new Picture(width, height, pixels);
    }

    // Keeps the XYZ palette order, since the engine treats the first colour as transparent.
    public static byte[]? XyzToPng(byte[] data) => LcfIO.Readable(() =>
    {
        if (!IsXyz(data) || data.Length <= 8) return null;
        var (width, height, raw) = XyzParts(data);
        return PngWriter.EncodeIndexed(raw.AsSpan(768), raw.AsSpan(0, 768), width, height);
    });

    public static byte[] EncodeXyz(ReadOnlySpan<byte> indices, ReadOnlySpan<byte> palette, int width, int height)
    {
        using var file = new MemoryStream();
        file.Write("XYZ1"u8);
        Span<byte> size = stackalloc byte[4];
        BinaryPrimitives.WriteUInt16LittleEndian(size, (ushort)width);
        BinaryPrimitives.WriteUInt16LittleEndian(size[2..], (ushort)height);
        file.Write(size);
        using (var deflate = new ZLibStream(file, CompressionLevel.Optimal, leaveOpen: true))
        {
            deflate.Write(palette);
            deflate.Write(indices);
        }
        return file.ToArray();
    }

    private static byte[] Inflate(byte[] data, int from, int expected)
    {
        CheckDeflated(data.Length - from, expected);
        using var inflate = new ZLibStream(new MemoryStream(data, from, data.Length - from), CompressionMode.Decompress);
        byte[] raw = new byte[expected];
        if (inflate.ReadAtLeast(raw, expected, throwOnEndOfStream: false) < expected) throw new InvalidDataException("The picture file is incomplete.");
        return raw;
    }

    private static Picture Bmp(byte[] data, bool keyed)
    {
        int offset = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(10));
        int header = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(14));
        int width, height, bits, compression = 0, used = 0;
        if (header == 12)
        {
            width = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(18));
            height = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(20));
            bits = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(24));
        }
        else
        {
            width = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(18));
            height = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(22));
            bits = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(28));
            compression = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(30));
            used = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(46));
        }
        bool topDown = height < 0;
        height = Math.Abs(height);
        CheckSize(width, height);
        if (compression != 0 || bits is not (1 or 4 or 8 or 24 or 32)) throw new InvalidDataException("Unsupported bitmap.");

        var palette = new uint[256];
        if (bits <= 8)
        {
            int entry = header == 12 ? 3 : 4, count = used > 0 ? Math.Min(used, 256) : 1 << bits, at = 14 + header;
            for (int i = 0; i < count && at + i * entry + 2 < data.Length; i++)
                palette[i] = Picture.Rgba(data[at + i * entry + 2], data[at + i * entry + 1], data[at + i * entry]);
            if (keyed) palette[0] &= 0x00FFFFFF;
        }

        long stride = ((long)width * bits + 31) / 32 * 4;
        if (offset + (height - 1) * stride >= data.Length) throw new InvalidDataException("The picture file is incomplete.");
        var pixels = new uint[width * height];
        for (int y = 0; y < height; y++)
        {
            var row = data.AsSpan((int)(offset + (topDown ? y : height - 1 - y) * stride));
            var line = pixels.AsSpan(y * width, width);
            switch (bits)
            {
                case 1:
                    for (int x = 0; x < width; x++) line[x] = palette[row[x / 8] >> (7 - x % 8) & 1];
                    break;
                case 4:
                    for (int x = 0; x < width; x++) line[x] = palette[row[x / 2] >> (x % 2 == 0 ? 4 : 0) & 15];
                    break;
                case 8:
                    for (int x = 0; x < width; x++) line[x] = palette[row[x]];
                    break;
                default:
                    for (int x = 0, at = 0; x < width; x++, at += bits / 8) line[x] = Picture.Rgba(row[at + 2], row[at + 1], row[at]);
                    break;
            }
        }
        return new Picture(width, height, pixels);
    }
}
