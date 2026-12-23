using System.Globalization;
using System.Text;

namespace Ayumu_Yumeji.Lcf;

public static partial class EasyXml
{
    private static readonly string[] ParameterNames = ["maxhp", "maxsp", "attack", "defense", "spirit", "agility"];
    private static readonly string[] EquipmentNames = ["weapon_id", "shield_id", "armor_id", "helmet_id", "accessory_id"];
    private static readonly string[] RectNames = ["l", "t", "r", "b"];
    private static readonly string[] MoveValueNames = ["parameter_a", "parameter_b", "parameter_c"];

    private sealed class XmlOut
    {
        private readonly StringBuilder _text = new("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n");
        private int _indent;
        private bool _atStart = true;

        public override string ToString() => _text.ToString();

        private void NewLine()
        {
            if (_atStart) return;
            _text.Append('\n');
            _atStart = true;
        }

        private void Indent()
        {
            if (!_atStart) return;
            _text.Append(' ', _indent);
            _atStart = false;
        }

        public void Begin(string name, int? id = null)
        {
            NewLine();
            Indent();
            _text.Append('<').Append(name);
            if (id != null) _text.Append(" id=\"").Append(id.Value.ToString("0000", CultureInfo.InvariantCulture)).Append('"');
            _text.Append('>');
            _indent++;
        }

        public void End(string name)
        {
            _indent--;
            Indent();
            _text.Append("</").Append(name).Append('>');
            NewLine();
        }

        public void Raw(string value)
        {
            Indent();
            _text.Append(value);
        }

        public void Str(string value)
        {
            Indent();
            foreach (char c in value)
            {
                switch (c)
                {
                    case '<': _text.Append("&lt;"); break;
                    case '>': _text.Append("&gt;"); break;
                    case '&': _text.Append("&amp;"); break;
                    case '\n' or '\r' or '\t': _text.Append(c); break;
                    case < ' ': _text.Append("&#x").Append((0xE000 + c).ToString("x4", CultureInfo.InvariantCulture)).Append(';'); break;
                    default: _text.Append(c); break;
                }
            }
        }

        public void Node(string name, string value)
        {
            Begin(name);
            Raw(value);
            End(name);
        }

        public void Node(string name, int value) => Node(name, Number(value));

        public void Text(string name, string value)
        {
            Begin(name);
            Str(value);
            End(name);
        }

        public void Group(string name, IEnumerable<(string Name, string Value)> nodes)
        {
            Begin(name);
            foreach (var (node, value) in nodes) Node(node, value);
            End(name);
        }
    }

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Join(IEnumerable<int> values) => string.Join(' ', values.Select(Number));

    private static string YesNo(bool on) => on ? "T" : "F";

    private static string WriteXml(LcfPart part, SV root, bool k3)
    {
        var w = new XmlOut();
        string name = part == LcfPart.Database ? "LDB" : "LMU";
        w.Begin(name);
        WriteStructXml(w, root, k3);
        w.End(name);
        return w.ToString();
    }

    private static string WriteXml(TreeV tree, bool k3)
    {
        var w = new XmlOut();
        w.Begin("LMT");
        w.Begin("TreeMap");
        w.Begin("maps");
        foreach (var map in tree.Maps) WriteStructXml(w, map, k3);
        w.End("maps");
        w.Node("tree_order", Join(tree.Order));
        w.Node("active_node", tree.Active);
        w.Begin("start");
        WriteStructXml(w, tree.Start, k3);
        w.End("start");
        w.End("TreeMap");
        w.End("LMT");
        return w.ToString();
    }

    private static void WriteStructXml(XmlOut w, SV s, bool k3)
    {
        w.Begin(s.Def.Name, s.Def.HasId ? s.Id : null);
        foreach (var f in s.Def.Fields)
        {
            if (f.Kind == 'X') continue;
            w.Begin(f.Name);
            WriteFieldXml(w, f, s.V[f.Index], k3);
            w.End(f.Name);
        }
        w.End(s.Def.Name);
    }

    private static void WriteFieldXml(XmlOut w, XField f, object? value, bool k3)
    {
        switch (f.Kind)
        {
            case 'I': w.Raw(Number((int)value!)); break;
            case 'B': w.Raw(YesNo((int)value! != 0)); break;
            case 'T': w.Str((string)value!); break;
            case 'S': WriteStructXml(w, (SV)value!, k3); break;
            case 'A':
                foreach (var item in (List<SV>)value!) WriteStructXml(w, item, k3);
                break;
            case 'V':
                int[] numbers = (int[])value!;
                w.Raw(f.Of switch
                {
                    "b" => string.Join(' ', numbers.Select(n => YesNo(n != 0))),
                    "u32" => string.Join(' ', numbers.Select(n => ((uint)n).ToString(CultureInfo.InvariantCulture))),
                    _ => Join(numbers),
                });
                break;
            case 'C':
                foreach (var command in (List<XCommand>)value!) WriteCommandXml(w, command);
                break;
            case 'M':
                foreach (var move in (List<MoveStep>)value!) WriteMoveXml(w, move);
                break;
            case 'F':
                var set = FlagSets[f.Of];
                w.Group(set.Name, set.Names.Zip((bool[])value!, (name, on) => (name, YesNo(on))).Where((_, i) => k3 || !set.Only2003[i]));
                break;
            case 'P': w.Group("Parameters", ParameterNames.Zip(((int[][])value!).Select(Join))); break;
            case 'Q': w.Group("Equipment", EquipmentNames.Zip(((int[])value!).Select(Number))); break;
            case 'R': w.Group("Rect", RectNames.Zip(((int[])value!).Select(Number))); break;
        }
    }

    private static void WriteCommandXml(XmlOut w, XCommand c)
    {
        w.Begin("EventCommand");
        w.Node("code", c.Code);
        w.Node("indent", c.Indent);
        w.Text("string", c.Text);
        w.Node("parameters", Join(c.Args));
        w.End("EventCommand");
    }

    private static void WriteMoveXml(XmlOut w, MoveStep step)
    {
        w.Begin("MoveCommand");
        w.Node("command_id", step.Code);
        if (step.HasText) w.Text("parameter_string", step.Text);
        foreach (var (name, value) in MoveValueNames.Zip(step.Values)) w.Node(name, value);
        w.End("MoveCommand");
    }
}
