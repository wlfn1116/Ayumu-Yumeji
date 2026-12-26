using System.Globalization;

namespace Ayumu_Yumeji.Lcf;

public enum ExpressionKind { Variable, Switch, Item, Actor, Event }

public readonly record struct ExpressionRun(ExpressionKind Kind, int First, int Last, bool Written);

public sealed record ExpressionUses(IReadOnlyList<int> ReadVariables, IReadOnlyList<int> ReadSwitches, IReadOnlyList<int> ReadItems, IReadOnlyList<int> ReadActors,
                                    IReadOnlyList<int> ReadEvents, IReadOnlyList<int> WriteVariables, IReadOnlyList<int> WriteSwitches, IReadOnlyList<ExpressionKind> ByNumber,
                                    IReadOnlyList<ExpressionKind> WrittenByNumber, IReadOnlyList<ExpressionRun> Runs);

public static partial class ManiacExpression
{
    private enum Op : byte
    {
        Null = 0,
        U8 = 1,
        U16 = 2,
        S32 = 3,
        UX8 = 4,
        UX16 = 5,
        SX32 = 6,
        Var = 8,
        Switch = 9,
        VarIndirect = 13,
        SwitchIndirect = 14,
        Array = 19,
        Negate = 24,
        Not = 25,
        Flip = 26,
        AssignInplace = 34,
        BitShiftRightInplace = 44,
        Add = 48,
        Sub = 49,
        Mul = 50,
        Div = 51,
        Mod = 52,
        BitOr = 53,
        BitAnd = 54,
        BitXor = 55,
        BitShiftLeft = 56,
        BitShiftRight = 57,
        Equal = 58,
        GreaterEqual = 59,
        LessEqual = 60,
        Greater = 61,
        Less = 62,
        NotEqual = 63,
        Or = 64,
        And = 65,
        Range = 66,
        Subscript = 67,
        Ternary = 72,
        Function = 78
    }

    private const int InplaceShift = 13;
    private const int LevelAssign = 1;
    private const int LevelTernary = 2;
    private const int LevelUnary = 14;
    private const int LevelPostfix = 15;
    private const int LevelPrimary = 16;
    private const int ItemFunction = 1;
    private const int EventFunction = 2;
    private const int MiscFunction = 6;
    private const int FirstArrayFunction = 20;
    private const int MaxDepth = 1000;
    private const int LongArray = 0x80;

    private static readonly (string Name, int Args)[] Functions =
    [
        ("rnd", 2), ("item", 2), ("event", 2), ("actor", 2), ("member", 2), ("enemy", 2), ("misc", 1), ("pow", 2),
        ("sqrt", 2), ("sin", 3), ("cos", 3), ("atan2", 3), ("min", 2), ("max", 2), ("abs", 1), ("clamp", 3),
        ("muldiv", 3), ("divmul", 3), ("between", 3), ("lerp", 4), ("sum", 2), ("amin", 2), ("amax", 2)
    ];

    private static readonly string[] OperandPrefixes = ["", "item", "ev", "actor", "member", "enemy", "sys"];

    private static readonly string[] ActorOperands =
    [
        "level", "exp", "hp", "mp", "mhp", "mmp", "atk", "def", "mag", "spd", "weapon", "shield", "armor", "helm",
        "accessory", "id", "gauge", "reqExp"
    ];

    private static readonly Dictionary<int, string[]> Operands = new()
    {
        [1] = ["count", "equipCount"],
        [2] = ["mapId", "x", "y", "dir", "scrx", "scry", "id"],
        [3] = ActorOperands,
        [4] = ActorOperands,
        [5] = ["hp", "mp", "mhp", "mmp", "atk", "def", "mag", "spd", "id", "gauge"],
        [MiscFunction] = ["money", "timer1", "memberCount", "saveCount", "battleCount", "winCount", "loseCount", "escapeCount",
                          "tick", "timer2", "date", "time", "frame", "version"]
    };

    private static readonly (Op Op, string Symbol, int Level)[] Binaries =
    [
        (Op.Or, "||", 4), (Op.And, "&&", 5), (Op.BitOr, "|", 6), (Op.BitXor, "^", 7), (Op.BitAnd, "&", 8),
        (Op.Equal, "==", 9), (Op.NotEqual, "!=", 9), (Op.Less, "<", 10), (Op.LessEqual, "<=", 10),
        (Op.Greater, ">", 10), (Op.GreaterEqual, ">=", 10), (Op.BitShiftLeft, "<<", 11), (Op.BitShiftRight, ">>", 11),
        (Op.Add, "+", 12), (Op.Sub, "-", 12), (Op.Mul, "*", 13), (Op.Div, "/", 13), (Op.Mod, "%", 13),
        (Op.Range, "..", 3)
    ];

