namespace Ayumu_Yumeji.Lcf;

public readonly record struct LoopBreak(CommandPlace At, LoopExit Exit);

public readonly record struct WeatherUse(CommandPlace At, Weather Weather, Need[] Beside);

public readonly record struct CommandPlace(int Map, int Event, int Page, int Line) : IComparable<CommandPlace>
{
    public bool InCommonEvent => Map == 0;
    public bool InBattle => Map < 0;
    public int Part => Math.Max(Map, 0);

    public int CompareTo(CommandPlace other) => (Map, Event, Page, Line).CompareTo((other.Map, other.Event, other.Page, other.Line));
}

public enum UseKind : byte { Read, Write, PageCondition, Pointer, Sale, Name }

public readonly record struct Use(CommandPlace At, UseKind Kind, byte Op = 0, int Value = int.MinValue)
{
    public bool GivesItem => Kind == UseKind.Sale || Kind == UseKind.Write && Op == 0;
    public bool TakesItem => Kind == UseKind.Write && Op == 1;
}

public readonly record struct Assignment(CommandPlace At, int First, int Last, bool ByPointer, byte Op, byte Operand, int X, int Y)
{
    public const byte Here = 100, Unknown = 255;

    public static Assignment To(int variable, CommandPlace at, byte operand = Unknown) => new(at, variable, variable, false, 0, operand, 0, 0);
}

public readonly record struct VariableTeleport(CommandPlace At, int Variable, Numbers? Maps, int X = -1, int Y = -1, int Guard = 0);

public readonly record struct CalledTeleport(CommandPlace At, CommandPlace Call, int Variable, Numbers? Maps, int X, int Y, int Guard);

public readonly record struct RangeUse(CommandPlace At, int First, int Last, UseKind Kind, byte Op = 0, int Value = int.MinValue);

public readonly record struct MapLink(CommandPlace At, int X, int Y, int ToMap, int ToX, int ToY, int Guard = 0);
