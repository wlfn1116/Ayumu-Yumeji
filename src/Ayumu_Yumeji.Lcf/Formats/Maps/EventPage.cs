using System.Text;

namespace Ayumu_Yumeji.Lcf;

public readonly record struct PageCondition(int Flags, int SwitchA, int SwitchB, int Variable, int Value, int Item,
                                            int Actor, int Timer, int Timer2, int Operator)
{
    public const int UsesSwitchA = 1, UsesSwitchB = 2, UsesVariable = 4, UsesItem = 8, UsesActor = 16,
                     UsesTimer = 32, UsesTimer2 = 64, All = 127;

    public static PageCondition None => new(0, 1, 1, 1, 0, 1, 1, 0, 0, 1);

    public bool Any => Flags != 0;

    public bool TakesVariable => (Flags & UsesVariable) == 0;

    public bool TakesSwitch => (Flags & (UsesSwitchA | UsesSwitchB)) != (UsesSwitchA | UsesSwitchB);

    public int[] Switches => ((Flags & UsesSwitchA) != 0, (Flags & UsesSwitchB) != 0) switch
    {
        (true, true) => [SwitchA, SwitchB],
        (true, false) => [SwitchA],
        (false, true) => [SwitchB],
        _ => [],
    };

    public PageCondition WithVariable(int id, int least) =>
        this with { Flags = Flags | UsesVariable, Variable = id, Value = least, Operator = 1 };

    public PageCondition WithSwitch(int id) =>
        (Flags & UsesSwitchA) == 0 ? this with { Flags = Flags | UsesSwitchA, SwitchA = id } : this with { Flags = Flags | UsesSwitchB, SwitchB = id };

    public PageCondition With(Test test) =>
        test.OnSwitch > 0 ? WithSwitch(test.OnSwitch) : test.Item > 0 ? this with { Flags = Flags | UsesItem, Item = test.Item }
        : test.Least is var (variable, value) ? WithVariable(variable, value) : this;

    internal PageCondition Without(Test test) =>
        test.Variable > 0 ? this with { Flags = Flags & ~UsesVariable, Variable = None.Variable, Value = None.Value, Operator = None.Operator }
        : (Flags & UsesSwitchA) != 0 && SwitchA == test.OnSwitch ? this with { Flags = Flags & ~UsesSwitchA, SwitchA = None.SwitchA }
        : this with { Flags = Flags & ~UsesSwitchB, SwitchB = None.SwitchB };

    public bool Takes(Test test) =>
        test.OnSwitch > 0 ? TakesSwitch : test.Item > 0 ? (Flags & UsesItem) == 0 : test.Least != null && TakesVariable;
}

public sealed class EventPage
{
    private StoredFields _raw;
    private ReadRoute? _route;

    public EventPage() : this(new StoredFields([])) { }

    internal EventPage(StoredFields raw) => _raw = raw;

    public int Number { get; set; }
    public PageCondition Condition { get; set; } = PageCondition.None;
    public string CharSet { get; set; } = "";
    public int CharIndex { get; set; }
    public int Direction { get; set; } = 2;
    public int Pattern { get; set; } = 1;
    public bool Translucent { get; set; }
    public int MoveType { get; set; }
    public int MoveFrequency { get; set; } = 3;
    public int Trigger { get; set; }
    public int Layer { get; set; }
    public bool NoOverlap { get; set; }
    public int AnimationType { get; set; }
    public int MoveSpeed { get; set; } = 3;
    public EventCommand[] Commands { get => field ??= EventCommand.Ended([]); set; }
    internal ChunkList Raw => _raw.All;

    public MoveRoute Route(Encoding encoding)
    {
        var data = _raw.Get(RouteField);
        if (_route is not { } read || !(read.Data, read.Encoding).Equals((data, encoding))) _route = read = new ReadRoute(MoveRoute.Read(data, encoding), data, encoding);
        return read.Route;
    }