    private static readonly (Op Op, string Symbol)[] Unaries = [(Op.Negate, "-"), (Op.Not, "!"), (Op.Flip, "~")];

    private static readonly (Op Op, string Name)[] LiteralKinds =
        [(Op.U8, "u8"), (Op.U16, "u16"), (Op.S32, "s32"), (Op.UX8, "ux8"), (Op.UX16, "ux16"), (Op.SX32, "sx32")];

    private static readonly Dictionary<string, (Op Op, int Level)> BinaryBySymbol =
        Binaries.ToDictionary(b => b.Symbol, b => (b.Op, b.Level));

    private static readonly Dictionary<Op, (string Symbol, int Level)> BinaryByOp =
        Binaries.ToDictionary(b => b.Op, b => (b.Symbol, b.Level));

    private static readonly Dictionary<string, Op> AssignBySymbol = BuildAssignments();

    private static readonly Dictionary<Op, string> AssignByOp = AssignBySymbol.ToDictionary(a => a.Value, a => a.Key);

    private static readonly Dictionary<string, Op> UnaryBySymbol = Unaries.ToDictionary(u => u.Symbol, u => u.Op);

    private static readonly Dictionary<Op, string> UnaryByOp = Unaries.ToDictionary(u => u.Op, u => u.Symbol);

    private static readonly Dictionary<string, Op> LiteralByName = LiteralKinds.ToDictionary(k => k.Name, k => k.Op);

    private static readonly Dictionary<Op, string> LiteralByOp = LiteralKinds.ToDictionary(k => k.Op, k => k.Name);

    private static readonly Dictionary<string, int> FunctionByName =
        Functions.Select((f, i) => (f.Name, Id: i)).Concat([("ev", 2), ("sys", MiscFunction)]).ToDictionary(f => f.Item1, f => f.Item2);

    private static readonly string[] Symbols =
    [
        ">>=", "<<=", "+=", "-=", "*=", "/=", "%=", "|=", "&=", "^=", "==", "!=", "<=", ">=", "<<", ">>", "&&", "||", "..",
        ".", "+", "-", "*", "/", "%", "|", "&", "^", "<", ">", "!", "~", "?", ":", "(", ")", "[", "]", "{", "}", ",", ";", "="
    ];

    private static readonly Node[] NoKids = [];

    private sealed record Node(Op Op, int Value, Node[] Kids)
    {
        public Node(Op op, params Node[] kids) : this(op, 0, kids) { }
    }

    private sealed class Failure(string text) : Exception(text);

    private enum TokenKind { Number, Name, Symbol, End }

    private readonly record struct Token(TokenKind Kind, string Text, int Start, int End);

    public static bool TryRead(ReadOnlySpan<int> parameters, bool many, out string text, out string error)
    {
        text = "";
        try
        {
            var nodes = new Decoder(Bytes(parameters)).Read(many).Select(node => Print(node, 0));
            text = many ? $"[{string.Join(", ", nodes)}]" : string.Concat(nodes);
            error = "";
            return true;
        }
        catch (Failure failure)
        {
            error = failure.Message;
            return false;
        }
    }

    public static bool TryWrite(string text, bool many, out int[] parameters, out string error)
    {
        parameters = [];
        try
        {
            parameters = Pack(Encode(new Parser(text).Read(many)));
            error = "";
            return true;
        }
        catch (Failure failure)
        {
            error = failure.Message;
            return false;
        }
    }

    public static int[]? Renumber(ReadOnlySpan<int> parameters, bool many, bool target, Func<ExpressionKind, int, int> number)
    {
        try
        {
            var nodes = new Decoder(Bytes(parameters)).Read(many);
            var was = Encode(nodes);
            var now = Encode(nodes.Select(node => target ? Moved(node, ExpressionKind.Variable, number) : Renumbered(node, number)));
            return was.SequenceEqual(now) ? null : Pack(now);
        }
        catch (Failure)
        {
            return null;
        }
    }

