using System.Text;

namespace Ayumu_Yumeji.Lcf;

public sealed record FieldPiece(string Print, int Number = 0, ChunkList? Row = null, short[]? Curve = null)
{
    internal static FieldPiece Of(int number) => new(number.ToString(), number);
}

public static class RecordFields
{
    public static readonly string[] Ranks = ["A", "B", "C", "D", "E"];

    internal const int SaveCount = 91;
    private static readonly int[] KeptByTheEditor = [81, 82, SaveCount];
    private static readonly FieldDef EnemyStates = LcfSchema.Struct("Enemy").Field("state_ranks")!;

    public static int UsualRank(FieldDef ranks) => ranks == EnemyStates ? 1 : 2;

    internal static IEnumerable<IReadOnlyList<FieldDef>> Groups(DbSection section)
    {
        var group = new List<FieldDef>();
        foreach (var field in LcfSchema.Struct(section.Struct).Fields)
        {
            if (!field.Joined && group.Count > 0)
            {
                yield return group;
                group = [];
            }
            group.Add(field);
        }
        if (group.Count > 0) yield return group;
    }

    internal static string Listed(IEnumerable<IReadOnlyList<FieldDef>> groups, bool is2003) =>
        Words.Listed(groups.Where(fields => fields.Count > 0).Select(fields => fields[0].LabelFor(is2003)).Distinct(), 4);

    internal static bool IsList(FieldDef field) =>
        field.Kind is FieldKind.Records or FieldKind.Numbers or FieldKind.Bits or FieldKind.Parameters or FieldKind.Equipment or FieldKind.Flags;

    internal static bool IsNumbered(FieldDef field) =>
        !(field.Of is "Learning" or "EnemyAction" or "AnimationFrame" or "AnimationTiming" or "TroopPage" ||
          field.Key is "party" or "menu_commands" or "battle_commands" or "easyrpg_battle_options");

    internal static int? Room(FieldDef field) => field.Key switch
    {
        "party" => SaveFile.MostParty,
        "battle_commands" => Game.BattleCommandSlots,
        "menu_commands" => int.MaxValue,
        _ => null,
    };

    private static readonly int[] Worn = [1, 2, 3, 4, 5], Armor = [2, 3, 4, 5];

    private static readonly Dictionary<DbSection, (string Keys, int[] Types)[]> TypeFields = new()
    {
        [DbSections.Items] =
        [
            ("two_handed sp_cost hit critical_hit animation_id preemptive dual_attack attack_all ignore_evasion", [1]),
            ("weapon_animation animation_data ranged_trajectory ranged_target", [1]),
            ("atk_points1 def_points1 spi_points1 agi_points1 cursed attribute_set state_chance", Worn),
            ("prevent_critical raise_evasion half_sp_cost no_terrain_damage", Armor),
            ("state_set reverse_state_effect", [.. Worn, 6]), ("skill_id", [.. Worn, 7, 9]), ("actor_set class_set", [.. Worn, 6, 7, 8, 9]), ("uses", [6, 7, 8, 9, 10]),
            ("entire_party recover_hp_rate recover_sp_rate occasion_field1 ko_only", [6]),
            ("max_hp_points max_sp_points atk_points2 def_points2 spi_points2 agi_points2", [8]),
            ("using_message", [9]), ("occasion_field2 occasion_battle switch_id", [10]),
        ],
        [DbSections.Skills] =
        [
            ("scope failure_message animation_id physical_rate magical_rate variance power hit", [0, 4]),
            ("affect_hp affect_sp affect_attack affect_defense affect_spirit affect_agility absorb_damage ignore_defense", [0, 4]),
            ("affect_attr_defence attribute_effects reverse_state_effect state_effects", [0, 4]),
            ("battler_animation battler_animation_data", [0, 3, 4]), ("sound_effect", [1, 2, 3]), ("occasion_field occasion_battle switch_id", [3]),
        ],
    };

    internal static bool Used(DbSection section, string key, int type) =>
        !TypeFields.TryGetValue(section, out var fields) || Array.Find(fields, entry => entry.Keys.Split(' ').Contains(key)).Types is not { } types ||
        types.Contains(section == DbSections.Skills ? Math.Min(type, 4) : type);

    private static readonly string[] Inflicts = ["Inflict", "Remove"], Heals = ["Heal", "Inflict"], Resists = ["Resist", "Inflict"], Cures = ["Remove", "Remove"];

    public static bool HelpsAllies(ChunkList skill, bool is2003) => LcfValue.Int(skill, LcfSchema.Struct("Skill").Field("scope")!, is2003) >= 2;

    public static string[] StateEffects(DbSection section, ChunkList record, bool is2003) =>
        section == DbSections.Skills ? HelpsAllies(record, is2003) ? Heals : Inflicts
        : LcfValue.Int(record, LcfSchema.Struct("Item").Field("type")!, is2003) switch { 1 => Inflicts, 6 => Cures, _ => Resists };

    private static bool CountsBlank(FieldDef field) => !IsNumbered(field) || field.Of is "TroopMember" or "TestBattler";

