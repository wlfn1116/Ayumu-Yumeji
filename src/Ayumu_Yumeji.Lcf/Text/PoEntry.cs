using System.Text;
using System.Text.RegularExpressions;

namespace Ayumu_Yumeji.Lcf;

public readonly record struct PoText(string Text, bool Changed, string Previous, string Remarks = "");

public sealed partial class PoEntry
{
    public List<string> Notes { get; } = [];
    public string? Context { get; init; }
    public string Original { get; init; } = "";
    public string Text { get; private set; } = "";
    public bool Fuzzy { get; private set; }
    public string Previous { get; private set; } = "";
    public bool Edited { get; private set; }
    internal string[] Comments = [], Flags = [];
    internal ReadOnlyMemory<byte> Raw;
    private string _remarks = "", _fromText = "";
    private bool _fromFuzzy, _rewrite;

    public bool Translated => Text.Length > 0;

    public bool Done => Wanted && Translated && !Fuzzy;

    public bool Wanted { get; internal set; } = true;

    private (int Event, int Page, int Line)[]? _places;
    private int _command = -1;

    [GeneratedRegex(@"\\(?:[A-Za-z](?:\[(?:[^\[\]]|\[[^\]]*\])*\])?|.)")]
    internal static partial Regex ControlCode();

    internal static bool HasText(string original, bool plainNeedsNone)
    {
        int from = 0;
        foreach (var code in ControlCode().EnumerateMatches(original))
        {
            if (Letters(original.AsSpan(from, code.Index - from), plainNeedsNone)) return true;
            from = code.Index + code.Length;
        }
        return Letters(original.AsSpan(from), plainNeedsNone);
    }

    private static bool Letters(ReadOnlySpan<char> text, bool plainNeedsNone)
    {
        foreach (char c in text)
            if (char.IsLetter(c) && (!plainNeedsNone || c > 0x7F)) return true;
        return false;
    }

    internal static PoEntry Fresh(string? context, string original) => new() { Context = context, Original = original, Edited = true };

    internal PoEntry Carrying(PoEntry translated, PoEntry slot, bool changed)
    {
        var entry = new PoEntry { Context = Context, Original = Original };
        entry.Notes.AddRange(Notes);
        (entry.Comments, entry.Flags) = (slot.Comments, translated.Flags);
        (entry.Text, entry.Fuzzy, entry.Previous, entry._remarks) = changed ? translated.Carried(Original) : translated.Held;
        entry.Edited = true;
        return entry;
    }

    internal void Loaded(PoText text, bool rewrite)
    {
        (Text, Fuzzy, Previous, _remarks) = text;
        (_fromText, _fromFuzzy, _rewrite) = (Text, Fuzzy, rewrite);
        Edited = rewrite;
    }

    internal void Written()
    {
        Raw = Encoding.UTF8.GetBytes(Layout());
        (_fromText, _fromFuzzy, _rewrite, Edited) = (Text, Fuzzy, false, false);
    }

    internal PoText Held
    {
        get => new(Text, Fuzzy, Previous, _remarks);
        set
        {
            (Text, Fuzzy, Previous, _remarks) = value;
            Edited = _rewrite || Text != _fromText || Fuzzy != _fromFuzzy;
        }
    }

    internal PoText Carried(string original)
    {
        string from = Fuzzy && Previous.Length > 0 ? Previous : Original;
        return from == original ? new(Text, false, "") : new(Text, true, from, _remarks);
    }

    public void SetText(string text)
    {
        text = text.Replace("\r", "");
        if (text != Text) Held = new(text, false, "");
    }

    public void SetChanged(bool changed)
    {
        if (changed != Fuzzy) Held = new(Text, changed, changed ? Previous : "");
    }

    internal ReadOnlySpan<byte> Stored() => Edited || Raw.IsEmpty ? Encoding.UTF8.GetBytes(Layout()) : Raw.Span;

    internal static string Escape(string text) => text.Replace("\\", "\\\\").Replace("\"", "\\\"");

    internal static string Quoted(string key, string text, string lead = "")
    {
        var lines = text.Split('\n');
        if (lines.Length == 1) return $"{lead}{key} \"{Escape(text)}\"";
        var block = new StringBuilder(lead).Append(key).Append(" \"\"");
        for (int i = 0; i < lines.Length; i++)
            block.Append('\n').Append(lead).Append('"').Append(Escape(lines[i])).Append(i < lines.Length - 1 ? "\\n\"" : "\"");
        return block.ToString();
    }

    internal string Layout()
    {
        var text = new StringBuilder();
        foreach (string comment in Comments) text.Append(comment).Append('\n');
        foreach (string note in Notes) text.Append("#. ").Append(note).Append('\n');
        if (Fuzzy || Flags.Length > 0) text.Append("#, ").AppendJoin(", ", (Fuzzy ? new[] { "fuzzy" } : []).Concat(Flags)).Append('\n');
        text.Append(_remarks);
        if (Fuzzy && Previous.Length > 0) text.Append(Quoted("msgid", Previous, "#| ")).Append('\n');
        if (Context != null) text.Append("msgctxt \"").Append(Escape(Context).Replace("\n", "\\n")).Append("\"\n");
        return text.Append(Quoted("msgid", Original)).Append('\n').Append(Quoted("msgstr", Text)).ToString();
    }

    [GeneratedRegex(@"^ID ([0-9]{1,9})(?:, Page ([0-9]{1,9}))?(?:, Line ([0-9]{1,9}))?(?![0-9])")]
    private static partial Regex PlaceNote();

    public IReadOnlyList<(int Event, int Page, int Line)> Places => _places ??=
    [
        .. Notes.Select(note => PlaceNote().Match(note)).Where(m => m.Success).Select(m =>
            (int.Parse(m.Groups[1].Value), m.Groups[2].Success ? int.Parse(m.Groups[2].Value) : 0, m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : 0)),
    ];

    public (int Event, int Page, int Line) Place => Places.Count > 0 ? Places[0] : default;

    public int Command => _command >= 0 ? _command : _command = FindCommand();

    private int FindCommand()
    {
        if (Place.Line == 0) return 0;
        foreach (string note in Notes.Skip(1))
        {
            if (note.StartsWith("Choice", StringComparison.Ordinal)) return Cmd.ShowChoice;
            if (note.StartsWith("ChangeHeroName", StringComparison.Ordinal)) return Cmd.HeroName;
            if (note.StartsWith("ChangeHeroTitle", StringComparison.Ordinal)) return Cmd.HeroTitle;
            if (note.StartsWith("Condition", StringComparison.Ordinal)) return Cmd.Branch;
            if (note.StartsWith("Show String Picture", StringComparison.Ordinal)) return Cmd.ShowStringPicture;
        }
        return Cmd.ShowMessage;
    }
}