    public static ExpressionUses Uses(ReadOnlySpan<int> parameters, bool many, bool target)
    {
        var uses = new UseCollector();
        try
        {
            foreach (var node in new Decoder(Bytes(parameters)).Read(many))
                if (target) uses.VisitTarget(new Node(Op.Var, node), alsoRead: false);
                else uses.Visit(node);
        }
        catch (Failure)
        {
            return new UseCollector().Result();
        }
        return uses.Result();
    }

    private static Dictionary<string, Op> BuildAssignments()
    {
        var map = new Dictionary<string, Op> { ["="] = Op.AssignInplace };
        foreach (var (op, symbol, _) in Binaries)
            if (op is >= Op.Add and <= Op.BitShiftRight) map[symbol + "="] = op - InplaceShift;
        return map;
    }

    private static byte[] Bytes(ReadOnlySpan<int> parameters)
    {
        var bytes = new byte[parameters.Length * 4];
        for (int i = 0; i < parameters.Length; i++) BitConverter.TryWriteBytes(bytes.AsSpan(i * 4), parameters[i]);
        return bytes;
    }

    private static int[] Pack(List<byte> bytes)
    {
        while (bytes.Count % 4 != 0) bytes.Add(0);
        var array = bytes.ToArray();
        var parameters = new int[array.Length / 4];
        for (int i = 0; i < parameters.Length; i++) parameters[i] = BitConverter.ToInt32(array, i * 4);
        return parameters;
    }

    private static bool IsLiteral(Op op) => op is >= Op.U8 and <= Op.SX32;

    private static bool IsTarget(Op op) => op is Op.Var or Op.Switch or Op.VarIndirect or Op.SwitchIndirect;

    private static bool IsAssignment(Op op) => op is >= Op.AssignInplace and <= Op.BitShiftRightInplace;

    private static bool IsPlain(Node index) => IsLiteral(index.Op) || (index.Op == Op.Array && index.Kids.All(IsPlain));

    private static Op CanonicalLiteral(int value) => value is >= 0 and < 256 ? Op.U8 : value is >= 0 and < 65536 ? Op.U16 : Op.S32;

    private static Op Fitted(Op op, int was, int to) => op switch
    {
        _ when CanonicalLiteral(was) == op => CanonicalLiteral(to),
        Op.U16 => to is >= 0 and < 65536 ? Op.U16 : Op.S32,
        Op.UX8 => to is >= 0 and < 256 ? Op.UX8 : to is >= 0 and < 65536 ? Op.UX16 : Op.SX32,
        Op.UX16 => to is >= 0 and < 65536 ? Op.UX16 : Op.SX32,
        _ => op
    };

    private static Node Renumbered(Node node, Func<ExpressionKind, int, int> number)
    {
        var kids = node.Kids;
        switch (node.Op)
        {
            case Op.Var or Op.VarIndirect or Op.SwitchIndirect:
                return node with { Kids = [Moved(kids[0], ExpressionKind.Variable, number)] };
            case Op.Switch:
                return node with { Kids = [Moved(kids[0], ExpressionKind.Switch, number)] };
            case Op.Function when node.Value is ItemFunction or EventFunction or ActorFunction || node.Value >= FirstArrayFunction && node.Value < Functions.Length:
                var kind = node.Value switch { ItemFunction => ExpressionKind.Item, EventFunction => ExpressionKind.Event, ActorFunction => ExpressionKind.Actor, _ => ExpressionKind.Variable };
                return node with { Kids = [Moved(kids[0], kind, number), .. kids[1..].Select(kid => Renumbered(kid, number))] };
            default:
                return kids.Length == 0 ? node : node with { Kids = [.. kids.Select(kid => Renumbered(kid, number))] };
        }
    }

    private static Node Moved(Node index, ExpressionKind kind, Func<ExpressionKind, int, int> number)
    {
        if (IsLiteral(index.Op))
        {
            int to = number(kind, index.Value);
            return to == index.Value ? index : index with { Op = Fitted(index.Op, index.Value, to), Value = to };
        }
        return index.Op == Op.Array ? index with { Kids = [.. index.Kids.Select(kid => Moved(kid, kind, number))] } : Renumbered(index, number);
    }

    private static List<byte> Encode(IEnumerable<Node> nodes)
    {
        var bytes = new List<byte>();
        foreach (var node in nodes) Emit(node, bytes);
        return bytes;
    }