    private static int Usual(FieldDef field, int at) => field.Key switch
    {
        "state_ranks" or "attribute_ranks" => UsualRank(field),
        "actor_set" or "class_set" or "terrain_set" or "terrain_data" => 1,
        "passable_data_upper" when at == 0 => 0x1F,
        "passable_data_lower" or "passable_data_upper" => 0x0F,
        _ => 0,
    };

    internal static FieldPiece[]? Pieces(FieldDef field, ChunkList record, bool is2003)
    {
        var data = record.Get(field.Id);
        switch (field.Kind)
        {
            case FieldKind.Records:
                var (of, rows) = (LcfSchema.Struct(field.Of), LcfIO.ReadItems(data));
                FieldPiece Row(ChunkList row) =>
                    new(Plain(row, of, is2003) is var plain && (plain.Count > 0 || CountsBlank(field)) ? Convert.ToBase64String(LcfIO.StructBytes(plain)) : "", Row: row);
                if (!IsNumbered(field)) return [.. rows.Select(row => Row(row.Value))];
                if (rows.Exists(row => row.Key is < 1 or > PlayerLimits.MostShort)) return null;
                var pieces = new FieldPiece[rows.Select(row => row.Key).DefaultIfEmpty().Max()];
                Array.Fill(pieces, Missing(field, 0));
                foreach (var (id, row) in rows) pieces[id - 1] = Row(row);
                return pieces;
            case FieldKind.Parameters:
                var curves = LcfIO.Numbers<short>(data);
                int levels = curves.Length / RuntimeLimits.Curves.Length;
                return [.. curves.Chunk(Math.Max(1, levels)).Select(curve => new FieldPiece(string.Join(',', curve), Curve: curve))];
            case FieldKind.Equipment:
                return [.. LcfIO.Numbers<short>(data).Select(item => FieldPiece.Of(item))];
            case FieldKind.Flags:
                return [.. (data?.ToArray() ?? []).SelectMany(bits => Enumerable.Range(0, 8).Select(bit => FieldPiece.Of(bits >> bit & 1)))];
            default: return [.. Numbers(field, record).Select(FieldPiece.Of)];
        }
    }

    private static int[] Numbers(FieldDef field, ChunkList record) =>
        field.Key == "battle_commands" ? [.. LcfValue.Numbers(record, field).Where(command => command > 0)] : LcfValue.Numbers(record, field);

    internal static FieldPiece Missing(FieldDef field, int at) => field.Kind == FieldKind.Records ? new FieldPiece("") : FieldPiece.Of(Usual(field, at));

    internal static void Write(FieldDef field, ChunkList to, FieldPiece[] pieces)
    {
        switch (field.Kind)
        {
            case FieldKind.Records:
                var used = pieces.Take(Array.FindLastIndex(pieces, piece => piece.Row != null) + 1).Where(piece => piece.Row != null || !CountsBlank(field));
                to.Set(field.Id, LcfIO.ArrayBytes(used.Select(piece => piece.Row ?? []).ToList()));
                break;
            case FieldKind.Parameters:
                to.Set(field.Id, LcfIO.NumberBytes<short>([.. pieces.SelectMany(piece => piece.Curve!)]));
                break;
            case FieldKind.Equipment:
                to.Set(field.Id, LcfIO.NumberBytes<short>([.. pieces.Select(piece => (short)piece.Number)]));
                break;
            case FieldKind.Flags:
                to.Set(field.Id, [.. pieces.Chunk(8).Select(bits => (byte)bits.Select((bit, at) => bit.Number << at).Sum())]);
                break;
            default:
                int[] numbers = [.. pieces.Select(piece => piece.Number)];
                LcfValue.SetNumbers(to, field, field.Key == "battle_commands" ? Game.BattleCommandList(field, numbers) : numbers);
                break;
        }
    }

    internal static void Check(IEnumerable<FieldDef> fields, ChunkList record, bool is2003)
    {
        foreach (var field in fields)
        {
            if (record.Get(field.Id) is not { } data) continue;
            if (field.Kind == FieldKind.Struct) Check(LcfSchema.Struct(field.Of).Fields, LcfIO.ReadStruct(data), is2003);
            else if (field.Kind == FieldKind.Records)
                foreach (var (_, row) in LcfIO.ReadItems(data)) Check(LcfSchema.Struct(field.Of).Fields, row, is2003);
            else Plain(field, new Chunk(field.Id, data), is2003);
        }
    }

    internal static ChunkList Plain(DbSection section, ChunkList record, bool is2003) =>
        Plain(section == DbSections.System ? record.Except(KeptByTheEditor) : record, LcfSchema.Struct(section.Struct), is2003);

    internal static ChunkList Plain(ChunkList record, StructDef def, bool is2003)
    {
        var plain = new ChunkList();
        foreach (var chunk in record)
        {
            if (def.Field(chunk.Id) is not { } field)
            {
                if (!def.IsSize(chunk.Id)) plain.Add(chunk);
                continue;
            }
            try
            {
                if (Plain(field, chunk, is2003) is { } said) plain.Add(said);
            }
            catch (Exception ex) when (LcfIO.Failed(ex)) { plain.Add(chunk); }
        }
        return plain;
    }