    private sealed record ReadRoute(MoveRoute Route, ReadOnlyMemory<byte>? Data, Encoding Encoding);

    public void SetRoute(MoveRoute route, Encoding encoding) => Raw.Set(RouteField, route.Write(Raw.Get(RouteField), encoding));

    internal MoveStep[] RouteSwitches =>
        MoveType == CustomRoute && _raw.Get(RouteField) is { } route && route.Span.IndexOfAny((byte)MoveStep.SwitchOn, (byte)MoveStep.SwitchOff) >= 0
            ? [.. MoveRoute.Read(route, Encoding.Latin1).Steps.Where(step => step.HasSwitch)] : [];

    internal bool RouteMayNameFiles =>
        MoveType == CustomRoute && _raw.Get(RouteField) is { } route && route.Span.ContainsAny((byte)MoveStep.ChangeGraphic, (byte)MoveStep.PlaySound);

    internal const int RouteField = 0x29;

    // Frames (1/60 s) per facing when spinning and per step when stepping in place, by move speed 1 to 6. Same values as the engine.
    private static readonly int[] SpinTicks = [24, 16, 12, 8, 6, 4], StepTicks = [16, 12, 10, 8, 7, 6];

    public const int TranslucentAlpha = 159;

    public (int Pattern, int Direction) Shown(long ticks)
    {
        int direction = Math.Clamp(Direction, 0, 3), own = Math.Clamp(Pattern, 0, 2), speed = Math.Clamp(MoveSpeed, 1, 6) - 1;
        switch (AnimationType)
        {
            case 4: return (own, direction);
            case 5: return (own, (int)((direction + ticks / SpinTicks[speed]) % 4));
            case 1 or 3:
                int step = (int)((1 + ticks / StepTicks[speed]) % 4);
                return (step == 3 ? 1 : step, direction);
            default: return (1, direction);
        }
    }

    public IEnumerable<(int Pattern, int Direction)> ShownFrames()
    {
        int direction = Math.Clamp(Direction, 0, 3), own = Math.Clamp(Pattern, 0, 2);
        if (AnimationType == 5)
            for (int d = 0; d < 4; d++) yield return (own, d);
        else if (AnimationType is 1 or 3)
            for (int p = 0; p < 3; p++) yield return (p, direction);
        else yield return (AnimationType == 4 ? own : 1, direction);
    }

    public bool UsesTile => CharSet.Length == 0;

    public static readonly string[] TriggerNames = ["Action button", "Player touch", "Event touch", "Autorun", "Parallel process"];
    public const int ActionButton = 0, PlayerTouch = 1, EventTouch = 2, Autorun = 3, Parallel = 4, CallOnly = 5;
    public static readonly string[] LayerNames = ["Below characters", "Same as characters", "Above characters"];
    public const int BelowCharacters = 0, SameLayer = 1, AboveCharacters = 2;
    public static readonly string[] MoveTypeNames = ["Fixed", "Random", "Vertical", "Horizontal", "Approach player", "Away from player", "Custom"];
    public static readonly string[] AnimationNames =
        ["Standing animation", "Walking animation", "Direction fix/inanimate", "Direction fix/animated", "Fixed graphic", "Spin", "Step frame fix"];
    internal const int Standing = 0, Walking = 1, Inanimate = 2, Animated = 3, FixedGraphic = 4, Spinning = 5;
    public static readonly string[] SpeedNames = ["1: x8 slower", "2: x4 slower", "3: x2 slower", "4: Normal", "5: x2 faster", "6: x4 faster"];
    public static readonly string[] DirectionNames = ["Up", "Right", "Down", "Left"];
    internal const int Up = 0, Right = 1, Down = 2, Left = 3;
    public static readonly string[] PatternNames = ["Left", "Middle", "Right"];

    public string TriggerName => Words.Named(TriggerNames, Trigger);
    public string LayerName => Words.Named(LayerNames, Layer);

