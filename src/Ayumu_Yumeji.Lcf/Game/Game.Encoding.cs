using System.Text;
using System.Text.Unicode;

namespace Ayumu_Yumeji.Lcf;

public sealed partial class Game
{
    private static readonly DbSection[] Named = [DbSections.Switches, DbSections.Variables, DbSections.Items, DbSections.Actors, DbSections.CommonEvents];

    private static byte[] Sample(string lmt, string ldb)
    {
        using var ms = new MemoryStream();
        void Add(SortedDictionary<int, ChunkList> items)
        {
            foreach (var c in items.Values)
                if (c.Get(1) is { Length: > 0 } name)
                {
                    ms.Write(name.Span);
                    ms.WriteByte(10);
                }
        }
        try
        {
            byte[] tree = File.ReadAllBytes(lmt);
            int pos = 0;
            LcfIO.ReadHeader(tree, ref pos);
            Add(LcfIO.ReadArray(tree, ref pos));
            var db = LcfFile.Read(File.ReadAllBytes(ldb), "LcfDataBase", "RPG_RT.ldb").Top;
            foreach (var section in Named) Add(LcfIO.ReadArray(db.Get(section.Chunk)));
        }
        catch (Exception ex) when (LcfIO.Failed(ex)) { }
        return ms.ToArray();
    }

    private static string? Find(string folder, string name)
    {
        string direct = Path.Combine(folder, name);
        if (File.Exists(direct)) return direct;
        try
        {
            return Directory.EnumerateFiles(folder).FirstOrDefault(
                f => string.Equals(Path.GetFileName(f), name, StringComparison.OrdinalIgnoreCase));
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    private static bool LooksUtf8(byte[] bytes) => !Ascii.IsValid(bytes) && Utf8.IsValid(bytes);

    // Tried in this order. A multi-byte code page rarely decodes text that isn't its own without errors.
    private static readonly int[] MultiByte = [932, 949, 936, 950];

    public static Encoding Guess(byte[] sample)
    {
        if (Ascii.IsValid(sample)) return Encoding.GetEncoding(1252);
        foreach (int page in MultiByte)
        {
            var strict = Encoding.GetEncoding(page, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
            try
            {
                strict.GetCharCount(sample);
                return Encoding.GetEncoding(page);
            }
            catch (DecoderFallbackException) { }
        }
        return Encoding.GetEncoding(1252);
    }
}
