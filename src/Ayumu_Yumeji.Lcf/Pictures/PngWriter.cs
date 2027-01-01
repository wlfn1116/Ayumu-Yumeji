using System.Buffers.Binary;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;

namespace Ayumu_Yumeji.Lcf;

public static class PngWriter
{
    public static void Save(string path, uint[] pixels, int width, int height) => SafeWrite.Write(path, Encode(pixels, width, height), keep: 0);

    public static byte[] Encode(uint[] pixels, int width, int height)
    {
        using var raw = new MemoryStream();
        using (var deflate = new ZLibStream(raw, CompressionLevel.Fastest, leaveOpen: true))
        {
            var row = new byte[width * 4 + 1];
            for (int y = 0; y < height; y++)
            {
                MemoryMarshal.AsBytes(pixels.AsSpan(y * width, width)).CopyTo(row.AsSpan(1));
                deflate.Write(row);
            }
        }
        return Assembled(raw, width, height, colours: 6, palette: null);
    }

    public static byte[] EncodeIndexed(ReadOnlySpan<byte> indices, ReadOnlySpan<byte> palette, int width, int height)
    {
        using var raw = new MemoryStream();
        using (var deflate = new ZLibStream(raw, CompressionLevel.Fastest, leaveOpen: true))
        {
            for (int y = 0; y < height; y++)
            {
                deflate.WriteByte(0);
                deflate.Write(indices.Slice(y * width, width));
            }
        }
        return Assembled(raw, width, height, colours: 3, palette.ToArray());
    }

    private static byte[] Assembled(MemoryStream rows, int width, int height, byte colours, byte[]? palette)
    {
        using var png = new MemoryStream();
        png.Write([0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A]);
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        (header[8], header[9]) = (8, colours);
        Chunk(png, "IHDR", header);
        if (palette != null) Chunk(png, "PLTE", palette);
        Chunk(png, "IDAT", rows.ToArray());
        Chunk(png, "IEND", []);
        return png.ToArray();
    }

    private static void Chunk(Stream to, string type, byte[] data)
    {
        Span<byte> word = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(word, data.Length);
        to.Write(word);
        byte[] name = Encoding.ASCII.GetBytes(type);
        to.Write(name);
        to.Write(data);
        BinaryPrimitives.WriteUInt32BigEndian(word, Crc32.Of(data, Crc32.Of(name)));
        to.Write(word);
    }
}