    private static void Emit(Node node, List<byte> bytes)
    {
        bytes.Add((byte)node.Op);
        switch (node.Op)
        {
            case Op.U8 or Op.UX8:
                bytes.Add((byte)node.Value);
                return;
            case Op.U16 or Op.UX16:
                bytes.Add((byte)node.Value);
                bytes.Add((byte)(node.Value >> 8));
                return;
            case Op.S32 or Op.SX32:
                bytes.AddRange(BitConverter.GetBytes(node.Value));
                return;
            case Op.Array:
                if (node.Kids.Length < LongArray) bytes.Add((byte)node.Kids.Length);
                else
                {
                    bytes.Add(LongArray);
                    bytes.AddRange(BitConverter.GetBytes(node.Kids.Length));
                }
                break;
            case Op.Function:
                bytes.Add((byte)node.Value);
                bytes.Add((byte)node.Kids.Length);
                break;
        }
        foreach (var kid in node.Kids) Emit(kid, bytes);
    }

    private static string Print(Node node, int least)
    {
        string text = Raw(node);
        return Level(node) < least ? $"({text})" : text;
    }

    private static int Level(Node node)
    {
        if (IsAssignment(node.Op)) return LevelAssign;
        if (node.Op == Op.Ternary) return LevelTernary;
        if (BinaryByOp.TryGetValue(node.Op, out var binary)) return binary.Level;
        if (UnaryByOp.ContainsKey(node.Op)) return LevelUnary;
        return node.Op == Op.Subscript ? LevelPostfix : LevelPrimary;
    }

    private static string Raw(Node node)
    {
        var kids = node.Kids;
        switch (node.Op)
        {
            case Op.Null:
                return "null";
            case var literal when IsLiteral(literal):
                return CanonicalLiteral(node.Value) == literal
                    ? node.Value.ToString(CultureInfo.InvariantCulture)
                    : $"{LiteralByOp[literal]}({node.Value.ToString(CultureInfo.InvariantCulture)})";
            case Op.Var:
                return $"v[{Index(kids[0])}]";
            case Op.Switch:
                return $"s[{Index(kids[0])}]";
            case Op.VarIndirect:
                return $"v[v[{Index(kids[0])}]]";
            case Op.SwitchIndirect:
                return $"s[v[{Index(kids[0])}]]";
            case Op.Array:
                return "[" + Listed(kids) + "]";
            case Op.Function:
                return RawFunction(node);
            case Op.Subscript:
                return $"{Print(kids[0], LevelPostfix)}[{Print(kids[1], LevelAssign)}]";
            case Op.Ternary:
                return $"{Print(kids[0], LevelTernary + 1)} ? {Print(kids[1], LevelAssign)} : {Print(kids[2], LevelTernary)}";
            case var assign when IsAssignment(assign):
                return $"{Print(kids[0], LevelPrimary)} {AssignByOp[assign]} {Print(kids[1], LevelAssign)}";
            case var unary when UnaryByOp.ContainsKey(unary):
                return UnaryByOp[unary] + Operand(node);
            default:
                var (symbol, level) = BinaryByOp[node.Op];
                string gap = node.Op == Op.Range ? "" : " ";
                return $"{Print(kids[0], level)}{gap}{symbol}{gap}{Print(kids[1], level + 1)}";
        }
    }

    private static string RawFunction(Node node)
    {
        var kids = node.Kids;
        if (Operands.TryGetValue(node.Value, out var names) && kids[^1] is { Op: Op.U8 } code && code.Value < names.Length)
            return node.Value == MiscFunction
                ? $"{OperandPrefixes[node.Value]}.{names[code.Value]}"
                : $"{OperandPrefixes[node.Value]}[{Print(kids[0], LevelAssign)}].{names[code.Value]}";
        string name = node.Value < Functions.Length ? Functions[node.Value].Name : $"func{node.Value}";
        return $"{name}({Listed(kids)})";
    }

    private static string Listed(Node[] kids)
    {
        var texts = new string[kids.Length];
        for (int i = 0; i < kids.Length; i++) texts[i] = Print(kids[i], LevelAssign);
        return string.Join(", ", texts);
    }

    private static string Operand(Node node)
    {
        string text = Print(node.Kids[0], LevelUnary);
        return node.Op == Op.Negate && (char.IsAsciiDigit(text[0]) || text[0] == '-') ? $"({text})" : text;
    }

    private static string Index(Node node) => node.Op == Op.Var ? $"({Raw(node)})" : Print(node, LevelAssign);
}
