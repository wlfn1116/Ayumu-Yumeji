namespace Ayumu_Yumeji.Lcf;

public readonly record struct LoopBreak(CommandPlace At, LoopExit Exit);

public readonly record struct WeatherUse(CommandPlace At, Weather Weather, Need[] Beside);

public readonly record struct CommandPlace(int Map, int Event, int Page, int Line) : IComparable<CommandPlace>
{
    public bool InCommonEvent => Map == 0;
    public bool InBattle => Map < 0;
    public int Part => Math.Max(Map, 0);
    internal (int Event, int Page) Owner => (Event, InCommonEvent ? -1 : Page);

    public int CompareTo(CommandPlace other) => (Map, Event, Page, Line).CompareTo((other.Map, other.Event, other.Page, other.Line));
}

public enum UseKind : byte { Read, Write, PageCondition, Pointer, Sale, Name }

public readonly record struct Use(CommandPlace At, UseKind Kind, byte Op = 0, int Value = int.MinValue)
{
    public const byte Skipped = 1;

    public bool GivesItem => Kind == UseKind.Sale || Kind == UseKind.Write && Op == 0;
    public bool TakesItem => Kind == UseKind.Write && Op == 1;
}

public readonly record struct Assignment(CommandPlace At, int First, int Last, bool ByPointer, byte Op, byte Operand, int X, int Y)
{
    public const byte Rolled = 3, Here = 100, Unknown = 255;

    public static byte OperandOf(EventCommand c) => c.Arg(4) switch
    {
        Rolled when (c.Arg(7) & 0xFF) != 0 => Unknown,
        >= 0 and <= Rolled and var operand => (byte)operand,
        6 when c.Arg(6) == 0 && (c.Arg(7) & 15) == 0 && c.Arg(5) is not (>= 10002 and <= 10004) => Here,
        _ => Unknown,
    };

    public static Assignment To(int variable, CommandPlace at, byte operand = Unknown) => To(variable, variable, at, operand);

    public static Assignment To(int first, int last, CommandPlace at, byte operand = Unknown) => new(at, first, last, false, 0, operand, 0, 0);

    public static Assignment ToAny(CommandPlace at) => new(at, -1, -1, true, 0, Unknown, 0, 0);
}

public readonly record struct VariableTeleport(CommandPlace At, int Variable, Numbers? Maps, int X = -1, int Y = -1, int Guard = 0);

public readonly record struct CalledTeleport(CommandPlace At, CommandPlace Call, bool Fixed, int Variable, Numbers? Maps, int X, int Y, int Guard)
{
    public int Through => At.InCommonEvent ? At.Event : 0;
    public CommandPlace OnMap => At.InCommonEvent ? Call : At;
}

public readonly record struct PickedCall(CommandPlace At, int Code)
{
    public bool RunsEvents => Code is 0 or Cmd.CallEvent;
    public bool Teleports => Code is 0 or Cmd.Teleport or Cmd.RecallLocation or Cmd.SetVehicleLocation;

    public static PickedCall? Of(EventCommand c, CommandPlace at) => c.Code switch
    {
        Cmd.CallEvent when c.Arg(0) > 2 => new(at, Cmd.CallEvent),
        Cmd.CallCommand => new(at, (c.Arg(0) & 15) == 0 && c.Arg(1) != Cmd.CallCommand ? c.Arg(1) : 0),
        _ => null,
    };
}

public readonly record struct RangeUse(CommandPlace At, int First, int Last, UseKind Kind, byte Op = 0, int Value = int.MinValue)
{
    public static RangeUse Of(CommandPlace at, int one, int other, UseKind kind, byte op = 0, int value = int.MinValue) =>
        new(at, Math.Min(one, other), Math.Max(one, other), kind, op, value);
}

public readonly record struct MapLink(CommandPlace At, int X, int Y, int ToMap, int ToX, int ToY, int Guard = 0);
