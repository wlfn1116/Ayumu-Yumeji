using System.Globalization;
using static Ayumu_Yumeji.Lcf.Words;

namespace Ayumu_Yumeji.Lcf;

public sealed partial class CommandText
{
    public string Switch(int id) => $"[{id:0000}:{Term(db.SwitchName(id))}]";
    public string Variable(int id) => $"[{id:0000}:{Term(db.VariableName(id))}]";
    public string Item(int id) => $"[{id:0000}:{Term(db.ItemName(id))}]";
    public string MapName(int id) => Numbered(id, TreeName(id));

    private string Record(DbSection section, int id) => $"[{id:0000}:{Term(db.Name(section, id))}]";
    private string Actor(int id) => $"[{id:0000}:{Term(db.ActorName(id))}]";
    private string BattleCommand(int id) => $"[{id:0000}:{Term(db.BattleCommandName(id))}]";
    private string Skill(int id) => $"[{id:0000}:{Term(db.SkillName(id))}]";

    private string Term(string name) => translation?.Term(name) ?? name;

    private string TreeName(int map)
    {
        string name = tree.Name(map);
        return translation?.MapName(name) ?? name;
    }

    public string Place(int map, int x, int y) => $"{Node(map)} {Square(x, y)}";
    public static string Square(int x, int y) => $"({x:000},{y:000})";

    public string Node(int map) => $"{map:0000}:{TreeName(map)}";

    public static string EventName(int id) => id switch
    {
        10001 => "Player", 10002 => "Boat", 10003 => "Ship", 10004 => "Airship", 10005 => "This event", _ => $"EV{id:0000}",
    };

    private string Who(EventCommand c) => c.Arg(0) switch
    {
        0 => "Entire party",
        1 => Actor(c.Arg(1)),
        _ => "Variable " + Variable(c.Arg(1)),
    };

    private string Operand(int byVariable, int value) => byVariable == 0 ? value.ToString() : "Variable " + Variable(value);

    private string Percent(int mode, int value) => mode == 1 ? Operand(1, value) : value + "%";

    private static string Sign(int decrease) => decrease == 0 ? "+" : "-";

    private static string Seconds(int tenths) => (tenths / 10.0).ToString("0.0", CultureInfo.InvariantCulture) + " sec";

    private static string Minutes(int seconds) => $"{seconds / 60} min {seconds % 60} sec";

    private static string Wait(int flag) => flag != 0 ? ", Wait" : "";

    private static string[] FormChoices(int code, int index, int when = -1, bool is2003 = true) =>
        Array.Find(CommandForms.Of(code, is2003)!.Params, param => param.Index == index && param.Choices.Length > 0 &&
                                                                   (when < 0 || param.When.Any(held => held.Values.Contains(when))))!.Choices;

    private string PictureExtras(EventCommand c)
    {
        int A(int i) => c.Arg(i);
        var parts = new List<string>();
        if (A(18) > 0 && A(19) != 0) parts.Add($"Last {A(18)} characters from Variable {Variable(A(19))}");
        if (A(22) > 0)
        {
            parts.Add($"Sprite sheet {A(22)}x{A(23)}");
            parts.Add(A(24) switch
            {
                1 => "Frame Variable " + Variable(A(25)),
                2 => $"Animated {A(25)}/sec{(A(26) != 0 ? ", Once" : "")}",
                _ => "Frame " + A(25),
            });
        }
        if (c.Args.Length > 29)
        {
            if (A(27) != 7) parts.Add("On map, " + Named(MapLayers, A(27)));
            if (A(28) != 0) parts.Add("During battle, " + Named(BattleLayers, A(28)));
            int normal = CommandForms.Of(Cmd.ShowPicture, true)!.Absent(c.Args, 29);
            foreach (var (bit, changed) in PictureFlags)
                if (((A(29) ^ normal) & bit) != 0) parts.Add(changed);
        }
        return parts.Count == 0 ? "" : ", " + string.Join(", ", parts);
    }

    private string ManiacPictureExtras(EventCommand c, int flagsAt)
    {
        int A(int i) => c.Arg(i);
        var parts = new List<string>();
        if (A(1) >> 8 != 0) parts.Add("Origin " + Named(CommandForms.Origins.Split(';'), A(1) >> 8));
        if ((A(flagsAt) >> 8 & 3) != 0) parts.Add(Named(["Normal", "Multiply", "Add", "Overlay"], A(flagsAt) >> 8 & 3));
        if ((A(flagsAt) >> 12 & 1) != 0) parts.Add("Flip horizontally");
        if ((A(flagsAt) >> 12 & 2) != 0) parts.Add("Flip vertically");
        return parts.Count == 0 ? "" : ", " + string.Join(", ", parts);
    }

    private string Coordinates(int byVariable, int x, int y) =>
        byVariable == 0 ? Square(x, y) : $"Variable {Variable(x)}, {Variable(y)}";

    private static string Access(int value) => value == 0 ? "Disable" : "Enable";

    private static string File(string name) => name.Length == 0 ? Words.None : name;

    internal static string Graphic(string name, int index) => name.Length == 0 ? Words.None : $"{name} {index + 1}";
}