    private static Chunk? Plain(FieldDef field, Chunk chunk, bool is2003)
    {
        var data = field.Kind switch
        {
            FieldKind.Struct => LcfIO.StructBytes(Plain(LcfIO.ReadStruct(chunk.Data), LcfSchema.Struct(field.Of), is2003)),
            FieldKind.Records => Plain(LcfIO.ReadArray(chunk.Data), LcfSchema.Struct(field.Of), is2003, CountsBlank(field)),
            FieldKind.Numbers or FieldKind.Bits when IsNumbered(field) => Trimmed(field, chunk.Data),
            FieldKind.Numbers => LcfIO.NumberBytes<int>(Numbers(field, [chunk])),
            FieldKind.Flags => chunk.Data.TrimEnd((byte)0),
            FieldKind.Commands => EventCommand.WriteList(EventCommand.Ended(EventCommand.ReadList(chunk.Data))),
            FieldKind.Reference when field.IsWorn && chunk.Data.Length > 0 => Ber.Bytes(LcfValue.Own(field, Ber.ReadInt(chunk.Data.Span))),
            _ => chunk.Data,
        };
        bool said = field.Kind switch
        {
            FieldKind.Reference => data.Length > 0 && Math.Max(0, Ber.ReadInt(data.Span)) != Math.Max(0, field.DefaultFor(is2003)),
            FieldKind.Number or FieldKind.Flag or FieldKind.Choice => data.Length > 0 && !LcfValue.IsDefault(field, data, Encoding.UTF8, is2003),
            FieldKind.Text => !LcfValue.IsDefault(field, data, Encoding.UTF8, is2003),
            FieldKind.Struct or FieldKind.Records or FieldKind.Commands or FieldKind.Equipment => data.Span.ContainsAnyExcept((byte)0),
            FieldKind.Parameters => !LcfIO.Numbers<short>(data).SequenceEqual(Statistics(data.Length / sizeof(short))),
            FieldKind.Numbers when !IsNumbered(field) => !Numbers(field, [chunk]).SequenceEqual(Numbers(field, [])),
            _ => data.Length > 0,
        };
        return said ? new Chunk(chunk.Id, data) : null;
    }

    internal static byte[] Plain(SortedDictionary<int, ChunkList> records, StructDef def, bool is2003, bool blank = true)
    {
        foreach (int id in records.Keys.ToList())
            if (Plain(records[id], def, is2003) is var plain && (blank || plain.Count > 0)) records[id] = plain;
            else records.Remove(id);
        return LcfIO.ArrayBytes(records);
    }

    internal static bool IsBlank(DbSection section, ChunkList record, bool is2003) =>
        record.Get(1) is not { Length: > 0 } && IsHollow(Plain(section, record, is2003), LcfSchema.Struct(section.Struct));

    private static bool IsHollow(ChunkList plain, StructDef def) => plain.TrueForAll(chunk => def.Field(chunk.Id) switch
    {
        { Kind: FieldKind.Parameters } => true,
        { Kind: FieldKind.Records } field => LcfIO.Readable(() => LcfIO.ReadItems(chunk.Data)) is { } rows && rows.TrueForAll(row => IsHollow(row.Value, LcfSchema.Struct(field.Of))),
        _ => !chunk.Data.Span.ContainsAnyExcept((byte)0),
    });

    internal static bool IsUnused(DbSection section, ChunkList record) =>
        record.Get(1) is not { Length: > 0 } && Lists(section, record).All(list => list.All(command => command.Code == Cmd.EmptyLine));

    internal static IEnumerable<EventCommand[]> Lists(DbSection section, ChunkList record) => Renumbering.Lists(record, LcfSchema.Struct(section.Struct));

    internal static bool Same(DbSection section, ChunkList a, ChunkList b, bool is2003) => a.Same(b) || Plain(section, a, is2003).Same(Plain(section, b, is2003));

    internal static bool Same(IReadOnlyList<FieldDef> fields, ChunkList a, ChunkList b) => fields.All(field => Same(a.Get(field.Id), b.Get(field.Id)));

    internal static bool Same(ReadOnlyMemory<byte>? a, ReadOnlyMemory<byte>? b) => a is { } mine && b is { } theirs ? mine.Span.SequenceEqual(theirs.Span) : a == null && b == null;

    private static ReadOnlyMemory<byte> Trimmed(FieldDef field, ReadOnlyMemory<byte> data)
    {
        int[] values = LcfValue.Numbers([new Chunk(field.Id, data)], field);
        int count = values.Length;
        while (count > 0 && values[count - 1] == Usual(field, count - 1)) count--;
        return data[..(count * LcfValue.Width(field))];
    }

    private static IEnumerable<short> Statistics(int count) => Enumerable.Range(0, count).Select(at => (short)(at * RuntimeLimits.Curves.Length / count == 1 ? 0 : 1));
}
