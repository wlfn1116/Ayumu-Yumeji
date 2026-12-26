using System.Text;
using System.Text.RegularExpressions;

namespace Ayumu_Yumeji.Lcf;

public static partial class GameText
{
    public const string NewPage = "<easyrpg:new_page>", DeletePage = "<easyrpg:delete_page>";
    public const int BoxLines = 4, BoxColumns = 50;

    public static List<List<string>> Boxes(string text, bool message = true)
    {
        var boxes = new List<List<string>> { new() };
        foreach (string line in text.Split('\n'))
        {
            if (line == NewPage) boxes.Add([]);
            else boxes[^1].Add(line);
            if (line == DeletePage) break;
        }
        if (message && boxes[^1] is [DeletePage]) boxes.RemoveAt(boxes.Count - 1);
        return boxes;
    }

    public static string[] Shown(string text)
    {
        var boxes = Boxes(text, message: false);
        if (boxes[^1] is [DeletePage]) boxes[^1] = ["(box removed)"];
        return [.. boxes.SelectMany((box, i) => i == 0 ? box : box.Prepend("(next message box)"))];
    }

    public static int Width(char c) =>
        c is >= '\u1100' and <= '\u115F' or >= '\u2E80' and <= '\uA4CF' or >= '\uAC00' and <= '\uD7A3' or >= '\uF900' and <= '\uFAFF'
            or >= '\uFE30' and <= '\uFE4F' or >= '\uFF01' and <= '\uFF60' or >= '\uFFE0' and <= '\uFFE6' || char.IsHighSurrogate(c) ? 2
        : char.IsLowSurrogate(c) ? 0 : 1;

    private static int Width(char c, Encoding font) =>
        !font.IsSingleByte && font.CodePage != Encoding.UTF8.CodePage && font.GetByteCount([c]) == 2 ? 2 : Width(c);

    [GeneratedRegex(@"\$\$|\$(?:[A-Za-z]|\[[^\]]*\])")]
    private static partial Regex Symbol();

    public static int Width(string line, Encoding font) => (HalfColumns(line, font) + 1) / 2;

    private static int HalfColumns(string line, Encoding font)
    {
        int halves = 0;
        string plain = PoEntry.ControlCode().Replace(line, code =>
        {
            if (code.ValueSpan is @"\_") halves++;
            return code.ValueSpan is @"\\" ? @"\" : "";
        });
        foreach (char c in Symbol().Replace(plain, symbol => symbol.Value == "$$" ? "$" : "  ")) halves += 2 * Width(c, font);
        return halves;
    }

    private static int Piece(string line, int at)
    {
        if (line[at] is not ('\\' or '$')) return char.IsSurrogatePair(line, at) ? 2 : 1;
        var code = (line[at] == '$' ? Symbol() : PoEntry.ControlCode()).Match(line, at);
        return code.Success && code.Index == at ? code.Length : 1;
    }

    internal static int FitsInBox(string line, Encoding font)
    {
        int at = 0;
        for (int used = 0, piece; at < line.Length; at += piece)
        {
            piece = Piece(line, at);
            if ((used += HalfColumns(line.Substring(at, piece), font)) > 2 * BoxColumns) break;
        }
        return at;
    }

    public static int Fits(string text, int columns)
    {
        int fits = 0;
        for (int used = 0; fits < text.Length && (used += Width(text[fits])) <= columns;) fits++;
        return fits;
    }

    public static bool FaceShown(EventCommand[] commands, int line)
    {
        int indent = commands[line].Indent;
        for (int i = line - 1; i >= 0; i--)
        {
            var command = commands[i];
            if (command.Indent > indent) continue;
            indent = command.Indent;
            if (command.Code == Cmd.ChangeFace) return command.RawText.Length > 0;
        }
        return false;
    }
}
