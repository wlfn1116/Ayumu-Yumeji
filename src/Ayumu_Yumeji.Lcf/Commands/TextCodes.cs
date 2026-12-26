using System.Text;
using System.Text.RegularExpressions;

namespace Ayumu_Yumeji.Lcf;

internal static partial class TextCodes
{
    private const string Unescaped = @"(?<=(?<!\\)(?:\\\\)*)";

    [GeneratedRegex(Unescaped + @"\\[VvNnTt]\[([0-9]+)((?:[^0-9\\\]][^\]]*)?(?:\]|\z))")]
    public static partial Regex Number();

    [GeneratedRegex(Unescaped + @"\\[VvNnTt]\[\\[Vv]\[")]
    public static partial Regex Nested();

    public static bool Says(int code) => code is Cmd.ShowMessage or Cmd.MessageLine or Cmd.ShowChoice or Cmd.ChoiceCase;

    public static bool Expands(EventCommand c) => c.Code switch
    {
        Cmd.ShowMessage or Cmd.MessageLine or Cmd.ChoiceCase or Cmd.ShowStringPicture => true,
        Cmd.ControlStrings => (c.Arg(3) & 262144) != 0,
        Cmd.ProcessJson => c.Arg(8) == 0 && (c.Arg(10) & 1) != 0,
        Cmd.Console => c.Arg(1) == 2 && (c.Arg(0) >> 8 & 15) == 0 && (c.Arg(2) & 1) != 0,
        _ => false,
    };

    private static bool Held(ReadOnlySpan<byte> raw)
    {
        for (int at = raw.IndexOf((byte)'\\'); at >= 0 && at + 2 < raw.Length; at = raw.IndexOf((byte)'\\'))
        {
            if (raw[at + 2] == '[' && (raw[at + 1] | 32) is 'v' or 'n' or 't') return true;
            raw = raw[(at + 1)..];
        }
        return false;
    }

    public static string? Expanded(EventCommand c, Encoding encoding)
    {
        if (!Held(c.RawText) || !Expands(c)) return null;
        string text = c.Text(encoding);
        if (c.Code == Cmd.ProcessJson) return TextPieces.Cut(text, [c.Arg(9), 0])[0];
        if (c.Code != Cmd.ShowStringPicture) return text;
        var (modes, texts) = TextPieces.Split(text);
        return modes[0] == 0 ? texts[0] : null;
    }

    public static bool Points(string text, int at) => at >= 3 && text[at - 3] == '\\' && text[at - 2] is 'V' or 'v' or 'T' or 't' && text[at - 1] == '[';
}
