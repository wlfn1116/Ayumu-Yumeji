using System.Text;
using System.Text.RegularExpressions;

namespace Ayumu_Yumeji.Lcf;

internal sealed class Renumbering(Dictionary<string, Dictionary<int, int>> numbers, Encoding encoding, bool is2003)
{
    public int Get(string group, int id) => numbers.TryGetValue(group, out var map) && map.TryGetValue(id, out int to) ? to : id;

    private static string? Group(ParamKind kind) => kind switch
    {
        ParamKind.Switch => "switches", ParamKind.Variable => "variables", ParamKind.StringVariable => "strings", ParamKind.Item => "items", ParamKind.Actor => "actors",
        ParamKind.CommonEvent => "common", ParamKind.Place => "map", _ => null,
    };

    private static string? Group(ExpressionKind kind) => kind switch
    {
        ExpressionKind.Variable => "variables", ExpressionKind.Switch => "switches", ExpressionKind.Actor => "actors", ExpressionKind.Item => "items", _ => null,
    };

    private static string? Group(string of) => of switch
    {
        "Switch" => "switches", "Variable" => "variables", "StringVariable" => "strings", "Item" => "items", "Actor" => "actors", "CommonEvent" => "common", _ => null,
    };

    private static string? Named(int data) => data switch
    {
        0 => "actors", 2 => "items", 10 => "switches", 11 => "variables", 12 => "strings", 13 => "common", 16 => "map", _ => null,
    };

    private static string Result(int type) => type switch { 0 or 1 => "switches", 4 or 5 => "strings", _ => "variables" };

    private static string? Listed(FieldDef field) =>
        field.Kind == FieldKind.Equipment ? "items" : field.Kind == FieldKind.Numbers && field.Index == "Actor" ? "actors" : null;

    private int[]? Allowed(ReadOnlyMemory<byte> data)
    {
        var moves = numbers["actors"].Where(move => move.Key >= 1 && move.Value >= 1 && move.Key != move.Value).ToList();
        int[] was = [.. data.ToArray().Select(allowed => (int)allowed)];
        int Held(int actor) => actor <= was.Length ? was[actor - 1] : 1;
        var now = new List<int>(was);
        while (now.Count < moves.Select(move => move.Value).DefaultIfEmpty().Max()) now.Add(1);
        foreach (var move in moves.Where(move => move.Key <= now.Count && !moves.Exists(other => other.Value == move.Key)))
            now[move.Key - 1] = 1;
        foreach (var move in moves) now[move.Value - 1] = Held(move.Key);
        while (now.Count > was.Length && now[^1] == 1) now.RemoveAt(now.Count - 1);
        return now.SequenceEqual(was) ? null : [.. now];
    }

    private static bool Moved(SortedDictionary<int, ChunkList> rows, Dictionary<int, int> actors)
    {
        var moves = actors.Where(move => move.Key != move.Value && rows.ContainsKey(move.Key)).Select(move => (move.Value, Row: rows[move.Key])).ToList();
        if (moves.Count == 0) return false;
        foreach (int actor in actors.Keys) rows.Remove(actor);
        foreach (var (to, row) in moves) rows[to] = row;
        for (int gap = rows.Keys.Max(); gap > 0; gap--) rows.TryAdd(gap, []);
        return true;
    }

    private static (string Group, string Name) Shown(string code) =>
        code[1] switch { 'V' or 'v' => ("variables", "a variable"), 'N' or 'n' => ("actors", "an actor's name"), _ => ("strings", "a string variable") };

