using System.IO.Compression;
using System.Numerics;

namespace Ayumu_Yumeji.Lcf;

internal static class StoredOriginal
{
    private const int WidestWindow = 27, UsualSize = 64 << 20;

    public static string Pack(byte[] was, byte[] now)
    {
        using var packed = new MemoryStream();
        int window = Math.Clamp(BitOperations.Log2((uint)(was.Length + now.Length)) + 1, 10, WidestWindow);
        using (var encoder = new ZstandardEncoder(new ZstandardCompressionOptions { Quality = 9, WindowLog2 = window, EnableLongDistanceMatching = true }))
        {
            encoder.SetPrefix(now);
            using var packing = new ZstandardStream(packed, encoder, leaveOpen: true);
            packing.Write(was);
        }
        return Convert.ToBase64String(packed.GetBuffer(), 0, (int)packed.Length);
    }

    public static byte[]? Of(DeltaChange change, Game over) =>
        change.Original is { } packed && Unpack(packed, DeltaFolder.Bytes(over, change, change.Id) ?? []) is { } was && DeltaFolder.Hash(was) == change.Base ? was : null;

    private static byte[]? Unpack(string packed, byte[] now)
    {
        try
        {
            using var decoder = new ZstandardDecoder(WidestWindow);
            decoder.SetPrefix(now);
            using var unpacking = new ZstandardStream(new MemoryStream(Convert.FromBase64String(packed)), decoder);
            using var was = new MemoryStream();
            long most = Math.Max(UsualSize, 4L * now.Length);
            var block = new byte[1 << 16];
            while (unpacking.Read(block) is > 0 and int read)
            {
                if (was.Length + read > most) return null;
                was.Write(block, 0, read);
            }
            return was.ToArray();
        }
        catch (Exception ex) when (LcfIO.Failed(ex) || ex is FormatException) { return null; }
    }
}
