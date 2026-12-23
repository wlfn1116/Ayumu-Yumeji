using System.Text;

namespace Ayumu_Yumeji.Lcf;

public enum LcfPart
{
    Database,
    Tree,
    Map,
}

public static partial class EasyXml
{
    private sealed class XField
    {
        public int Id;
        public string Name = "";
        public char Kind;
        public string Of = "";
        public int Def, Def3;
        public int[] DefList = [];
        public string DefText = "";
        public bool Persist, Only2003;
        public int SizeId;
        public bool SizeCounts, SizePersist;
        public int Index;
    }

    private sealed class XStruct(string name)
    {
        public string Name { get; } = name;
        public XField[] Fields = [];
        public bool HasId;
        public readonly Dictionary<int, int> ById = [];
        public readonly Dictionary<string, int> ByName = [];
    }

    private sealed class XFlags(string name, string[] names, bool[] only2003)
    {
        public string Name { get; } = name;
        public string[] Names { get; } = names;
        public bool[] Only2003 { get; } = only2003;
    }

    private static readonly Dictionary<string, XStruct> Structs = [];
    private static readonly Dictionary<string, XFlags> FlagSets = [];

    static EasyXml()
    {
        XStruct? open = null;
        var fields = new List<XField>();
        string? flagsName = null;
        var flagNames = new List<string>();
        var flagOnly = new List<bool>();
        void Close()
        {
            if (open != null)
            {
                open.Fields = [.. fields];
                for (int i = 0; i < open.Fields.Length; i++)
                {
                    open.Fields[i].Index = i;
                    open.ById[open.Fields[i].Id] = i;
                    open.ByName[open.Fields[i].Name] = i;
                }
            }
            if (flagsName != null) FlagSets[flagsName] = new XFlags(flagsName, [.. flagNames], [.. flagOnly]);
            (open, flagsName) = (null, null);
            fields.Clear();
            flagNames.Clear();
            flagOnly.Clear();
        }
        foreach (string line in Data.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (line[0] == '#')
            {
                Close();
                open = Structs[line[1..]] = new XStruct(line[1..]);
                continue;
            }
            if (line[0] == '&')
            {
                Close();
                flagsName = line[1..];
                continue;
            }
            string[] p = line.Split('|');
            if (flagsName != null)
            {
                flagNames.Add(p[0]);
                flagOnly.Add(p[1] == "1");
                continue;
            }
            char kind = p[2][0];
            var f = new XField
            {
                Id = int.Parse(p[0]), Name = p[1], Kind = kind, Of = p[3], Persist = p[6] == "1", Only2003 = p[7] == "1",
                SizeId = p[8].Length > 0 ? int.Parse(p[8]) : 0, SizeCounts = p[9] == "1", SizePersist = p[10] == "1",
            };
            if (kind == 'V') f.DefList = p[4].Length == 0 ? [] : [.. p[4].Split(',').Select(int.Parse)];
            else if (kind == 'T') f.DefText = p[4];
            else if (kind is 'I' or 'B') (f.Def, f.Def3) = (int.Parse(p[4]), int.Parse(p[5]));
            fields.Add(f);
        }
        Close();
        foreach (var s in Structs.Values)
            foreach (var f in s.Fields)
                if (f.Kind == 'A') Structs[f.Of].HasId = true;
        Structs["MapInfo"].HasId = true;
    }

    private sealed class SV(XStruct def)
    {
        public XStruct Def { get; } = def;
        public int Id;
        public readonly object?[] V = new object?[def.Fields.Length];
        public object? this[string name] => V[Def.ByName[name]];
    }

    private sealed record XCommand(int Code, int Indent, string Text, int[] Args);

    private sealed class TreeV
    {
        public List<SV> Maps = [];
        public int[] Order = [];
        public int Active;
        public SV Start = null!;
    }

    private const int SystemField = 0x16, EngineField = 0x0A;

    public static bool IsDatabase2003(byte[] lcf)
    {
        int pos = 0;
        LcfIO.ReadHeader(lcf, ref pos);
        var top = LcfIO.ReadStruct(lcf, ref pos);
        return LcfIO.ReadStruct(top.Get(SystemField)).Int(EngineField) == 2003;
    }

    private static bool PersistsWhenDefault(XField f, XStruct s, bool k3)
    {
        // Terms 1 and 3 only exist in RPG Maker 2000.
        if (s.Name == "Terms" && k3 && f.Id is 1 or 3) return false;
        if (s.Name == "Database" && f.Name == "version") return k3;
        return f.Persist;
    }

    private static readonly Dictionary<(string, bool), SV> DefaultStructs = [];

    private static SV NewStruct(XStruct def, bool k3)
    {
        var v = new SV(def);
        foreach (var f in def.Fields) v.V[f.Index] = Default(f, k3);
        if (def.Name == "Actor") PadParameters(v, k3);
        return v;
    }

    private static SV DefaultStruct(XStruct def, bool k3)
    {
        lock (DefaultStructs)
        {
            if (!DefaultStructs.TryGetValue((def.Name, k3), out var v)) DefaultStructs[(def.Name, k3)] = v = NewStruct(def, k3);
            return v;
        }
    }

