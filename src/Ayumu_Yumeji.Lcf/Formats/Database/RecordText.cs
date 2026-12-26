using System.Text;

namespace Ayumu_Yumeji.Lcf;

public sealed class RecordText(Func<string, int, string> nameOf, Encoding encoding, bool is2003)
{
    private const string None = Words.None, Silence = Words.Silence;
    private const int MostListed = 6, MostFields = 4;

    private static string Row(int id, string name) => name.Length > 0 ? $"{id:0000}: {name}" : $"{id:0000}";

    private string Line(string table, int id) => Row(id, nameOf(table, id));

    private string Named(string table, int id) => nameOf(table, id) is { Length: > 0 } name ? name : $"{id:0000}";

    private string Choice(string set, int value) => LcfSchema.Choice(set, value, is2003) ?? value.ToString();

    public string Name(RecordChange change)
    {
        if (change.Fields is not [var field, ..]) return "Other data";
        string label = field.LabelFor(is2003);
        if (change.List is not { Numbered: true } list) return label;
        int at = change.Place.Here;
        return $"{label}{(label.Contains(':') ? "," : ":")} {Entry(field, at, list.Here[at].Row ?? list.There[at].Row)}";
    }

    private string Entry(FieldDef field, int at, ChunkList? row) => field switch
    {
        { Kind: FieldKind.Parameters } => Words.Named(CommandText.Parameters, at),
        { Kind: FieldKind.Equipment } => Choice("Item_Type", at + 1),
        { Kind: FieldKind.Flags } when at < LcfSchema.Flags(field.Of).Count => LcfSchema.Flags(field.Of)[at].Label,
        { Kind: FieldKind.Flags } => $"{at + 1}",
        { StartsWithNone: true } => at > 0 ? Named(field.Index, at) : None,
        { Index.Length: > 0 } => Named(field.Index, at + 1),
        { Kind: FieldKind.Records } => Row(at + 1, NameOf(LcfSchema.Struct(field.Of), row)),
        _ => $"tile {at + 1}",
    };

    private string NameOf(StructDef def, ChunkList? row) => row != null && def.Field("name") is { } named ? row.Str(named.Id, encoding) : "";

    internal string Changed(RecordMerge merge, Func<RecordChange, bool> which) => Words.Listed(
        merge.Changes.OfType<RecordChange>().Where(which).GroupBy(change => change.Field).Select(field => Changed(merge, [.. field])).Distinct(), MostFields);

    private string Changed(RecordMerge merge, RecordChange[] changes)
    {
        var change = changes[0];
        int places = change.Commands?.Places.Count ?? change.Pages?.Slots.Count(slot => slot.Parts.Count > 0) ?? (changes.Length > 1 ? changes.Length : 0);
        return places > 0 ? $"{change.Fields[0].LabelFor(is2003)} ({Words.Counted(places, "change")})" : Words.Changed(Name(change), Value(merge, change, here: true), Value(merge, change, here: false));
    }

    public string Value(RecordMerge merge, RecordChange change, bool here)
    {
        return Say(full: Say(full: false, here, 0) == Say(full: false, !here, 0), here, here ? change.Place.Here : change.Place.There);

        string Say(bool full, bool mine, int first)
        {
            var (record, other) = mine ? (merge.Here, merge.There) : (merge.There, merge.Here);
            if (change.List != null) return Entries(change.Fields[0], change.Pieces(mine), change.Pieces(!mine), full, first);
            return change.Fields.Count > 0 ? Group(change.Fields, record, other, full) : mine == here ? "Different" : "";
        }
    }

    private string Entries(FieldDef field, IReadOnlyList<FieldPiece> pieces, IReadOnlyList<FieldPiece> others, bool full, int first)
    {
        var said = pieces.Select((piece, at) => (field.Of == "AnimationFrame" ? $"Frame {first + at + 1}, " : "") + Entry(field, piece, others.ElementAtOrDefault(at), full)).ToList();
        return said.Count == 0 ? None : field.Kind == FieldKind.Records ? string.Join("; ", said) : Words.Listed(said, MostListed);
    }

    internal string Entry(FieldDef field, int number) => Entry(field, FieldPiece.Of(number), null, full: false);