    public EventCommand Command(EventCommand c)
    {
        int[] args = c.Args;
        int[]? copy = null;
        void Set(int at, int value)
        {
            if (at >= args.Length || (copy ?? args)[at] == value) return;
            copy ??= [.. args];
            copy[at] = value;
        }
        var def = CommandForms.Of(c.Code, c.Args, is2003);
        if (def != null)
            foreach (var param in def.Params)
                if (param is { Until: < 0, Ends: false } && param.Used(args) && Group(param.Kind) is { } group && param.At(args) is >= 0 and var at && at < args.Length)
                    Set(at, Get(group, args[at]));
        if (c.Code == Cmd.CloneMapEvent && c.Arg(0) == 0) Set(1, Get("map", c.Arg(1)));
        if (c.Code == Cmd.ControlStrings && (c.Arg(3) & 0xFF) < 2 && (c.Arg(3) >> 8 & 0xFF) is 3 or 4 && (c.Arg(0) >> 8 & 15) == 0 && Named(c.Arg(4)) is { } named)
            Set(5, Get(named, c.Arg(5)));
        if (c.Code == Cmd.Script)
            foreach (var (result, (type, id)) in CommandWrites.ScriptResults(c).Index()) Set(6 + result * 2, Get(type is 1 or 3 or 5 ? "variables" : Result(type), id));
        if (c.Code is Cmd.Switch or Cmd.Variable && c.Arg(0) == 0) Set(2, Get(c.Code == Cmd.Switch ? "switches" : "variables", c.Arg(2)));
        if (c.Code == Cmd.OpenShop)
            for (int at = 4; at < args.Length; at++) Set(at, Get("items", args[at]));
        if (c.Code == Cmd.MoveEvent && MoveRoute.StepsFromArgs(args, encoding) is { Count: > 0 } steps && Steps(steps))
            copy = MoveRoute.WithSteps(copy ?? args, steps, encoding);
        if (CommandExpressions.Renumbered(copy == null ? c : c.With(copy), Expression) is { } moved) copy = moved;
        byte[] text = c.Code == Cmd.ShowStringPicture ? Segments(c, Set)
            : !TextCodes.Says(c.Code) && !TextCodes.Expands(c) ? c.RawText
            : c.Code == Cmd.ProcessJson ? JsonPath(c, Set)
            : def?.HasPieces == true ? Pieces(c, def, Set) : Text(c.RawText);
        return copy == null && ReferenceEquals(text, c.RawText) ? c : new EventCommand(c.Code, c.Indent, text, copy ?? args);
    }

    private int Expression(ExpressionKind kind, int id) => Group(kind) is { } group ? Get(group, id) : id;

    private string? Decoded(byte[] raw)
    {
        if (raw.Length == 0) return null;
        string text = encoding.GetString(raw);
        return encoding.GetBytes(text).AsSpan().SequenceEqual(raw) ? text : null;
    }

    private byte[] Pieces(EventCommand c, CommandDef def, Action<int, int> set)
    {
        if (Decoded(c.RawText) is not { } whole) return c.RawText;
        string[] texts = def.PieceTexts(whole, c.Args);
        bool moved = false;
        foreach (var (at, piece) in def.Pieces(c.Args).Index())
        {
            if (Codes(texts[at]) is var now && now == texts[at]) continue;
            (texts[at], moved) = (now, true);
            if (piece.Reference >= 0) set(piece.Reference, TextPieces.Length(now));
        }
        return moved ? encoding.GetBytes(string.Concat(texts)) : c.RawText;
    }

    private byte[] Segments(EventCommand c, Action<int, int> set)
    {
        if (Decoded(c.RawText) is not { } whole) return c.RawText;
        var (modes, texts) = TextPieces.Split(whole);
        bool moved = modes[0] == 0 && Codes(texts[0]) != texts[0];
        if (moved) texts[0] = Codes(texts[0]);
        foreach (var (segment, mode, id) in TextPieces.References(modes, texts, c.Arg(TextPieces.FirstReference)))
        {
            if (Get(mode == 1 ? "strings" : "variables", id) is var to && to == id) continue;
            moved = true;
            if (segment == 0) set(TextPieces.FirstReference, to);
            else texts[segment] = TextPieces.Reference(to);
        }
        return moved ? encoding.GetBytes(TextPieces.Join(modes, texts)) : c.RawText;
    }

    private byte[] JsonPath(EventCommand c, Action<int, int> set)
    {
        if (Decoded(c.RawText) is not { } whole) return c.RawText;
        string[] parts = TextPieces.Cut(whole, [c.Arg(9), 0]);
        string path = Codes(parts[0]);
        if (path == parts[0]) return c.RawText;
        set(9, TextPieces.Length(path));
        return encoding.GetBytes(path + parts[1]);
    }

