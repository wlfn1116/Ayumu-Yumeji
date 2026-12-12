using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

namespace Ayumu_Yumeji.Lcf;

public static partial class CommandScript
{
    private static readonly Dictionary<int, string> NameOf = [];
    private static readonly Dictionary<string, int> CodeOf = new(StringComparer.OrdinalIgnoreCase);

    static CommandScript()
    {
        foreach (var field in typeof(Cmd).GetFields(BindingFlags.Public | BindingFlags.Static))
            if (field is { IsLiteral: true } && field.FieldType == typeof(int) && field.GetRawConstantValue() is int code)
            {
                NameOf.TryAdd(code, field.Name);
                CodeOf.TryAdd(field.Name, code);
            }
    }

    public static string Write(IReadOnlyList<EventCommand> commands, Encoding encoding)
    {
        var text = new StringBuilder();
        foreach (var c in commands)
        {
            text.Append(' ', Math.Max(0, c.Indent) * 2);
            text.Append(NameOf.TryGetValue(c.Code, out string? name) ? name : "#" + c.Code);
            text.Append('(').AppendJoin(", ", c.Args).Append(')');
            if (c.RawText.Length > 0) text.Append(" \"").Append(Escape(encoding.GetString(c.RawText))).Append('"');
            text.Append('\n');
        }
        return text.ToString();
    }

    public static EventCommand[]? Read(string text, Encoding encoding, out string problem)
    {
        var commands = new List<EventCommand>();
        string[] lines = text.Replace("\r\n", "\n").Split('\n');
        for (int number = 1; number <= lines.Length; number++)
        {
            string line = lines[number - 1].TrimEnd();
            if (line.Length == 0) continue;
            int spaces = line.Length - line.TrimStart(' ').Length;
            if (spaces % 2 != 0)
            {
                problem = $"Line {number}: each level of nesting is two spaces.";
                return null;
            }
            var match = LinePattern().Match(line.TrimStart(' '));
            if (!match.Success)
            {
                problem = $"Line {number}: a name, its numbers in brackets, and any text in quotes were expected.";
                return null;
            }
            string name = match.Groups["name"].Value;
            int code = name.StartsWith('#') ? (int.TryParse(name[1..], out int given) ? given : -1) : CodeOf.GetValueOrDefault(name, -1);
            if (code < 0)
            {
                problem = $"Line {number}: no command is called {name}.";
                return null;
            }
            var args = new List<int>();
            foreach (string part in match.Groups["args"].Value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                if (!int.TryParse(part, out int value))
                {
                    problem = $"Line {number}: {part} is not a whole number.";
                    return null;
                }
                args.Add(value);
            }
            byte[] carried = match.Groups["text"].Success ? encoding.GetBytes(Unescape(match.Groups["text"].Value)) : [];
            commands.Add(new EventCommand(code, spaces / 2, carried, [.. args]));
        }
        if (commands.Count == 0 || commands[^1] is not { Code: Cmd.EmptyLine, Indent: 0 }) commands.Add(new EventCommand(Cmd.EmptyLine, 0, [], []));
        problem = "";
        return [.. commands];
    }

    private static string Escape(string text)
    {
        var escaped = new StringBuilder(text.Length);
        foreach (char c in text)
            escaped.Append(c switch { '\\' => "\\\\", '"' => "\\\"", '\n' => "\\n", '\r' => "\\r", '\t' => "\\t", _ => c.ToString() });
        return escaped.ToString();
    }

    private static string Unescape(string text)
    {
        var plain = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] != '\\' || i + 1 == text.Length)
            {
                plain.Append(text[i]);
                continue;
            }
            char next = text[++i];
            plain.Append(next switch { 'n' => '\n', 'r' => '\r', 't' => '\t', _ => next });
        }
        return plain.ToString();
    }

    [GeneratedRegex("""^(?<name>#\d+|[A-Za-z]\w*)\((?<args>[-\d,\s]*)\)(?:\s+"(?<text>(?:[^"\\]|\\.)*)")?$""")]
    private static partial Regex LinePattern();
}
