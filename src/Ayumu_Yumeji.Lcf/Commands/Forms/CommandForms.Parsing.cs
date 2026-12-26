using System.Text.RegularExpressions;

namespace Ayumu_Yumeji.Lcf;

public static partial class CommandForms
{
    private static void Parse()
    {
        string table = (Table + "\n" + Beyond() + "\n" + Maniac()).Replace("{who}", Who).Replace("{hides}", Hides).Replace("{shows}", Shows).Replace("{enemies}", Enemies)
                                                 .Replace("{compare}", Compare).Replace("{others}", Others);
        foreach (string line in Lines(table)) Parse(SplitOutside(line, ';'));
    }

    private static void Parse(string[] parts)
    {
        bool for2003 = CutEnd(ref parts[0], "/3");
        int code = int.Parse(parts[0]);

        string text = parts.Length > 1 ? parts[1] : "";
        bool lines = CutEnd(ref text, "*");
        int textIndex = -1;
        if (text.IndexOf('#') is >= 0 and var hash) (text, textIndex) = (text[..hash], int.Parse(text[(hash + 1)..]));
        string folder = "";
        if (text.IndexOf('@') is >= 0 and var at) (text, folder) = (text[..at], text[(at + 1)..]);
        bool hasText = text.Length > 0 || folder.Length > 0 || lines;

        var all = new List<ParamDef>();
        int textAfter = 0;
        var textWhen = new List<Condition[]>();
        for (int i = 2; i < parts.Length; i++)
        {
            string part = parts[i];
            var when = Conditions(ref part);
            if (part != "*")
            {
                all.Add(Param(part, when));
                continue;
            }
            if (textWhen.Count == 0) textAfter = all.Count;
            hasText = true;
            textWhen.Add(when);
        }
        (for2003 ? Defs2003 : Defs)[code] =
            new CommandDef(code, text, folder, lines, [.. all]) { HasText = hasText, TextIndex = textIndex, TextAfter = textAfter, TextWhen = [.. textWhen] };
    }

    private static bool CutEnd(ref string text, string mark)
    {
        if (!text.EndsWith(mark, StringComparison.Ordinal)) return false;
        text = text[..^mark.Length];
        return true;
    }

    private static string CutAfter(ref string text, char mark)
    {
        int at = text.LastIndexOf(mark);
        if (at <= text.LastIndexOf(')')) return "";
        string after = text[(at + 1)..];
        text = text[..at];
        return after;
    }

    private static Condition[] Conditions(ref string part)
    {
        var conditions = new List<Condition>();
        for (int mark = part.LastIndexOf('@'); mark > part.LastIndexOf(')') && mark > part.LastIndexOf(':'); mark = part.LastIndexOf('@'))
        {
            string[] when = part[(mark + 1)..].Split('=');
            conditions.Insert(0, new Condition(Slotted(when[0]), when[1] == "*" ? [Nonzero] : [.. when[1].Split(',').Select(int.Parse)]));
            part = part[..mark];
        }
        return [.. conditions];
    }

    [GeneratedRegex(@"\{([^{}|;]*)\|\|([^{}|;]*)\}")]
    private static partial Regex Alternatives();