    private byte[] Text(byte[] raw)
    {
        if (!numbers.ContainsKey("variables") && !numbers.ContainsKey("actors") && !numbers.ContainsKey("strings") || Decoded(raw) is not { } text) return raw;
        string now = Codes(text);
        return now == text ? raw : encoding.GetBytes(now);
    }

    private string Codes(string text) => TextCodes.Number().Replace(text, m =>
        int.TryParse(m.Groups[1].ValueSpan, out int was) && Get(Shown(m.Value).Group, was) is var to && to != was ? $"{m.Value[..3]}{to}]" : m.Value);

    private bool Steps(List<MoveStep> steps)
    {
        bool changed = false;
        for (int i = 0; i < steps.Count; i++)
            if (steps[i].HasSwitch && Get("switches", steps[i].A) is var to && to != steps[i].A)
                (steps[i], changed) = (steps[i] with { A = to }, true);
        return changed;
    }

    public EventCommand[] Commands(EventCommand[] list, out bool changed)
    {
        var result = new EventCommand[list.Length];
        changed = false;
        for (int i = 0; i < list.Length; i++)
        {
            result[i] = Command(list[i]);
            changed |= !ReferenceEquals(result[i], list[i]);
        }
        return result;
    }

    public bool Record(ChunkList record, StructDef def)
    {
        bool any = false;
        for (int i = 0; i < record.Count; i++)
        {
            if (def.Field(record[i].Id) is not { } field) continue;
            try { any |= Moved(record, i, field); }
            catch (Exception ex) when (LcfIO.Failed(ex)) { }
        }
        foreach (var field in def.Fields.Where(field => field.Kind == FieldKind.Reference && (is2003 || !field.Only2003) && record.Get(field.Id) == null))
            if (Group(field.Of) is { } group && field.DefaultFor(is2003) is var was && Get(group, was) is var now && now != was)
            {
                record.SetInt(field.Id, now);
                any = true;
            }
        return any;
    }

    private bool Moved(ChunkList record, int i, FieldDef field)
    {
        var (id, data) = record[i];
        switch (field.Kind)
        {
            case FieldKind.Reference when data.Length > 0 && Group(field.Of) is { } group:
                int was = LcfValue.Own(field, Ber.ReadInt(data.Span)), now = Get(group, was);
                if (now == was) return false;
                record[i] = new Chunk(id, Ber.Bytes(now));
                return true;
            case FieldKind.Equipment or FieldKind.Numbers when Listed(field) is { } listed && numbers.ContainsKey(listed):
                short[] held = LcfIO.Numbers<short>(data);
                bool moved = false;
                for (int at = 0; at < held.Length; at++)
                    if (Get(listed, held[at]) is var to && to != held[at]) (held[at], moved) = ((short)to, true);
                if (moved) record[i] = new Chunk(id, LcfIO.NumberBytes<short>(held));
                return moved;
            case FieldKind.Bits when field.Index == "Actor" && numbers.ContainsKey("actors"):
                if (Allowed(data) is not { } allowed) return false;
                LcfValue.SetNumbers(record, field, allowed);
                return true;
            case FieldKind.Commands:
                var commands = Commands(EventCommand.ReadList(data), out bool changed);
                if (changed) LcfValue.SetCommands(record, field, commands);
                return changed;
            case FieldKind.Struct:
                var inner = LcfIO.ReadStruct(data);
                if (!Record(inner, LcfSchema.Struct(field.Of))) return false;
                record[i] = new Chunk(id, LcfIO.StructBytes(inner));
                return true;
            case FieldKind.Records:
                var rows = LcfIO.ReadArray(data);
                bool row = field.Index == "Actor" && numbers.TryGetValue("actors", out var actors) && Moved(rows, actors);
                foreach (var r in rows.Values) row |= Record(r, LcfSchema.Struct(field.Of));
                if (row) record[i] = new Chunk(id, LcfIO.ArrayBytes(rows));
                return row;
            default: return false;
        }
    }

