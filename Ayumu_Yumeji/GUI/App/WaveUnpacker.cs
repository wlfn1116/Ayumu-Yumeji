using System.Buffers.Binary;

namespace Ayumu_Yumeji.GUI;

internal static partial class WaveUnpacker
{
    internal static (byte[]? Format, byte[]? Data) Chunks(byte[] file)
    {
        if (file.Length < 12 || !file.AsSpan(0, 4).SequenceEqual("RIFF"u8) || !file.AsSpan(8, 4).SequenceEqual("WAVE"u8)) return (null, null);
        byte[]? format = null, data = null;
        for (int at = 12; at + 8 <= file.Length;)
        {
            int size = (int)Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(at + 4)), (uint)(file.Length - at - 8));
            if (file.AsSpan(at, 4).SequenceEqual("fmt "u8)) format = file.AsSpan(at + 8, size).ToArray();
            else if (file.AsSpan(at, 4).SequenceEqual("data"u8)) data = file.AsSpan(at + 8, size).ToArray();
            at += 8 + size + (size & 1);
        }
        return format is { Length: >= 16 } && data is { Length: > 0 } ? (format, data) : (null, null);
    }
}