    private static IEnumerable<string> Lines(string table)
    {
        foreach (string raw in table.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0) continue;
            if (!Alternatives().IsMatch(line))
            {
                yield return line;
                continue;
            }
            yield return Alternatives().Replace(line, match => match.Groups[1].Value);
            int code = line.IndexOf(';');
            yield return line[..code] + "/3" + Alternatives().Replace(line[code..], match => match.Groups[2].Value);
        }
    }

    private static int[] Moved(int count, string moves)
    {
        if (moves.Length == 0) return [];
        var order = Enumerable.Range(0, count).ToList();
        foreach (string move in moves.Split(','))
        {
            string[] pair = move.Split('>');
            int item = int.Parse(pair[0]);
            order.Remove(item);
            order.Insert(order.IndexOf(int.Parse(pair[1])) + 1, item);
        }
        return [.. order];
    }

    private static ParamDef Param(string part, Condition[] when)
    {
        string[] fields = SplitOutside(part, ':');
        var slot = Slotted(fields[0]);
        string kind = string.Join(':', fields[2..]);
        bool plain = CutEnd(ref kind, "-"), maniac = CutEnd(ref kind, "?"), newer = CutEnd(ref kind, "!!"), only2003 = newer || CutEnd(ref kind, "!");
        string moves = CutAfter(ref kind, '/'), absent = CutAfter(ref kind, '^'), inner = "", use = "";
        int until = -1;
        if (kind.IndexOf('(') is >= 0 and var open) (kind, inner) = (kind[..open], kind[(open + 1)..^1]);
        if (kind.IndexOf("..", StringComparison.Ordinal) is >= 0 and var dots) (kind, until) = (kind[..dots], int.Parse(kind[(dots + 2)..]));
        if (kind.IndexOfAny(['<', '*', '~', '>']) is >= 0 and var mark) (kind, use) = (kind[..mark], kind[mark..]);
        var def = new ParamDef(slot.Index, "", KindOf(kind), [], when)
        {
            Nibble = slot.Nibble, Shift = slot.Shift, Width = slot.Width, Plain = plain, Maniac = maniac, Newer = newer, Only2003 = only2003,
            Absent = absent.Length > 0 ? int.Parse(absent) : 0, Until = until, Writes = use.StartsWith('<'), Points = use.StartsWith('*'), Through = use.StartsWith('~'), Pointed = Pointed(use),
            Ends = use == ">", Run = use switch { "<*" => -1, ['<', _, ..] => int.Parse(use[1..]), _ => 1 },
        };
        def = Detailed(Labelled(def, fields[1]), inner);
        return def with { Order = Moved(def.Choices.Length, moves) };
    }

    private static string Pointed(string use)
    {
        string target = use.TrimStart('*', '~') switch { "S" => "Switch ID", "Str" => "String ID", _ => "Variable ID" };
        return use.StartsWith("**", StringComparison.Ordinal) || use.StartsWith("~~", StringComparison.Ordinal) ? $"{target} from variable ID" : target;
    }

    private static ParamKind KindOf(string kind) => kind switch
    {
        "B" => ParamKind.Flag, "C" => ParamKind.Choice, "O" => ParamKind.Options, "P" => ParamKind.Slider, "Q" => ParamKind.Time,
        "S" => ParamKind.Switch, "V" => ParamKind.Variable, "I" => ParamKind.Item, "A" => ParamKind.Actor, "K" => ParamKind.Skill,
        "D" => ParamKind.State, "E" => ParamKind.CommonEvent, "G" => ParamKind.Animation, "L" => ParamKind.Tileset,
        "T" => ParamKind.Target, "J" => ParamKind.Event, "R" => ParamKind.Troop, "W" => ParamKind.Place, "H" => ParamKind.Square,
        "U" => ParamKind.Tile, "Y" => ParamKind.Class, "X" => ParamKind.BattleCommand, "Z" => ParamKind.Terrain,
        "M" => ParamKind.TintSample, "F" => ParamKind.FlashSample, "Str" => ParamKind.StringVariable, "Events" => ParamKind.Events,
        "Results" => ParamKind.Results, "Rest" => ParamKind.Rest, "Part" => ParamKind.Part, "Segment" => ParamKind.Segment,
        "Expr" => ParamKind.Expression, "ExprTail" => ParamKind.ExpressionTail, "ExprList" => ParamKind.ExpressionList, _ => ParamKind.Number,
    };

    private static ParamDef Labelled(ParamDef def, string label)
    {
        bool sameRow = label.StartsWith('+');
        if (sameRow) label = label[1..];
        string after = "", group = "";
        if (label.IndexOf('>') is >= 0 and var arrow) (label, after) = (label[..arrow], label[(arrow + 1)..]);
        if (label.IndexOf('|') is >= 0 and var bar) (group, label) = (label[..bar], label[(bar + 1)..]);
        return def with { Label = label, Group = group, SameRow = sameRow, After = after };
    }

    private static ParamDef Detailed(ParamDef def, string inner)
    {
        if (inner.Length == 0) return def;
        switch (def.Kind)
        {
            case ParamKind.Choice or ParamKind.Options:
                return Choosing(def, [.. inner.Split(';')]);
            case ParamKind.BattleCommand or ParamKind.Class or ParamKind.Terrain or ParamKind.Variable or ParamKind.Tileset or ParamKind.CommonEvent:
                return def with { Zero = $"({inner})" };
            case ParamKind.Flag:
                return def with { Mask = int.Parse(inner) };
            case ParamKind.Actor when inner.StartsWith('='):
                string[] entry = inner[1..].Split(';');
                return def with { ZeroIs = int.Parse(entry[0]), Zero = entry[1] };
            case ParamKind.Events or ParamKind.Results:
                return def with { Counted = int.Parse(inner) };
            case ParamKind.Part or ParamKind.Segment:
                string[] held = inner.Split(';');
                return def with { Reference = held[0].Length > 0 ? int.Parse(held[0]) : -1, Folder = held[1] };
            default:
                return Bounded(def, inner.Split(','));
        }
    }

    private static ParamDef Choosing(ParamDef def, List<string> entries)
    {
        int first = 0;
        if (entries[0].StartsWith('='))
        {
            first = int.Parse(entries[0][1..]);
            entries.RemoveAt(0);
        }
        return def with
        {
            First = first, Choices = [.. entries.Select(entry => entry.TrimStart('!', '?'))], ChoiceOnly2003 = [.. entries.Select(entry => entry.StartsWith('!'))],
            ChoiceNewer = [.. entries.Select(entry => entry.StartsWith("!!", StringComparison.Ordinal))], ChoiceManiac = [.. entries.Select(entry => entry.StartsWith('?'))],
        };
    }

    private static ParamDef Bounded(ParamDef def, string[] bounds)
    {
        bool numbering = bounds[1] == "#";
        return def with
        {
            Numbering = numbering, Below = bounds[0].StartsWith('+'), Past = bounds[1].EndsWith('+'),
            Min = int.Parse(bounds[0].TrimStart('+')), Max = numbering ? 0 : int.Parse(bounds[1].TrimEnd('+')),
            After = bounds.Length > 2 ? bounds[2] : def.After, Scale = bounds.Length > 3 ? int.Parse(bounds[3]) : 1,
        };
    }

    private static Slot Slotted(string spec)
    {
        string[] shifted = spec.Split('+'), nibbled = shifted[0].Split('.'), wide = nibbled.Length > 1 ? nibbled[1].Split('x') : [];
        return new Slot(int.Parse(nibbled[0]), wide.Length > 0 ? int.Parse(wide[0]) : -1, shifted.Length > 1 ? int.Parse(shifted[1]) : -1,
                        wide.Length > 1 ? int.Parse(wide[1]) : 1);
    }

    private static string[] SplitOutside(string line, char separator)
    {
        var parts = new List<string>();
        int depth = 0, start = 0;
        for (int i = 0; i < line.Length; i++)
        {
            if (line[i] == '(') depth++;
            else if (line[i] == ')') depth--;
            else if (line[i] == separator && depth == 0)
            {
                parts.Add(line[start..i]);
                start = i + 1;
            }
        }
        parts.Add(line[start..]);
        return [.. parts];
    }
}