    public static IEnumerable<EventCommand[]> Lists(ChunkList record, StructDef def)
    {
        foreach (var (id, data) in record)
        {
            if (def.Field(id) is not { } field) continue;
            if (field.Kind == FieldKind.Commands) yield return EventCommand.ReadList(data);
            else if (field.Kind == FieldKind.Struct)
                foreach (var list in Lists(LcfIO.ReadStruct(data), LcfSchema.Struct(field.Of))) yield return list;
            else if (field.Kind == FieldKind.Records)
                foreach (var r in LcfIO.ReadArray(data).Values)
                    foreach (var list in Lists(r, LcfSchema.Struct(field.Of))) yield return list;
        }
    }

    public byte[] MapBytes(byte[] lcf, int id)
    {
        if (numbers.Count == 0) return lcf;
        var map = Map.FromBytes(lcf, "", id, encoding, is2003);
        bool any = false;
        foreach (var ev in map.Events.Values)
        {
            bool changed = false;
            foreach (var page in ev.Pages)
            {
                var was = page.Condition;
                var now = was with
                {
                    SwitchA = Get("switches", was.SwitchA), SwitchB = Get("switches", was.SwitchB),
                    Variable = Get("variables", was.Variable), Item = Get("items", was.Item), Actor = Get("actors", was.Actor),
                };
                if (now != was) (page.Condition, changed) = (now, true);
                var commands = Commands(page.Commands, out bool moved);
                if (moved) (page.Commands, changed) = (commands, true);
                var route = page.Route(encoding);
                if (Steps(route.Steps))
                {
                    page.SetRoute(route, encoding);
                    changed = true;
                }
            }
            if (!changed) continue;
            map.Touch(ev);
            any = true;
        }
        return any ? map.ToBytes() : lcf;
    }

    internal sealed class Unsure(Encoding encoding, bool is2003)
    {
        private const string MapNumbers = "stores map numbers in variables";
        private readonly Dictionary<string, string> _all = [];
        private readonly List<(string Group, int From, int To, string Why)> _ranges = [];
        private readonly HashSet<(string Group, int From, int To)> _runs = [];
        public HashSet<int> Switches { get; } = [];
        public HashSet<int> Variables { get; } = [];
        public HashSet<int> Strings { get; } = [];

        private static string Plural(string group) => group == "strings" ? "string variables" : group;

        public void Add(Unsure other)
        {
            foreach (var (group, why) in other._all) _all.TryAdd(group, why);
            _ranges.AddRange(other._ranges);
            _runs.UnionWith(other._runs);
            Switches.UnionWith(other.Switches);
            Variables.UnionWith(other.Variables);
            Strings.UnionWith(other.Strings);
        }

        private void Reaches(string group) => _all.TryAdd(group, $"reaches {Plural(group)} through a number held in another variable");

        private static bool Alternative(ParamDef a, ParamDef b) =>
            a.Index == b.Index && a.When.Length == b.When.Length &&
            a.When.Zip(b.When).Count(pair => pair.First.Slot != pair.Second.Slot || !pair.First.Values.AsSpan().SequenceEqual(pair.Second.Values)) == 1;

        private void Together(string group, int from, int to) =>
            _ranges.Add((group, from, to, $"sets {Plural(group)} {from} to {to} together"));

        private void Held(CommandDef def, ParamDef param, EventCommand c, string group)
        {
            int id = param.Read(c.Args);
            if (param.Points || param.Through) Reaches(Array.Exists(def.Params, other => other.Kind == ParamKind.StringVariable && Alternative(other, param)) ? "strings" : group);
            else if (param.Writes && param.Run < 0) _all.TryAdd(group, $"sets a block of {Plural(group)} of no fixed size");
            else if (param.Writes && param.Until >= 0 && id > 0) Together(group, id, c.Arg(param.Until));
            else if (param.Writes && param.Run > 1 && id > 0) Together(group, id, id + param.Run - 1);
        }

        private void Take(GameIndex uses)
        {
            foreach (var section in new[] { DbSections.Switches, DbSections.Variables, DbSections.StringVariables })
            {
                var ranges = uses.Ranges(section);
                Single(section.Key).UnionWith([.. uses.Table(section).Keys, .. ranges.SelectMany(range => (int[])[range.First, range.Last])]);
                _runs.UnionWith(ranges.Select(range => (section.Key, Math.Min(range.First, range.Last), Math.Max(range.First, range.Last))));
            }
        }