    private string Entry(FieldDef field, FieldPiece piece, FieldPiece? other, bool full) => field.Kind switch
    {
        FieldKind.Records => piece.Row == null ? None : Row(LcfSchema.Struct(field.Of), piece.Row, other?.Row, full),
        FieldKind.Parameters => Levels(piece.Curve!, other?.Curve),
        FieldKind.Equipment => piece.Number > 0 ? Line("Item", piece.Number) : None,
        FieldKind.Bits or FieldKind.Flags => YesOrNo(piece.Number),
        _ => field.Key switch
        {
            "state_ranks" or "attribute_ranks" => Words.Named(RecordFields.Ranks, piece.Number),
            "terrain_data" => Line("Terrain", piece.Number),
            "passable_data_lower" => Passage(piece.Number, upper: false),
            "passable_data_upper" => Passage(piece.Number, upper: true),
            _ => DbSections.Of(field.Index) != null || field.Index == "BattleCommand" ? Line(field.Index, piece.Number) : Choice(field.Index, piece.Number),
        },
    };

    private static string YesOrNo(int value) => value != 0 ? "Yes" : "No";

    private static string Levels(short[] curve, short[]? other) =>
        Words.Listed(Enumerable.Range(0, curve.Length).Where(at => other == null || curve[at] != other[at]).Select(at => $"Level {at + 1}: {curve[at]}"), 3);

    private static string Passage(int pass, bool upper)
    {
        string symbol = Pass.Symbol(pass, upper);
        var shut = new[] { (Pass.Up, "up"), (Pass.Down, "down"), (Pass.Left, "left"), (Pass.Right, "right") }.Where(side => (pass & side.Item1) == 0).Select(side => side.Item2).ToList();
        return symbol + (shut.Count > 0 && symbol is "○" or "★" ? $", closed {string.Join(", ", shut)}" : "") + ((pass & Pass.Counter) != 0 ? ", counter" : "");
    }

    private string Group(IReadOnlyList<FieldDef> fields, ChunkList record, ChunkList other, bool full)
    {
        var first = fields[0];
        if (first.Of == "Skill_SpType" && !full)
        {
            bool percent = LcfValue.Int(record, first, is2003) != 0;
            var amount = fields.First(field => field.Key.EndsWith(percent ? "percent" : "cost", StringComparison.Ordinal));
            return Of(amount, record, other) + (percent ? "%" : "");
        }
        if (fields is [_, { Key: var second }] && second.EndsWith("_index", StringComparison.Ordinal)) return CommandText.Graphic(record.Str(first.Id, encoding), LcfValue.Int(record, fields[1], is2003));
        string said = Of(first, record, other);
        bool on = first.Kind != FieldKind.Flag || LcfValue.Int(record, first, is2003) != 0 || said == Of(first, other, record);
        return string.Join(", ", [said, .. fields.Skip(1).Where(field => full || on && Differs(field)).Select(field => $"{After(field)} {Of(field, record, other)}")]);

        bool Differs(FieldDef field) => first.Kind == FieldKind.Flag || Of(field, record, other) != Of(field, other, record);

        string After(FieldDef field)
        {
            string label = field.LabelFor(is2003);
            return label[(label.LastIndexOf(", ", StringComparison.Ordinal) is >= 0 and var comma ? comma + 2 : 0)..];
        }
    }

    private static readonly string[] Percents = ["recover_hp_rate", "recover_sp_rate", "hp_change_max", "sp_change_max"];

    private string Of(FieldDef field, ChunkList record, ChunkList? other)
    {
        var data = record.Get(field.Id);
        int value = field.Kind is FieldKind.Number or FieldKind.Flag or FieldKind.Choice or FieldKind.Reference ? LcfValue.Int(record, field, is2003) : 0;
        switch (field.Kind)
        {
            case FieldKind.Number: return (field.Key == "attacks" ? value + 1 : value) + (Percents.Contains(field.Key) ? "%" : "");
            case FieldKind.Flag when field.Key == "reverse_state_effect":
                return RecordFields.StateEffects(field == LcfSchema.Struct("Skill").Field(field.Key) ? DbSections.Skills : DbSections.Items, record, is2003)[value != 0 ? 1 : 0];
            case FieldKind.Flag: return LcfSchema.Choice(field.Of, value, is2003) ?? YesOrNo(value);
            case FieldKind.Choice: return Choice(field.Of, value);
            case FieldKind.Reference: return value > 0 ? Line(field.Of, value) : None;
            case FieldKind.Text: return (data is { } text ? encoding.GetString(text.Span) : field.DefaultText) is { Length: > 0 } said ? said : None;
            case FieldKind.Struct: return Row(LcfSchema.Struct(field.Of), LcfIO.ReadStruct(data), other == null ? null : LcfIO.ReadStruct(other.Get(field.Id)), full: false);
            case FieldKind.Commands: return Words.Counted(EventCommand.ReadList(data).Count(command => command.Code != Cmd.EmptyLine), "command");
            case FieldKind.Records when field.Of == "TroopPage": return Words.Counted(LcfIO.ReadItems(data).Count, "page");
            case FieldKind.Records:
                var (def, rows, beside) = (LcfSchema.Struct(field.Of), LcfIO.ReadArray(data), other == null ? null : LcfIO.ReadArray(other.Get(field.Id)));
                var unlike = rows.Where(row => beside == null || !beside.TryGetValue(row.Key, out var held) || !row.Value.Same(held)).Select(row => $"cell {row.Key}: {Row(def, row.Value, beside?.GetValueOrDefault(row.Key), full: false)}");
                return Words.Listed(unlike, 3) is { Length: > 0 } listed ? listed : None;
            default: return $"{data?.Length ?? 0} bytes";
        }
    }

