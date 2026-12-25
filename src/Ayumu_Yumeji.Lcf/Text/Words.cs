namespace Ayumu_Yumeji.Lcf;

public static class Words
{
    public static bool SaysPatch { get; set; } = true;

    public static string Delta => SaysPatch ? "patch" : "delta";

    public static string TheDelta => SaysPatch ? "the patch" : "the delta";

    public const string None = "(none)", Silence = "(OFF)";
    internal const string NoPicture = "(no picture)";

    public static string Capital(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];

    public static string Small(string text) => text.Length > 1 && char.IsLower(text[1]) ? char.ToLowerInvariant(text[0]) + text[1..] : text;

    public static string Numbered(int id, string? name) => $"{id:0000} {name}".TrimEnd();

    public static string Named(string[] names, int at) => at >= 0 && at < names.Length ? names[at] : at.ToString();

    public static readonly char[] Blanks = [' ', (char)0x3000];

    public static (string First, string After) Broken(string text, int fits)
    {
        if (fits > 1 && char.IsHighSurrogate(text[fits - 1])) fits--;
        int blank = text.LastIndexOfAny(Blanks, Math.Min(fits, text.Length - 1));
        if (blank >= fits / 2 && blank > 0) fits = blank;
        return (text[..fits].TrimEnd(Blanks), text[fits..].TrimStart(Blanks));
    }

    public static string Listed(IEnumerable<string> names, int most = 8)
    {
        string[] all = [.. names];
        return all.Length <= most ? string.Join(", ", all) : $"{string.Join(", ", all.Take(most))} and {all.Length - most} more";
    }

    public static string Plural(string one) =>
        one.EndsWith("ch", StringComparison.Ordinal) || one.EndsWith("sh", StringComparison.Ordinal) || one.EndsWith('s') || one.EndsWith('x') ? $"{one}es" : $"{one}s";

    public static string Counted(int count, string one) => $"{count} {(count == 1 ? one : Plural(one))}";

    private const int MostSaid = 60;

    internal static string Changed(string name, string was, string now) =>
        was == now || was.Length > MostSaid || now.Length > MostSaid ? name : $"{name} ({Bare(was)} \u2192 {Bare(now)})";

    private static string Bare(string value) => value is "" or None ? "none" : value is Silence or NoPicture ? value[1..^1] : value;
}
