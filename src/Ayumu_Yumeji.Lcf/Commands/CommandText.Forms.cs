using System.Globalization;
using static Ayumu_Yumeji.Lcf.Words;

namespace Ayumu_Yumeji.Lcf;

public sealed partial class CommandText
{
    private string Blocks(string transition) => db.Is2003 ? transition.Replace("blocks from above", "block from above") : transition;

    private string FormLine(EventCommand c, string text, string name)
    {
        if (CommandForms.Of(c.Code, c.Args, true) is not { } def) return c.Args.Length > 0 ? $"{name}: ({string.Join(", ", c.Args)})" : name;
        var parts = new List<string>();
        string row = "";
        var pieces = def.Pieces(c.Args).ToList();
        string[] cut = def.PieceTexts(text, c.Args);
        for (int k = 0; k <= def.Params.Length; k++)
        {
            if (k == def.TextAfter && def.TextUsed(c.Args) && text.Length > 0) parts.Add($"\"{text}\"");
            if (k == def.Params.Length) break;
            var param = def.Params[k];
            if (!param.AppliesTo(c.Args, db.Is2003)) continue;
            if ((!param.SameRow || param.Label.Length > 0) && (param.Kind == ParamKind.Flag ? param.Group : param.Name) is { Length: > 0 } heading) row = heading;
            bool selects = param.Kind == ParamKind.Choice && !param.SameRow && k + 1 < def.Params.Length && def.Params[k + 1].SameRow;
            if (param.Plain || param.IsMode || selects || param.Kind is ParamKind.TintSample or ParamKind.FlashSample) continue;
            int value = param.Read(c.Args);
            if (param.Kind == ParamKind.Flag)
            {
                if (param.Group is "Option" or "Options" && (param.Mask == 0 ? value != 0 : (value & param.Mask) != 0)) parts.Add(param.Label);
                continue;
            }
            string shown = param.Kind switch
            {
                ParamKind.Results => Results(c),
                ParamKind.Rest => string.Join(" ", c.Args.Skip(param.Index)),
                ParamKind.Events => string.Join(" ", Enumerable.Range(param.At(c.Args), param.Length(c.Args)).Select(at => EventName(c.Arg(at)))),
                ParamKind.Part => cut[pieces.IndexOf(param)].Length > 0 ? $"\"{cut[pieces.IndexOf(param)]}\"" : "",
                ParamKind.Segment => Segment(param, c.Args, text),
                ParamKind.Square => Square(value, c.Arg(param.At(c.Args) + 1)),
                _ => Shown(param, value),
            };
            if (shown.Length > 0) parts.Add(row.Length > 0 ? $"{row}: {shown}" : shown);
        }
        return parts.Count == 0 ? name : $"{name}: {string.Join(", ", parts)}";
    }

    private string Results(EventCommand c) => string.Join(", ", CommandWrites.ScriptResults(c).Select(result => result.Type switch
    {
        0 => "Switch " + Switch(result.Id),
        2 => "Variable " + Variable(result.Id),
        4 => "String " + Record(DbSections.StringVariables, result.Id),
        1 or 3 or 5 => $"{Named(CommandForms.ResultNames, result.Type)} {Variable(result.Id)}",
        _ => $"{result.Type} {result.Id}",
    }));

    private string Segment(ParamDef param, int[] args, string text)
    {
        var (modes, texts) = TextPieces.Split(text);
        int mode = modes[param.Index];
        int id = param.Reference >= 0 ? (param.Reference < args.Length ? args[param.Reference] : 0) : TextPieces.Referred(texts[param.Index]) ?? 0;
        return mode switch
        {
            0 => texts[param.Index].Length > 0 ? $"\"{texts[param.Index]}\"" : "",
            1 => "String " + Record(DbSections.StringVariables, id),
            _ => "Variable " + Variable(id),
        };
    }

    private string Shown(ParamDef param, int value) => param.Kind switch
    {
        ParamKind.Choice or ParamKind.Options => param.Choices.ElementAtOrDefault(value - param.First) ?? value.ToString(),
        _ when param.Zero.Length > 0 && value == param.ZeroIs && param.Kind != ParamKind.Actor => Words.None,
        ParamKind.CommonEvent => Record(DbSections.CommonEvents, value),
        ParamKind.Tileset => Record(DbSections.Tilesets, value),
        ParamKind.Animation => Record(DbSections.Animations, value),
        ParamKind.Variable => (param.Writes ? "" : param.Points || param.Through ? param.Pointed + " " : "Variable ") + Variable(value),
        ParamKind.Switch => (param.Writes ? "" : "Switch ") + Switch(value),
        ParamKind.StringVariable => "String " + Record(DbSections.StringVariables, value),
        ParamKind.Target or ParamKind.Event => EventName(value),
        ParamKind.Actor => Actor(value),
        _ => $"{(value / (double)param.Scale).ToString("0.###", CultureInfo.InvariantCulture)} {param.After}".TrimEnd(),
    };

    private string LoopText(EventCommand c)
    {
        int A(int i) => c.Arg(i);
        string First() => Valued(A(1) & 15, A(2));
        string Second() => Valued(A(1) >> 4 & 15, A(3));
        string text = A(0) switch
        {
            1 => First() + " times",
            2 => $"Count up from {First()} to {Second()}",
            3 => $"Count down from {First()} to {Second()}",
            4 => $"While {First()} {Named(Compares, A(1) >> 8)} {Second()}",
            5 => $"Do while {First()} {Named(Compares, A(1) >> 8)} {Second()}",
            _ => "",
        };
        return A(4) > 0 ? $"{text}, Store count in variable {Variable(A(4))}" : text;
    }

    private static string Expression(int[] args, int at, int length) =>
        at >= 0 && length >= 0 && length <= args.Length - at && ManiacExpression.TryRead(args.AsSpan(at, length), many: false, out string text, out _) ? text : "Expression";

    private string StringSide(int mode, int id, string text) => mode switch
    {
        0 => $"\"{text}\"",
        1 => "String " + Record(DbSections.StringVariables, id),
        _ => "String ID " + Variable(id),
    };

    private string Picked(int mode, int value, Func<int, string> name) => mode == 0 ? name(value) : Valued(mode, value);

    private string Valued(int mode, int value) => mode switch
    {
        1 => "Variable " + Variable(value),
        2 => "Variable ID " + Variable(value),
        _ => value.ToString(),
    };
}