        private HashSet<int> Single(string group) => group switch { "switches" => Switches, "variables" => Variables, "strings" => Strings, _ => [] };

        public bool Uses(string group, int id, int from = 0, int to = int.MaxValue) =>
            Single(group).Contains(id) || _runs.Any(run => run.Group == group && run.From <= id && id <= run.To && !NumberRange.Crosses(run.From, run.To, from, to));

        public void Scan(Map map)
        {
            Take(GameIndex.UsesIn(encoding, is2003, [map]));
            foreach (var page in map.Events.Values.SelectMany(ev => ev.Pages)) Scan(page.Commands);
        }

        public void Scan(DbSection section, ChunkList record)
        {
            var lists = Lists(record, LcfSchema.Struct(section.Struct)).ToList();
            Take(GameIndex.UsesIn(encoding, is2003, [], lists));
            Switches.UnionWith(RecordUses.Switches(section, record, is2003).Select(use => use.Switch));
            foreach (var need in section == DbSections.Troops ? GameIndex.TroopNeeds(record, is2003) : [])
                if (need.Kind == NeedKind.Switch) Switches.Add(need.Id);
                else if (need.Kind == NeedKind.Variable) Variables.Add(need.Id);
            foreach (var list in lists) Scan(list);
        }

        private void Scan(EventCommand[] list)
        {
            foreach (var c in list)
            {
                if (CommandForms.Of(c.Code, c.Args, is2003) is { } def)
                    foreach (var param in def.Params)
                    {
                        if (!param.Used(c.Args)) continue;
                        if (param.Kind is ParamKind.Switch or ParamKind.Variable or ParamKind.StringVariable) Held(def, param, c, Group(param.Kind)!);
                        if (param.Kind == ParamKind.Variable && Array.Exists(def.Params, other => other.Kind == ParamKind.Actor && Alternative(other, param)))
                            _all.TryAdd("actors", "picks actors by a number held in a variable");
                    }
                foreach (var (type, _) in c.Code == Cmd.Script ? CommandWrites.ScriptResults(c) : [])
                    if (type is 1 or 3 or 5) Reaches(Result(type));
                foreach (var kind in CommandExpressions.Of(c).SelectMany(uses => uses.ByNumber))
                    if (Group(kind) is { } group) _all.TryAdd(group, $"reaches {Plural(group)} through a number worked out in an expression");
                foreach (Match nested in TextCodes.Nested().Matches(TextCodes.Expanded(c, encoding) ?? ""))
                    if (Shown(nested.Value) is var (shown, name)) _all.TryAdd(shown, $"shows {name} picked by another variable in a {(TextCodes.Says(c.Code) ? "message" : "text")}");
                switch (c.Code)
                {
                    case Cmd.Switch when c.Arg(0) == 2: _all.TryAdd("switches", "turns switches on and off by a number held in a variable"); break;
                    case Cmd.Switch when c.Arg(0) == 1: Together("switches", c.Arg(1), c.Arg(2)); break;
                    case Cmd.Variable when c.Arg(0) == 2 || c.Arg(4) == 2: Reaches("variables"); break;
                    case Cmd.Variable when c.Arg(0) == 1: Together("variables", c.Arg(1), c.Arg(2)); break;
                    case Cmd.Variable when c.Arg(4) == 6 && c.Arg(6) == 0: _all.TryAdd("map", MapNumbers); break;
                    case Cmd.Item when c.Arg(1) == 1:
                    case Cmd.Equipment when c.Arg(2) == 0 && c.Arg(3) == 1:
                        _all.TryAdd("items", "picks items by a number held in a variable"); break;
                    case Cmd.CloneMapEvent when c.Arg(0) != 0:
                    case Cmd.MemorizeLocation or Cmd.RecallLocation:
                    case Cmd.SetVehicleLocation when c.Arg(1) == 1:
                        _all.TryAdd("map", MapNumbers); break;
                }
            }
        }

        public string? Covers(string group, int id) =>
            _all.GetValueOrDefault(group) ?? _ranges.Find(r => r.Group == group && Math.Min(r.From, r.To) <= id && id <= Math.Max(r.From, r.To)).Why;
    }
}
