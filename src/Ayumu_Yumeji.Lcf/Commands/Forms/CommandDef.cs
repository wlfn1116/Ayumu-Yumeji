namespace Ayumu_Yumeji.Lcf;

public sealed record CommandDef(int Code, string TextLabel, string TextFolder, bool Lines, ParamDef[] Params)
{
    public bool HasText { get; init; }
    public int TextIndex { get; init; } = -1;
    public int TextAfter { get; init; }
    public Condition[][] TextWhen { get; init; } = [];

    internal ParamDef[] Naming { get; } = Array.FindAll(Params, param => !param.Plain && !param.Ends && param.Kind is
        ParamKind.Switch or ParamKind.Variable or ParamKind.StringVariable or ParamKind.Item or ParamKind.Actor or ParamKind.Skill or ParamKind.State or ParamKind.CommonEvent);

    private readonly bool _hasPlain = Array.Exists(Params, param => param.Plain);

    public IEnumerable<ParamDef> ParamsFor(IReadOnlyList<int> args, bool is2003, bool maniac = false)
    {
        bool withoutPlain = _hasPlain && (maniac || HoldsManiac(args));
        return Params.Where(param => param.AppliesTo(args, is2003) && !(param.Plain && withoutPlain));
    }

    public bool Covered(ParamDef param, IReadOnlyList<int> args) =>
        Array.Exists(Params, other => !other.Maniac && other.Used(args) && other.Index <= param.Index && param.Index < other.Index + other.Span &&
                                      (other.Knows(other.Read(args)) || !param.Knows(param.Read(args))));

    public bool ManiacOnly(ParamDef param, IReadOnlyList<int> args) =>
        param.ManiacHeld(args) && (param.Mask != 0 ? OnlyKnownFlags(param, args) : param.Nibble > 0 || !Covered(param, args));

    private bool OnlyKnownFlags(ParamDef param, IReadOnlyList<int> args)
    {
        int known = 0;
        foreach (var other in Params)
            if (other.Kind == ParamKind.Flag && other.Slot == param.Slot) known |= other.Mask == 0 ? 1 : other.Mask;
        return (param.Read(args) & ~known) == 0;
    }

    public bool HoldsManiac(IReadOnlyList<int> args) =>
        Array.Exists(Params, param => param.Used(args) &&
            (ManiacOnly(param, args)
             || param.Kind == ParamKind.Choice && param.ChoiceManiac.ElementAtOrDefault(param.Read(args) - param.First)));

    public bool TextAdded => TextLabel.Length == 0 && TextFolder.Length == 0 && !Lines;

    public bool TextUsed(IReadOnlyList<int> args) => HasText && (TextWhen.Length == 0 || TextWhen.Any(when => CommandForms.Holds(when, args)));

    public string FolderFor(IReadOnlyList<int> args) => Code == Cmd.AddMoveRoute ? CommandForms.RouteFolder(args) ?? TextFolder : TextFolder;

    public bool HasPieces => Array.Exists(Params, param => param.Kind == ParamKind.Part);

    public IEnumerable<ParamDef> Pieces(IReadOnlyList<int> args) => Params.Where(param => param.Kind == ParamKind.Part && param.Used(args));

    public string[] PieceTexts(string text, IReadOnlyList<int> args) =>
        TextPieces.Cut(text, [.. Pieces(args).Select(param => param.Reference >= 0 && param.Reference < args.Count ? args[param.Reference] : 0)]);

    public ParamDef? List(IReadOnlyList<int> args) => Array.Find(Params, param => param.Counted >= 0 && param.Counted < args.Count && param.Used(args));

    public int Count => End(param => !param.Maniac);

    private int End(Func<ParamDef, bool> counts) => Params.Where(counts).Select(param => param.Index + param.Span).Append(TextIndex + 1).Max();

    public int Absent(IReadOnlyList<int> args, int index)
    {
        foreach (var (code, echo, source) in CommandForms.Echoes)
            if (code == Code && echo == index) return source < args.Count ? Echoed(args[source]) : 0;
        return Array.Find(Params, param => param.At(args) == index && param.Absent != 0)?.Absent ?? 0;
    }

    public static int Echoed(int value) => Math.Clamp(value, 0, 0xFF);

    public IEnumerable<int> Echoing(int source) =>
        CommandForms.Echoes.Where(echo => echo.Code == Code && echo.Source == source).Select(echo => echo.Index);

    public int Kept(IReadOnlyList<int> args, int original)
    {
        if (args.Count > End(_ => true) || original >= args.Count || HoldsManiac(args)) return args.Count;
        for (int index = original; index < args.Count; index++)
            if (args[index] != Absent(args, index)) return args.Count;
        return original;
    }
}
