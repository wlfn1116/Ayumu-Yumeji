using System.Globalization;
using System.Text;

namespace Ayumu_Yumeji.Lcf;

public static partial class EasyXml
{
    private sealed class XNode
    {
        public string Name = "";
        public int Id;
        public readonly StringBuilder Content = new();
        public readonly List<XNode> Kids = [];
        public string Text => Content.ToString();
    }

    private static XNode? Child(XNode? node, string name) => node?.Kids.FirstOrDefault(k => k.Name == name);

    private static XNode ParseXml(string s)
    {
        var stack = new Stack<XNode>();
        XNode? root = null;
        int i = s.Length > 0 && s[0] == '\uFEFF' ? 1 : 0;
        bool Starts(string mark) => string.CompareOrdinal(s, i, mark, 0, mark.Length) == 0;
        while (i < s.Length)
        {
            if (s[i] != '<')
            {
                int end = s.IndexOf('<', i);
                if (end < 0) end = s.Length;
                if (stack.Count > 0) Unescape(s.AsSpan(i, end - i), stack.Peek().Content);
                i = end;
            }
            else if (Starts("<?")) i = Skip(s, i, "?>");
            else if (Starts("<!--")) i = Skip(s, i, "-->");
            else if (Starts("<![CDATA["))
            {
                int end = s.IndexOf("]]>", i, StringComparison.Ordinal);
                if (end < 0) throw new InvalidDataException("The XML has a CDATA section that never ends.");
                if (stack.Count > 0) stack.Peek().Content.Append(s, i + 9, end - i - 9);
                i = end + 3;
            }
            else if (Starts("<!")) i = Skip(s, i, ">");
            else if (Starts("</"))
            {
                if (!stack.TryPop(out var open)) throw new InvalidDataException("The XML has an end tag with nothing open.");
                int end = Skip(s, i, ">");
                if (!s.AsSpan(i + 2, end - i - 3).TrimEnd().SequenceEqual(open.Name)) throw new InvalidDataException($"The XML closes {open.Name} with another end tag.");
                i = end;
            }
            else
            {
                var node = ReadTag(s, ref i, out bool closed);
                if (stack.Count > 0) stack.Peek().Kids.Add(node);
                else root ??= node;
                if (!closed) stack.Push(node);
            }
        }
        if (stack.TryPeek(out var left)) throw new InvalidDataException($"The XML ends before {left.Name} is closed.");
        return root ?? throw new InvalidDataException("The XML has no element.");
    }

    private static XNode ReadTag(string s, ref int at, out bool closed)
    {
        int j = at + 1;
        while (j < s.Length && !char.IsWhiteSpace(s[j]) && s[j] != '/' && s[j] != '>') j++;
        var node = new XNode { Name = s[(at + 1)..j] };
        closed = false;
        while (true)
        {
            while (j < s.Length && char.IsWhiteSpace(s[j])) j++;
            if (j >= s.Length) throw new InvalidDataException("The XML ends inside a tag.");
            if (s[j] == '>') break;
            if (s[j] == '/')
            {
                closed = true;
                j++;
                continue;
            }
            int eq = s.IndexOf('=', j);
            if (eq < 0) throw new InvalidDataException("The XML has an attribute without a value.");
            string attribute = s[j..eq].Trim();
            int open = eq + 1;
            while (open < s.Length && char.IsWhiteSpace(s[open])) open++;
            char quote = open < s.Length ? s[open] : '\0';
            int close = quote is '"' or '\'' ? s.IndexOf(quote, open + 1) : -1;
            if (close < 0) throw new InvalidDataException("The XML has an attribute without a closing quote.");
            if (attribute == "id") node.Id = ParseInt(s[(open + 1)..close]);
            j = close + 1;
        }
        at = j + 1;
        return node;
    }

    private static int Skip(string s, int from, string end)
    {
        int at = s.IndexOf(end, from, StringComparison.Ordinal);
        if (at < 0) throw new InvalidDataException("The XML ends inside a tag.");
        return at + end.Length;
    }

    private static void Unescape(ReadOnlySpan<char> text, StringBuilder into)
    {
        int amp = text.IndexOf('&');
        while (amp >= 0)
        {
            into.Append(text[..amp]);
            int semi = text[amp..].IndexOf(';');
            if (semi < 0) throw new InvalidDataException("The XML has an & that no ; ends.");
            var entity = text.Slice(amp + 1, semi - 1);
            if (entity.SequenceEqual("lt")) into.Append('<');
            else if (entity.SequenceEqual("gt")) into.Append('>');
            else if (entity.SequenceEqual("amp")) into.Append('&');
            else if (entity.SequenceEqual("quot")) into.Append('"');
            else if (entity.SequenceEqual("apos")) into.Append('\'');
            else if (entity.Length > 1 && entity[0] == '#')
            {
                bool hex = entity[1] is 'x' or 'X';
                if (!int.TryParse(entity[(hex ? 2 : 1)..], hex ? NumberStyles.AllowHexSpecifier : NumberStyles.None, CultureInfo.InvariantCulture, out int code) ||
                    code < 0 || code > 0x10FFFF || code is >= 0xD800 and <= 0xDFFF)
                    throw new InvalidDataException("The XML has a character reference that is not a character.");
                into.Append(char.ConvertFromUtf32(code));
            }
            else throw new InvalidDataException($"The XML has an entity, &{entity}; , that it does not define.");
            text = text[(amp + semi + 1)..];
            amp = text.IndexOf('&');
        }
        into.Append(text);
    }

