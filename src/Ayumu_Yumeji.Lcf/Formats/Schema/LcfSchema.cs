namespace Ayumu_Yumeji.Lcf;

public enum FieldKind
{
    Number,
    Flag,
    Text,
    Choice,
    Reference,
    Struct,
    Records,
    Numbers,
    Bits,
    Commands,
    Parameters,
    Equipment,
    Flags,
    Unknown,
}

public sealed class FieldDef
{
    public int Id { get; init; }
    public string Key { get; init; } = "";
    public string Label { get; init; } = "";
    public string Label2003 { get; init; } = "";
    public FieldKind Kind { get; init; }
    public string Of { get; init; } = "";
    public int Default { get; init; }
    public int Default2003 { get; init; }
    public string DefaultText { get; init; } = "";
    public int CountId { get; init; }
    public bool Only2003 { get; init; }
    public string Index { get; init; } = "";
    public bool Joined { get; init; }
    public bool StartsWithNone => Key == "class_set";
    public bool IsWorn => Kind == FieldKind.Reference && Index == "Worn";

    public int DefaultFor(bool is2003) => is2003 ? Default2003 : Default;

    public string LabelFor(bool is2003) => is2003 ? Label2003 : Label;
}

public sealed class StructDef(string name, IReadOnlyList<FieldDef> fields)
{
    public string Name { get; } = name;
    public IReadOnlyList<FieldDef> Fields { get; } = fields;
    private readonly Dictionary<string, FieldDef> _byKey = fields.ToDictionary(f => f.Key);
    private readonly Dictionary<int, FieldDef> _byNumber =
        fields.GroupBy(f => f.Id).Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => g.First());

    public FieldDef? Field(string key) => _byKey.GetValueOrDefault(key);

    public FieldDef? Field(int number) => _byNumber.GetValueOrDefault(number);

    public bool IsSize(int number) => Fields.Any(field => field.CountId == number);
}

public static partial class LcfSchema
{
    private static readonly Dictionary<string, StructDef> Structs = [];
    private static readonly Dictionary<string, (string Label, bool Only2003)[]> FlagSets = [];
    private static readonly Dictionary<string, (int Value, string Name, string Name2003)[]> ChoiceSets = [];
    private static readonly StructDef None = new("", []);

    public static StructDef Struct(string name) => Structs.GetValueOrDefault(name, None);

    public static IReadOnlyList<(string Label, bool Only2003)> Flags(string name) => FlagSets.GetValueOrDefault(name) ?? [];

    public static string[] Choices(string name, bool is2003 = false) => [.. ChoiceSets[name].Select(choice => is2003 ? choice.Name2003 : choice.Name)];

    public static string? Choice(string name, int value, bool is2003)
    {
        foreach (var choice in ChoiceSets.GetValueOrDefault(name) ?? [])
            if (choice.Value == value) return is2003 ? choice.Name2003 : choice.Name;
        return null;
    }

    private static (string, string) Versions(string text) => text.Split('~') is [var older, var newer] ? (older, newer) : (text, text);

    static LcfSchema()
    {
        string open = "";
        char kind = ' ';
        var fields = new List<FieldDef>();
        var flags = new List<(string, bool)>();
        var choices = new List<(int, string, string)>();
        void Close()
        {
            if (open.Length == 0) return;
            if (kind == '#') Structs[open] = new StructDef(open, [.. fields]);
            else if (kind == '&') FlagSets[open] = [.. flags];
            else ChoiceSets[open] = [.. choices];
            fields.Clear();
            flags.Clear();
            choices.Clear();
        }
        foreach (string line in Data.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (line[0] is '#' or '%' or '&')
            {
                Close();
                (kind, open) = (line[0], line[1..]);
                continue;
            }
            if (line[0] == '=') continue;
            string[] part = line.Split('|');
            var (label, label2003) = Versions(part[^1].TrimStart('+'));
            if (kind == '&') flags.Add((part[0], part[1] == "1"));
            else if (kind == '%') choices.Add((int.Parse(part[0]), label, label2003));
            else
            {
                var what = part[2] switch
                {
                    "I" => FieldKind.Number, "B" => FieldKind.Flag, "T" => FieldKind.Text, "E" => FieldKind.Choice, "R" => FieldKind.Reference,
                    "S" => FieldKind.Struct, "A" => FieldKind.Records, "V" => FieldKind.Numbers, "M" => FieldKind.Bits, "C" => FieldKind.Commands,
                    "P" => FieldKind.Parameters, "Q" => FieldKind.Equipment, "F" => FieldKind.Flags, _ => FieldKind.Unknown,
                };
                bool text = what is FieldKind.Text or FieldKind.Numbers;
                int first = !text && int.TryParse(part[4], out int a) ? a : 0;
                fields.Add(new FieldDef
                {
                    Id = int.Parse(part[0]), Key = part[1], Kind = what, Of = part[3], Default = first,
                    Default2003 = !text && int.TryParse(part[5], out int b) ? b : first, DefaultText = text ? part[4] : "",
                    CountId = int.TryParse(part[6], out int count) ? count : 0, Only2003 = part[7] == "1", Index = part[8], Label = label, Label2003 = label2003,
                    Joined = part[9].StartsWith('+'),
                });
            }
        }
        Close();
    }
}
