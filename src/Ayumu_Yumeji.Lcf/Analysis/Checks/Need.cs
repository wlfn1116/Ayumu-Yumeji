using System.Numerics;

namespace Ayumu_Yumeji.Lcf;

public enum NeedKind : byte { Switch, Variable, Item, Actor, Other, Expression }

public readonly record struct Need(NeedKind Kind, int Id, byte Op = 0, int Value = 0, ManiacExpression.Condition? Part = null)
{
    internal const byte InInventory = 1;

    public bool Checkable => Kind switch { NeedKind.Other => false, NeedKind.Expression => Part!.Checkable, _ => true };

    public Need Not() => Kind switch
    {
        NeedKind.Variable => this with { Op = (byte)Opposite(Op) },
        NeedKind.Expression => this with { Part = Part!.Not() },
        NeedKind.Other => this,
        _ => this with { Value = Value == 0 ? 1 : 0 },
    };

    public static int Opposite(int op) => op switch { 0 => 5, 1 => 4, 2 => 3, 3 => 2, 4 => 1, _ => 0 };

    public bool? Status(IPageState state) => Kind switch
    {
        NeedKind.Switch => state.Switch(Id) == (Value != 0),
        NeedKind.Variable => Compare(state.Variable(Id), Op, Value),
        NeedKind.Item => Has(state) == (Value != 0),
        NeedKind.Actor => state.InParty(Id) == (Value != 0),
        NeedKind.Expression => Part!.Holds(state),
        _ => null,
    };

    private bool Has(IPageState state) => Op == InInventory ? state.Carries(Id) : state.Held(Id);

    private string Possessed => Op == InInventory ? "in the inventory" : "held";

    public IEnumerable<(NeedKind Kind, int Id)> Reads() => Kind switch
    {
        NeedKind.Expression => Part!.Reads(),
        NeedKind.Other => [],
        _ => [(Kind, Id)],
    };

    internal static bool Compare(long value, byte op, long to) => op switch
    {
        0 => value == to,
        2 => value <= to,
        3 => value > to,
        4 => value < to,
        5 => value != to,
        _ => value >= to,
    };

    public static Need[] Of(EventCommand branch) => branch.Arg(0) switch
    {
        0 => [new Need(NeedKind.Switch, branch.Arg(1), 0, branch.Arg(2) == 0 ? 1 : 0)],
        1 when branch.Arg(2) == 0 => [new Need(NeedKind.Variable, branch.Arg(1), (byte)Math.Clamp(branch.Arg(4), 0, 5), branch.Arg(3))],
        1 when branch.Arg(2) == 2 => [Expressed(ManiacExpression.Condition.Compare(branch.Arg(1), false, branch.Arg(4), 2, branch.Arg(3)))],
        4 or 6 when branch.Arg(3) != 0 => [new Need(NeedKind.Other, PickedByVariable, 0, branch.Arg(1))],
        5 when branch.Arg(4) != 0 => [new Need(NeedKind.Other, PickedByVariable, 0, branch.Arg(1))],
        4 => [new Need(NeedKind.Item, branch.Arg(1), 0, branch.Arg(2) == 0 ? 1 : 0)],
        5 when branch.Arg(2) == 0 => [new Need(NeedKind.Actor, branch.Arg(1), 0, 1)],
        5 => [new Need(NeedKind.Other, 5, (byte)Math.Clamp(branch.Arg(2), 0, 255), branch.Arg(1))],
        6 when branch.Arg(4) == 1 => [Unknown],
        6 when branch.Arg(1) == MapEvent.Player => [],
        8 => [],
        13 => [Expressed(ManiacExpression.Condition.Switch(branch.Arg(1), branch.Arg(2) == 0))],
        14 => [Expressed(ManiacExpression.Condition.Compare(branch.Arg(1), true, branch.Arg(4), branch.Arg(2), branch.Arg(3)))],
        16 when branch.Args.Length >= 6 && ManiacExpression.Condition.Split(branch.Args.AsSpan(6)) is { Length: > 0 } parts => [.. parts.Select(Expressed)],
        int kind => [new Need(NeedKind.Other, kind, 0, branch.Arg(1))],
    };

    private const int PickedByVariable = 4, ChangedVariable = 13, ChangedSwitch = 14;

    internal static Need Unknown => new(NeedKind.Other, 0);

    internal static Need Changed(bool isSwitch, int id) => new(NeedKind.Other, isSwitch ? ChangedSwitch : ChangedVariable, 0, id);

    private static Need Expressed(ManiacExpression.Condition part) => part.Classic ?? new Need(NeedKind.Expression, 0, 0, 0, part);

    public bool Implies(Need other)
    {
        if (Kind != other.Kind || Id != other.Id) return false;
        if (Kind == NeedKind.Item) return Value == other.Value && (Op == other.Op || (Op == InInventory) == (Value != 0));
        if (Kind != NeedKind.Variable) return Kind != NeedKind.Expression && (Op, Value) == (other.Op, other.Value);
        if (Op == 5) return (Op, Value) == (other.Op, other.Value);
        var (least, most) = Span(Op, Value);
        if (other.Op == 5) return other.Value < least || other.Value > most;
        var (from, to) = Span(other.Op, other.Value);
        return from <= least && most <= to;
    }

    internal static bool Implied(ReadOnlySpan<Need> needs, Need part)
    {
        foreach (var need in needs)
            if (need.Implies(part)) return true;
        return false;
    }

    internal static bool Granted(ReadOnlySpan<Need> needs, Need part) => needs.Contains(part) || Implied(needs, part);

    internal static bool Granted(ReadOnlySpan<Need> needs, Need[] parts)
    {
        foreach (var part in parts)
            if (!Granted(needs, part)) return false;
        return true;
    }

    internal static bool Denied(ReadOnlySpan<Need> needs, Need[] parts)
    {
        foreach (var part in parts)
            if (part.Checkable && Implied(needs, part.Not())) return true;
        return false;
    }

    private static (long Least, long Most) Span(byte op, long value) => op switch
    {
        0 => (value, value),
        2 => (long.MinValue, value),
        3 => (value + 1, long.MaxValue),
        4 => (long.MinValue, value - 1),
        _ => (value, long.MaxValue),
    };

    internal static string Named(Translation? translation, DbSection section, int id, string name) =>
        $"{section.Struct.ToLowerInvariant()} {Words.Numbered(id, translation?.RecordName(section, name) ?? name)}";

    internal static string Phrase(byte op, int value) => op switch
    {
        0 => $"at {value}",
        2 => $"at {value} or below",
        3 => $"above {value}",
        4 => $"below {value}",
        5 => $"other than {value}",
        _ => $"at {value} or above",
    };

    public string Is(Database db, Translation? translation, IPageState state) => Kind switch
    {
        NeedKind.Switch => $"{Named(translation, DbSections.Switches, Id, db.SwitchName(Id))} is {(state.Switch(Id) ? "on" : "off")}",
        NeedKind.Variable => $"{Named(translation, DbSections.Variables, Id, db.VariableName(Id))} is {state.Variable(Id)}",
        NeedKind.Item => $"{Named(translation, DbSections.Items, Id, db.ItemName(Id))} {(Has(state) ? "is" : "isn't")} {Possessed}",
        NeedKind.Actor => $"{Named(translation, DbSections.Actors, Id, db.ActorName(Id))} {(state.InParty(Id) ? "is in the party" : "isn't in the party")}",
        NeedKind.Expression => Part!.Now(db, translation, state) ?? $"{Part.Text(db, translation)} is {(Part.Holds(state) == true ? "true" : "false")}",
        _ => Text(db, translation),
    };

    public string Text(Database db, Translation? translation) => Kind switch
    {
        NeedKind.Switch => $"{Named(translation, DbSections.Switches, Id, db.SwitchName(Id))} {(Value != 0 ? "on" : "off")}",
        NeedKind.Variable => $"{Named(translation, DbSections.Variables, Id, db.VariableName(Id))} {Phrase(Op, Value)}",
        NeedKind.Item => $"{Named(translation, DbSections.Items, Id, db.ItemName(Id))} {(Value != 0 ? "" : "not ")}{Possessed}",
        NeedKind.Actor => $"{Named(translation, DbSections.Actors, Id, db.ActorName(Id))} {(Value != 0 ? "in the party" : "not in the party")}",
        NeedKind.Expression => Part!.Text(db, translation),
        _ => Id switch
        {
            -1 or 2 => "the timer",
            -2 or 10 => "timer 2",
            3 => "money",
            1 => $"{Named(translation, DbSections.Variables, Value, db.VariableName(Value))} against another variable",
            PickedByVariable or ChangedVariable => Named(translation, DbSections.Variables, Value, db.VariableName(Value)),
            ChangedSwitch => Named(translation, DbSections.Switches, Value, db.SwitchName(Value)),
            5 => $"{Named(translation, DbSections.Actors, Value, db.ActorName(Value))}'s " + Op switch { 1 => "name", 2 => "level", 3 => "HP", 4 => "skills", 5 => "equipment", _ => "states" },
            6 => $"which way {(Value == MapEvent.This ? "this event" : CommandText.EventName(Value))} faces",
            7 => "a vehicle",
            9 => "the BGM",
            12 => "a system check",
            15 => "a string",
            _ => "another condition",
        },
    };

    private const int Near = 5;

    private static Need? SetBy(EventCommand c) =>
        c.Code == Cmd.Switch && c.Arg(0) == 0 && !c.Toggles ? new Need(NeedKind.Switch, c.Arg(1), 0, c.TurnsOff ? 0 : 1)
        : c.SetsVariableToNumber ? new Need(NeedKind.Variable, c.Arg(1), 0, c.Arg(5)) : null;

    internal static Need[] SetBeside(EventCommand[] list, int line)
    {
        var set = new HashSet<Need>();
        foreach (int way in (ReadOnlySpan<int>)[-1, 1])
            for (int i = line + way; Math.Abs(i - line) <= Near && i >= 0 && i < list.Length && list[i].Indent == list[line].Indent; i += way)
                if (SetBy(list[i]) is { } need) set.Add(need);
        return [.. set];
    }

    public static Need[] Of(PageCondition c, bool is2003)
    {
        int uses = c.Flags & (is2003 ? PageCondition.All : PageCondition.All & ~PageCondition.UsesTimer2), count = 0;
        if (uses == 0) return [];
        var needs = new Need[BitOperations.PopCount((uint)uses)];
        if ((uses & PageCondition.UsesSwitchA) != 0) needs[count++] = new Need(NeedKind.Switch, c.SwitchA, 0, 1);
        if ((uses & PageCondition.UsesSwitchB) != 0) needs[count++] = new Need(NeedKind.Switch, c.SwitchB, 0, 1);
        if ((uses & PageCondition.UsesVariable) != 0)
            needs[count++] = new Need(NeedKind.Variable, c.Variable, (byte)(is2003 && c.Operator is >= 0 and <= 5 ? c.Operator : 1), c.Value);
        if ((uses & PageCondition.UsesItem) != 0) needs[count++] = new Need(NeedKind.Item, c.Item, 0, 1);
        if ((uses & PageCondition.UsesActor) != 0) needs[count++] = new Need(NeedKind.Actor, c.Actor, 0, 1);
        if ((uses & PageCondition.UsesTimer) != 0) needs[count++] = new Need(NeedKind.Other, -1);
        if ((uses & PageCondition.UsesTimer2) != 0) needs[count++] = new Need(NeedKind.Other, -2);
        return needs;
    }
}