    private static int ParseInt(string text)
    {
        int i = 0;
        while (i < text.Length && char.IsWhiteSpace(text[i])) i++;
        bool negative = i < text.Length && text[i] == '-';
        if (i < text.Length && text[i] is '-' or '+') i++;
        long value = 0;
        for (; i < text.Length && text[i] is >= '0' and <= '9'; i++) value = unchecked(value * 10 + (text[i] - '0'));
        return unchecked((int)(negative ? -value : value));
    }

    private static string[] Tokens(string text) => text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    private static int[] Numbers(string text, string kind) =>
        [.. Tokens(text).Select(t => kind == "b" ? (t == "T" ? 1 : 0) : ParseInt(t))];

    private static string Restore(string text)
    {
        if (text.AsSpan().IndexOfAnyInRange('\uE000', '\uE03F') < 0) return text;
        var sb = new StringBuilder(text.Length);
        foreach (char c in text) sb.Append(c is >= '\uE000' and <= '\uE03F' ? (char)(c - 0xE000) : c);
        return sb.ToString();
    }

    private static SV ReadNode(XStruct def, XNode node, bool k3)
    {
        var v = NewStruct(def, k3);
        v.Id = node.Id;
        foreach (var kid in node.Kids)
            if (def.ByName.TryGetValue(kid.Name, out int at)) v.V[at] = ReadFieldXml(def.Fields[at], kid, k3, v.V[at]);
        return v;
    }

    private static string TextOf(XNode node, string child) => Child(node, child)?.Text ?? "";

    private static int NumberOf(XNode node, string child) => ParseInt(TextOf(node, child));

    private static bool Yes(XNode node) => Tokens(node.Text) is ["T", ..];

    private static object? ReadFieldXml(XField f, XNode node, bool k3, object? fallback) => f.Kind switch
    {
        'I' => ParseInt(node.Text),
        'B' => Yes(node) ? 1 : 0,
        'T' => Restore(node.Text),
        'S' => Child(node, f.Of) is { } inner ? ReadNode(Structs[f.Of], inner, k3) : fallback,
        'A' => node.Kids.Where(kid => kid.Name == f.Of).Select(kid => ReadNode(Structs[f.Of], kid, k3)).ToList(),
        'V' => Numbers(node.Text, f.Of),
        'C' => node.Kids.Where(kid => kid.Name == "EventCommand").Select(ReadCommandXml).ToList(),
        'M' => node.Kids.Where(kid => kid.Name == "MoveCommand").Select(ReadMoveXml).ToList(),
        'F' => Child(node, f.Of) is { } flags ? ReadFlagsXml(FlagSets[f.Of], flags) : fallback,
        'P' => Child(node, "Parameters") is { } parameters ? ParameterNames.Select(name => Numbers(TextOf(parameters, name), "i")).ToArray() : fallback,
        'Q' => Child(node, "Equipment") is { } equipment ? EquipmentNames.Select(name => NumberOf(equipment, name)).ToArray() : fallback,
        'R' => Child(node, "Rect") is { } rect ? RectNames.Select(name => NumberOf(rect, name)).ToArray() : fallback,
        _ => null,
    };

    private static XCommand ReadCommandXml(XNode node) =>
        new(NumberOf(node, "code"), NumberOf(node, "indent"), Restore(TextOf(node, "string")), Numbers(TextOf(node, "parameters"), "i"));

    private static MoveStep ReadMoveXml(XNode node) =>
        new(NumberOf(node, "command_id"), NumberOf(node, "parameter_a"), NumberOf(node, "parameter_b"), NumberOf(node, "parameter_c"),
            Restore(TextOf(node, "parameter_string")));

    private static bool[] ReadFlagsXml(XFlags set, XNode node)
    {
        bool[] flags = new bool[set.Names.Length];
        foreach (var kid in node.Kids)
            if (Array.IndexOf(set.Names, kid.Name) is >= 0 and var at) flags[at] = Yes(kid);
        return flags;
    }

    private static TreeV ReadTreeXml(XNode root, bool k3)
    {
        var node = Child(root, "TreeMap") ?? throw new InvalidDataException("The XML has no TreeMap element.");
        var tree = new TreeV { Start = NewStruct(Structs["Start"], k3) };
        foreach (var kid in node.Kids)
        {
            switch (kid.Name)
            {
                case "maps":
                    tree.Maps = [.. kid.Kids.Where(k => k.Name == "MapInfo").Select(k => ReadNode(Structs["MapInfo"], k, k3))];
                    break;
                case "tree_order": tree.Order = Numbers(kid.Text, "i"); break;
                case "active_node": tree.Active = ParseInt(kid.Text); break;
                case "start":
                    if (Child(kid, "Start") is { } start) tree.Start = ReadNode(Structs["Start"], start, k3);
                    break;
            }
        }
        return tree;
    }
}
