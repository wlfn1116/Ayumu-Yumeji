using System.Formats.Tar;
using System.IO.Compression;

namespace Ayumu_Yumeji.GUI;

internal static class Package
{
    private const int ModeBits = 0x1FF;

    public static List<PackedFile> Read(byte[] archive) => [.. archive is [(byte)'P', (byte)'K', ..] ? Zip(archive) : Tar(archive)];

    private static IEnumerable<PackedFile> Tar(byte[] archive)
    {
        using var reader = new TarReader(new GZipStream(new MemoryStream(archive), CompressionMode.Decompress));
        while (reader.GetNextEntry() is { } entry)
            if (entry.EntryType == TarEntryType.RegularFile) yield return new PackedFile(Inside(entry.Name), Bytes(entry.DataStream), entry.Mode);
    }

    private static IEnumerable<PackedFile> Zip(byte[] archive)
    {
        using var zip = new ZipArchive(new MemoryStream(archive));
        foreach (var entry in zip.Entries)
        {
            if (entry.Name.Length == 0 || entry.Name.StartsWith("._", StringComparison.Ordinal)) continue;
            using var content = entry.Open();
            yield return new PackedFile(Inside(entry.FullName), Bytes(content), (UnixFileMode)(entry.ExternalAttributes >> 16 & ModeBits));
        }
    }

    private static string Inside(string name) => name[(name.IndexOf('/') + 1)..];

    private static byte[] Bytes(Stream? content)
    {
        using var data = new MemoryStream();
        content?.CopyTo(data);
        return data.ToArray();
    }
}
