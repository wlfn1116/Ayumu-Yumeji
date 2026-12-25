using System.Globalization;
using System.Text;

namespace Ayumu_Yumeji.Lcf;

public sealed record Clip(string Kind, IReadOnlyList<string> Fields, int CodePage, bool Is2003, IReadOnlyList<byte[]> Items)
{
    private const string Head = "Ayumu Yumeji ";

    public static Clip From(Game game, string kind, IReadOnlyList<byte[]> items, params string[] fields) =>
        new(kind, fields, game.Encoding.CodePage, game.Database.Is2003, items);

    public string Text()
    {
        var text = new StringBuilder(Head).Append(Kind).Append('\n');
        foreach (string field in Fields) text.Append(field).Append('\n');
        text.Append("code page: ").Append(CodePage.ToString(CultureInfo.InvariantCulture)).Append('\n');
        text.Append("engine: ").Append(Is2003 ? "2003" : "2000").Append('\n');
        foreach (var item in Items) text.Append(Convert.ToBase64String(item)).Append('\n');
        return text.ToString();
    }

    public static Clip? Of(string? text)
    {
        if (text == null || !text.StartsWith(Head, StringComparison.Ordinal)) return null;
        string[] lines = text.ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        int page = Array.FindIndex(lines, line => line.StartsWith("code page: ", StringComparison.Ordinal));
        if (page < 1 || page + 1 >= lines.Length || lines[page + 1] is not ("engine: 2000" or "engine: 2003") ||
            !int.TryParse(lines[page]["code page: ".Length..], NumberStyles.None, CultureInfo.InvariantCulture, out int codePage)) return null;
        try
        {
            _ = Encoding.GetEncoding(codePage);
            return new Clip(lines[0][Head.Length..], lines[1..page], codePage, lines[page + 1] == "engine: 2003", [.. lines.Skip(page + 2).Select(Convert.FromBase64String)]);
        }
        catch (Exception ex) when (Unreadable(ex)) { return null; }
    }

    public Encoding Encoding => Encoding.GetEncoding(CodePage);

    public string? Field(string key) => Fields.FirstOrDefault(field => field.StartsWith(key + ": ", StringComparison.Ordinal))?[(key.Length + 2)..];

    public int Number(string key) => int.TryParse(Field(key), NumberStyles.None, CultureInfo.InvariantCulture, out int value) ? value : 0;

    internal static ChunkList Whole(ReadOnlyMemory<byte>? item, int from = 0)
    {
        var fields = LcfIO.ReadStruct(item ?? default, ref from, out bool ended);
        return ended && from == item?.Length ? fields : throw new InvalidDataException();
    }

    public static bool Unreadable(Exception ex) => ex is FormatException or InvalidDataException or IndexOutOfRangeException or ArgumentException or NotSupportedException;
}
