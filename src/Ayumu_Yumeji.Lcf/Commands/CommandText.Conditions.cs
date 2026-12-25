using static Ayumu_Yumeji.Lcf.Words;

namespace Ayumu_Yumeji.Lcf;

public sealed partial class CommandText
{
    public string Condition(Test test) => Condition(new EventCommand(Cmd.Branch, 0, [], test.Args(otherwise: false)), "");

    private string Condition(EventCommand c, string s)
    {
        int A(int i) => c.Arg(i);
        switch (A(0))
        {
            case 0: return $"Switch {Switch(A(1))} is {(A(2) == 0 ? "ON" : "OFF")}";
            case 1: return $"Variable {Variable(A(1))} {Named(Compares, A(4))} {Valued(A(2), A(3))}";
            case 2 or 10: return $"{(A(0) == 10 ? "Timer 2" : db.Is2003 ? "Timer 1" : "Timer")} {Minutes(A(1))} {(A(2) == 0 ? "or more" : "or less")}";
            case 3: return $"Money {A(1)} {(A(2) == 0 ? "or more" : "or less")}";
            case 4: return $"Item {Picked(A(3), A(1), Item)} is {(A(2) == 0 ? "in inventory" : "not in inventory")}";
            case 5:
            {
                string who = "Actor " + Picked(A(4), A(1), Actor);
                return A(2) switch
                {
                    0 => $"{who} is in the party",
                    1 => $"{who}'s name is {s}",
                    2 => $"{who}'s level is {A(3)} or more",
                    3 => $"{who}'s HP is {A(3)} or more",
                    4 => $"{who}'s skill {Skill(A(3))} learned",
                    5 => $"{who}'s item {Item(A(3))} equipped",
                    6 => $"{who}'s state {Record(DbSections.States, A(3))} inflicted",
                    _ => $"{who}, {A(2)}, {A(3)}",
                };
            }
            case 6: return A(4) == 1 ? $"{Picked(A(3), A(1), EventName)} exists" : $"{Picked(A(3), A(1), EventName)} is facing {Named(EventPage.DirectionNames, A(2))}";
            case 7: return $"{Named(Vehicles, A(1))} is driven";
            case 8: return "Event was triggered by decision key";
            case 9: return "Current BGM has completed a loop";
            case 11: return Named(Others, A(1));
            case 12: return Named(SystemChecks, A(1));
            case 13: return $"Switch ID {Variable(A(1))} is {(A(2) == 0 ? "ON" : "OFF")}";
            case 14: return $"Variable ID {Variable(A(1))} {Named(Compares, A(4))} {Valued(A(2), A(3))}";
            case 15: return $"{StringSide((A(1) & 15) + 1, A(2), "")} {Named(StringChecks, A(4) & 15)} {StringSide(A(1) >> 4 & 15, A(3), s)}{((A(4) >> 8 & 1) != 0 ? ", Ignore case" : "")}";
            case 16: return Expression(c.Args, 6, c.Args.Length - 6);
            default: return string.Join(", ", c.Args.Take(5));
        }
    }

    private string BattleCondition(EventCommand c)
    {
        int A(int i) => c.Arg(i);
        return A(0) switch
        {
            0 => $"Switch {Switch(A(1))} is {(A(2) == 0 ? "ON" : "OFF")}",
            1 => $"Variable {Variable(A(1))} {Named(Compares, A(4))} {Operand(A(2), A(3))}",
            2 => $"Actor {Actor(A(1))} can move",
            3 => $"Enemy {A(1) + 1} can move",
            4 => $"Enemy {A(1) + 1} is the target",
            5 => $"Actor {Actor(A(1))} has {BattleCommand(A(2))} selected",
            _ => string.Join(", ", c.Args.Take(5)),
        };
    }

    public string PageCondition(PageCondition c)
    {
        var parts = new List<string>();
        if ((c.Flags & Lcf.PageCondition.UsesSwitchA) != 0) parts.Add($"Switch {Switch(c.SwitchA)} is ON");
        if ((c.Flags & Lcf.PageCondition.UsesSwitchB) != 0) parts.Add($"Switch {Switch(c.SwitchB)} is ON");
        if ((c.Flags & Lcf.PageCondition.UsesVariable) != 0)
            parts.Add(db.Is2003 ? $"Variable {Variable(c.Variable)} {Named(Compares, c.Operator)} {c.Value}" : $"Variable {Variable(c.Variable)} is {c.Value} or above");
        if ((c.Flags & Lcf.PageCondition.UsesItem) != 0) parts.Add($"Item {Item(c.Item)} exists");
        if ((c.Flags & Lcf.PageCondition.UsesActor) != 0) parts.Add($"Actor {Actor(c.Actor)} exists");
        if ((c.Flags & Lcf.PageCondition.UsesTimer) != 0) parts.Add($"{(db.Is2003 ? "Timer 1" : "Timer")} {Minutes(c.Timer)} or less");
        if ((c.Flags & Lcf.PageCondition.UsesTimer2) != 0) parts.Add($"Timer 2 {Minutes(c.Timer2)} or less");
        return parts.Count == 0 ? "None" : string.Join(", ", parts);
    }

    private static readonly StructDef TroopConditions = LcfSchema.Struct("TroopPageCondition");
    private static readonly FieldDef TroopFlags = TroopConditions.Field("flags")!, OfTroopPage = LcfSchema.Struct("TroopPage").Field("condition")!;

    public string TroopCondition(ChunkList page)
    {
        var c = LcfIO.ReadStruct(page.Get(OfTroopPage.Id));
        int Int(string key) => LcfValue.Int(c, TroopConditions.Field(key)!, db.Is2003);
        string Health(string key) => $"HP {Int(key + "_min")}% ~ {Int(key + "_max")}%";
        string Turns(string key) => $"{Int(key + "_a")}x+{Int(key + "_b")}";
        byte[] flags = c.Get(TroopFlags.Id)?.ToArray() ?? [];
        var parts = LcfSchema.Flags(TroopFlags.Of).Select((_, at) => at).Where(at => at / 8 < flags.Length && (flags[at / 8] >> at % 8 & 1) != 0).Select(at => at switch
        {
            0 => $"Switch {Switch(Int("switch_a_id"))} is ON",
            1 => $"Switch {Switch(Int("switch_b_id"))} is ON",
            2 => $"Variable {Variable(Int("variable_id"))} is {Int("variable_value")} or above",
            3 => $"Turn No. {Turns("turn")}",
            4 => $"Party {Health("fatigue")}",
            5 => $"Enemy {Int("enemy_id") + 1} {Health("enemy_hp")}",
            6 => $"Actor {Actor(Int("actor_id"))} {Health("actor_hp")}",
            7 => $"Enemy {Int("turn_enemy_id") + 1} turn count {Turns("turn_enemy")}",
            8 => $"Actor {Actor(Int("turn_actor_id"))} turn count {Turns("turn_actor")}",
            _ => $"Actor {Actor(Int("command_actor_id"))} uses {BattleCommand(Int("command_id"))}",
        }).ToList();
        return parts.Count == 0 ? "None" : string.Join(", ", parts);
    }
}