    private static object? Default(XField f, bool k3) => f.Kind switch
    {
        'I' or 'B' => k3 ? f.Def3 : f.Def,
        'T' => f.DefText,
        'S' => NewStruct(Structs[f.Of], k3),
        'A' => new List<SV>(),
        'V' => f.DefList,
        'C' => new List<XCommand>(),
        'M' => new List<MoveStep>(),
        'F' => new bool[FlagSets[f.Of].Names.Length],
        'P' => new int[6][] { [], [], [], [], [], [] },
        'Q' => new int[5],
        'R' => new int[4],
        _ => null,
    };

    private static void PadParameters(SV actor, bool k3)
    {
        int index = actor.Def.ByName["parameters"];
        var lists = (int[][])actor.V[index]!;
        int length = k3 ? 99 : 50;
        int[] fill = [1, 0, 1, 1, 1, 1];
        var padded = new int[6][];
        for (int i = 0; i < 6; i++)
        {
            padded[i] = lists[i].Length >= length ? lists[i] : [.. lists[i], .. Enumerable.Repeat(fill[i], length - lists[i].Length)];
        }
        actor.V[index] = padded;
    }

    private static bool Same(XField f, object? a, object? b)
    {
        switch (f.Kind)
        {
            case 'I' or 'B': return (int)a! == (int)b!;
            case 'T': return (string)a! == (string)b!;
            case 'S': return SameStruct((SV)a!, (SV)b!);
            case 'A':
                var (la, lb) = ((List<SV>)a!, (List<SV>)b!);
                return la.Count == lb.Count && la.Zip(lb).All(p => p.First.Id == p.Second.Id && SameStruct(p.First, p.Second));
            case 'F': return ((bool[])a!).AsSpan().SequenceEqual((bool[])b!);
            case 'V' or 'Q' or 'R': return ((int[])a!).AsSpan().SequenceEqual((int[])b!);
            case 'P': return ((int[][])a!).Zip((int[][])b!).All(p => p.First.AsSpan().SequenceEqual(p.Second));
            case 'C':
                var (ca, cb) = ((List<XCommand>)a!, (List<XCommand>)b!);
                return ca.Count == cb.Count && ca.Zip(cb).All(p => p.First.Code == p.Second.Code && p.First.Indent == p.Second.Indent &&
                                                                    p.First.Text == p.Second.Text && p.First.Args.AsSpan().SequenceEqual(p.Second.Args));
            case 'M': return ((List<MoveStep>)a!).SequenceEqual((List<MoveStep>)b!);
            default: return true;
        }
    }

    private static bool SameStruct(SV a, SV b)
    {
        foreach (var f in a.Def.Fields)
            if (!Same(f, a.V[f.Index], b.V[f.Index])) return false;
        return true;
    }

    private static string HeaderOf(LcfPart part) => part switch { LcfPart.Database => "LcfDataBase", LcfPart.Tree => "LcfMapTree", _ => "LcfMapUnit" };

    public static string ToXml(LcfPart part, byte[] lcf, Encoding encoding, bool is2003)
    {
        if (part == LcfPart.Tree) return WriteXml(ReadTree(lcf, is2003, encoding), is2003);
        int pos = 0;
        string header = LcfIO.ReadHeader(lcf, ref pos);
        if (header != HeaderOf(part)) throw new InvalidDataException($"The file does not start with {HeaderOf(part)}.");
        bool k3 = part == LcfPart.Database ? IsDatabase2003(lcf) : is2003;
        var root = ReadStruct(Structs[part == LcfPart.Database ? "Database" : "Map"], lcf, ref pos, k3, encoding);
        if (part == LcfPart.Database) SetupActors(root, k3);
        return WriteXml(part, root, k3);
    }

    private static void SetupActors(SV db, bool k3)
    {
        foreach (var actor in (List<SV>)db["actors"]!) PadParameters(actor, k3);
    }

    public static byte[] ToLcf(LcfPart part, string xml, Encoding encoding, bool is2003)
    {
        var root = ParseXml(xml);
        if (part == LcfPart.Tree)
        {
            var tree = ReadTreeXml(root, is2003);
            return WriteTree(tree, is2003, encoding);
        }
        var def = Structs[part == LcfPart.Database ? "Database" : "Map"];
        var node = Child(root, def.Name) ?? throw new InvalidDataException($"The XML has no {def.Name} element.");
        bool k3 = part == LcfPart.Database ? DatabaseIs2003(node) : is2003;
        var v = ReadNode(def, node, k3);
        if (part == LcfPart.Database) SetupActors(v, k3);
        using var ms = new MemoryStream();
        LcfIO.WriteHeader(ms, HeaderOf(part));
        WriteStruct(def, v, ms, k3, encoding, terminate: part == LcfPart.Map);
        return ms.ToArray();
    }

    private static bool DatabaseIs2003(XNode database)
    {
        var id = Child(Child(Child(database, "system"), "System"), "ldb_id");
        return id != null && ParseInt(id.Text) == 2003;
    }
}
