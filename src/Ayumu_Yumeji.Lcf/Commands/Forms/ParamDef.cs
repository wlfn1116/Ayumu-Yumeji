using static Ayumu_Yumeji.Lcf.PlayerLimits;

namespace Ayumu_Yumeji.Lcf;

public enum ParamKind
{
    Number, Flag, Choice, Options, Slider, Time, Switch, Variable, Item, Actor, Skill, State, CommonEvent, Animation, Tileset,
    Target, Event, Troop, Place, Square, Tile, Class, BattleCommand, Terrain,
    TintSample, FlashSample, StringVariable, Events, Results, Rest, Part, Segment, Expression, ExpressionTail, ExpressionList,
}

public readonly record struct Slot(int Index, int Nibble = -1, int Shift = -1, int Width = 1)
{
    private int Mask => (1 << Width * 4) - 1;

    public int Bits => Nibble < 0 ? -1 : Mask << Nibble * 4;

    public int At(IReadOnlyList<int> args) => Index + (Shift >= 0 && Shift < args.Count ? Math.Clamp(args[Shift], 0, args.Count) : 0);

    public int Read(IReadOnlyList<int> args)
    {
        int at = At(args), value = at < args.Count ? args[at] : 0;
        return Nibble < 0 ? value : value >> Nibble * 4 & Mask;
    }

    public int Written(int whole, int value) => Nibble < 0 ? value : whole & ~(Mask << Nibble * 4) | (value & Mask) << Nibble * 4;
}

public readonly record struct Condition(Slot Slot, int[] Values);

public sealed record ParamDef(int Index, string Label, ParamKind Kind, string[] Choices, Condition[] When)
{
    public int Nibble { get; init; } = -1;
    public int Shift { get; init; } = -1;
    public int Width { get; init; } = 1;
    public int Reference { get; init; } = -1;
    public int Until { get; init; } = -1;
    public bool Ends { get; init; }
    public string Folder { get; init; } = "";
    public int Counted { get; init; } = -1;
    public bool Writes { get; init; }
    public bool Points { get; init; }
    public bool Through { get; init; }
    public string Pointed { get; init; } = "";
    public int Run { get; init; } = 1;
    public bool[] ChoiceManiac { get; init; } = [];
    public string Group { get; init; } = "";
    public bool SameRow { get; init; }
    public string After { get; init; } = "";
    public int Min { get; init; }
    public int Max { get; init; }
    public int Scale { get; init; } = 1;
    public int First { get; init; }
    public string Zero { get; init; } = "";
    public int ZeroIs { get; init; }
    public bool Only2003 { get; init; }
    public bool Newer { get; init; }
    public bool Maniac { get; init; }
    public bool Plain { get; init; }
    public bool[] ChoiceOnly2003 { get; init; } = [];
    public bool[] ChoiceNewer { get; init; } = [];
    public int Absent { get; init; }
    public int Mask { get; init; }
    public bool Numbering { get; init; }
    public bool Past { get; init; }
    public bool Below { get; init; }

    public int[] Order { get; init; } = [];

    public IEnumerable<int> Listed => Order.Length > 0 ? Order : Enumerable.Range(0, Choices.Length);

    public bool IsExpression => Kind is ParamKind.Expression or ParamKind.ExpressionTail or ParamKind.ExpressionList;

    public bool Bounded => Min != 0 || Max != 0;

    public string Name => Label.Length > 0 ? Label : Group;

    public int Most => Numbering ? FileLimits.Names : Past ? MostInt / Scale : Max;

    public int Least => Below ? -MostInt / Scale : Min;

    public int Span => Kind switch { ParamKind.Place => 3, ParamKind.Square => 2, ParamKind.TintSample or ParamKind.FlashSample => 4, _ => 1 };

    public bool IsMode => Kind == ParamKind.Choice && Choices.Length > 0 && Choices[0] is CommandForms.ConstantMode or CommandForms.TextMode;

    public Slot Slot => new(Index, Nibble, Shift, Width);

    public int Bits => Mask == 0 ? Slot.Bits : Mask << Math.Max(0, Nibble) * 4;

    public int At(IReadOnlyList<int> args) => Slot.At(args);

    public int Read(IReadOnlyList<int> args) => Slot.Read(args);

    public int Length(IReadOnlyList<int> args) =>
        Kind switch
        {
            ParamKind.Expression => Math.Clamp(At(args) is >= 1 and var at && at - 1 < args.Count ? args[at - 1] : 0, 0, Math.Max(0, args.Count - At(args))),
            ParamKind.Events => Entries(args),
            ParamKind.Results => Entries(args) * 2,
            ParamKind.ExpressionTail or ParamKind.ExpressionList => Math.Max(0, args.Count - At(args)),
            _ => Span,
        };

    public int Entries(IReadOnlyList<int> args) =>
        Math.Clamp(Counted < args.Count ? args[Counted] : 0, 0, Math.Max(0, args.Count - At(args)) / (Kind == ParamKind.Results ? 2 : 1));

    public bool Used(IReadOnlyList<int> args) => CommandForms.Holds(When, args);

    internal bool Knows(int value) => Kind is not (ParamKind.Choice or ParamKind.Options) || Choices.ElementAtOrDefault(value - First) is { Length: > 0 };

    internal bool Alternative(ParamDef other) =>
        Index == other.Index && When.Length == other.When.Length &&
        When.Zip(other.When).Count(pair => pair.First.Slot != pair.Second.Slot || !pair.First.Values.AsSpan().SequenceEqual(pair.Second.Values)) == 1;

    public bool AppliesTo(IReadOnlyList<int> args, bool is2003) => (!Only2003 || is2003) && Used(args);

    public bool Offers(int choice, bool is2003) => is2003 || choice >= ChoiceOnly2003.Length || !ChoiceOnly2003[choice];

    public bool ManiacHeld(IReadOnlyList<int> args) => Maniac && (Kind, First) switch
    {
        (ParamKind.Flag, _) when Mask != 0 => (Read(args) & Mask) != 0,
        (_, > 0) => Read(args) - First is >= 0 and var at && at < Choices.Length,
        _ => Read(args) != 0,
    };
}