    private string Row(StructDef def, ChunkList row, ChunkList? other, bool full)
    {
        int Int(string key) => LcfValue.Int(row, def.Field(key)!, is2003);
        return full ? Differing(def, row, other) : def.Name switch
        {
            "Learning" => $"Level {Int("level")}: {Named("Skill", Int("skill_id"))}",
            "EnemyAction" => $"{Behaviour(row)}, {Condition(row)}, rating {Int("rating")}",
            "TroopMember" => $"{Line("Enemy", Int("enemy_id"))}, X {Int("x")}, Y {Int("y")}{(Int("invisible") != 0 ? ", appears midway" : "")}",
            "TestBattler" => $"{Line("Actor", Int("actor_id"))}, level {Int("level")}",
            "AnimationFrame" => Words.Counted(LcfIO.ReadItems(row.Get(def.Field("cells")!.Id)).Count(cell => cell.Value.Int(1, 1) != 0), "cell"),
            "AnimationTiming" => string.Join(", ", new[] { $"Frame {Int("frame")}", Of(def.Field("se")!, row, null), Flash(row) }.Where(part => part is not ("" or Silence))),
            _ => Differing(def, row, other),
        };
    }

    private string Differing(StructDef def, ChunkList row, ChunkList? other)
    {
        var (plain, beside) = (RecordFields.Plain(row, def, is2003), other == null ? null : RecordFields.Plain(other, def, is2003));
        var said = new List<string>();
        string before = "";
        foreach (var field in def.Fields)
        {
            bool named = field.Key == "name";
            if (named && field.Of.Length > 0 ? Of(field, row, other) == None : beside == null ? plain.Get(field.Id) == null : RecordFields.Same(plain.Get(field.Id), beside.Get(field.Id))) continue;
            string label = field.LabelFor(is2003), unit = field.Kind == FieldKind.Number && label.EndsWith(" %", StringComparison.Ordinal) ? "%" : "";
            (before, label) = ($"{label}, ", before.Length > 0 && label.StartsWith(before, StringComparison.Ordinal) ? label[before.Length..] : label);
            if (said.Count > 0) label = Words.Small(label);
            said.Add(named || field.Kind == FieldKind.Records ? Of(field, row, other) : $"{label[..^(unit.Length * 2)]} {Of(field, row, other)}{unit}");
        }
        return said.Count > 0 ? Words.Listed(said, MostListed) : None;
    }

    private static readonly StructDef Action = LcfSchema.Struct("EnemyAction"), Timing = LcfSchema.Struct("AnimationTiming");

    public string Behaviour(ChunkList action)
    {
        int Int(string key) => LcfValue.Int(action, Action.Field(key)!, is2003);
        return Int("kind") switch
        {
            1 => Line("Skill", Int("skill_id")),
            2 => "Transform " + Line("Enemy", Int("enemy_id")),
            _ => Choice("EnemyAction_Basic", Int("basic")),
        };
    }

    public string Condition(ChunkList action)
    {
        int Int(string key) => LcfValue.Int(action, Action.Field(key)!, is2003);
        int type = Int("condition_type"), from = Int("condition_param1"), to = Int("condition_param2");
        string name = Choice("EnemyAction_ConditionType", type);
        return type switch
        {
            1 => $"Switch {Line("Switch", Int("switch_id"))} is ON",
            2 => $"{name} {from}x+{to}",
            3 or 6 => $"{name} {from} ~ {to}",
            4 or 5 or 7 => $"{name} {from}% ~ {to}%",
            _ => name,
        };
    }

    public string Flash(ChunkList timing)
    {
        int Int(string key) => LcfValue.Int(timing, Timing.Field(key)!, is2003);
        return Int("flash_scope") is > 0 and var scope && LcfSchema.Choice("AnimationTiming_FlashScope", scope, is2003) is { } on
            ? $"{on} ({Int("flash_red")}, {Int("flash_green")}, {Int("flash_blue")}, {Int("flash_power")})" : "";
    }
}