    public string GraphicText() => !UsesTile ? $"{CharSet} {CharIndex + 1}" : CharIndex > 0 ? $"Tile {CharIndex}" : Words.None;

    public EventPage Clone() => new EventPage(_raw.Copy()).Like(this);

    internal void PutBack(EventPage state)
    {
        _raw = state._raw.Copy();
        Like(state);
    }

    private EventPage Like(EventPage other)
    {
        (Number, Condition, CharSet, CharIndex, Direction, Pattern) = (other.Number, other.Condition, other.CharSet, other.CharIndex, other.Direction, other.Pattern);
        (Translucent, MoveType, MoveFrequency, Trigger, Layer) = (other.Translucent, other.MoveType, other.MoveFrequency, other.Trigger, other.Layer);
        (NoOverlap, AnimationType, MoveSpeed, Commands) = (other.NoOverlap, other.AnimationType, other.MoveSpeed, [.. other.Commands]);
        return this;
    }

    internal EventPage Needing(Test test)
    {
        var page = Clone();
        page.Condition = Condition.With(test);
        return page;
    }

    public const int Still = 0, Wandering = 1, Approaching = 4, Fleeing = 5, CustomRoute = 6;
    private static readonly int[] Fields = [2, 0x15, 0x16, 0x17, 0x18, 0x19, 0x1F, 0x20, 0x21, 0x22, 0x23, 0x24, 0x25, RouteField, 0x33, 0x34];

    public bool Same(EventPage other) => ReferenceEquals(this, other) || Contents().AsSpan().SequenceEqual(other.Contents());

    internal byte[] Contents()
    {
        using var ms = new MemoryStream();
        void Number(int value) => Ber.Write(ms, value);
        void Bytes(ReadOnlySpan<byte> bytes)
        {
            Number(bytes.Length);
            ms.Write(bytes);
        }
        var c = Condition;
        Number(c.Flags);
        foreach (var (bit, value) in (ReadOnlySpan<(int, int)>)
                 [(PageCondition.UsesSwitchA, c.SwitchA), (PageCondition.UsesSwitchB, c.SwitchB), (PageCondition.UsesVariable, c.Variable), (PageCondition.UsesVariable, c.Value),
                  (PageCondition.UsesVariable, c.Operator), (PageCondition.UsesItem, c.Item), (PageCondition.UsesActor, c.Actor), (PageCondition.UsesTimer, c.Timer),
                  (PageCondition.UsesTimer2, c.Timer2)])
            if ((c.Flags & bit) != 0) Number(value);
        Bytes(Encoding.UTF8.GetBytes(CharSet));
        foreach (int value in (ReadOnlySpan<int>)
                 [CharIndex, Direction, Pattern, Translucent ? 1 : 0, MoveType, MoveFrequency, Trigger, Layer, NoOverlap ? 1 : 0, AnimationType, MoveSpeed])
            Number(value);
        if (MoveType == CustomRoute) ms.Write(RouteContents());
        Bytes(EventCommand.WriteList(EventCommand.Body(Commands)));
        ms.Write(LcfIO.StructBytes(Rest));
        return ms.ToArray();
    }

    internal byte[] RouteContents()
    {
        var route = MoveRoute.Read(_raw.Get(RouteField), Encoding.Latin1);
        byte[] steps = MoveRoute.StepBytes(route.Steps, Encoding.Latin1);
        return [.. Ber.Bytes((route.Repeats ? 1 : 0) | (route.Skips ? 2 : 0)), .. Ber.Bytes(steps.Length), .. steps];
    }

    internal ChunkList Rest => Raw.Except(Fields);

    internal void TakeRoute(EventPage from)
    {
        Raw.Drop(RouteField);
        if (from._raw.Get(RouteField) is { } route) Raw.Set(RouteField, route);
    }

    internal void TakeRest(EventPage from) => Raw.Replace(Fields, from.Raw);
}
