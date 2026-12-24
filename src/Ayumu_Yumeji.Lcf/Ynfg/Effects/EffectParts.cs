namespace Ayumu_Yumeji.Lcf;

public sealed record EffectParts(Test Equipped, int Branch, CommandPart Equipping, CommandPart? Unequipping)
{
    public static EffectParts? Of(EventCommand[] list)
    {
        for (int i = 0; i < list.Length; i++)
        {
            if (Test.Of(list[i]) is not { } test || test.OnSwitch + test.OffSwitch == 0 && test.Exactly == null) continue;
            var (then, otherwise) = CommandPart.Of(list, i);
            var equipped = test.OffSwitch > 0 ? Test.On(test.OffSwitch) : test;
            var (on, off) = test.OffSwitch > 0 ? ((CommandPart?)then, otherwise) : (otherwise, then);
            if (on is not { } starts) continue;
            foreach (var c in starts.In(list))
                if (Sets(c, equipped, on: true)) return new EffectParts(equipped, i, starts, off);
        }
        return null;
    }

    internal EffectParts? While(EventCommand[] list, Test other)
    {
        for (int i = Equipping.From; i < Equipping.To; i++)
            if (Test.Of(list[i]) == other)
                for (int line = i + 1, end = CommandPart.Of(list, i).Then.To; line < end; line++)
                    if (Sets(list[line], Equipped, on: true) && CommandPart.Around(list, line) is { } both) return this with { Equipping = both };
        return null;
    }

    internal static bool Sets(EventCommand c, Test equipped, bool on) =>
        equipped.Exactly is var (variable, value) ? c.SetsVariableToNumber && c.Arg(1) == variable && c.Arg(5) == value == on : Switches(c, equipped.OnSwitch, on);

    internal static bool Switches(EventCommand c, int id, bool on) =>
        c.Code == Cmd.Switch && c.Arg(3) == (on ? 0 : 1) && c.Arg(0) switch { 0 => c.Arg(1) == id, 1 => id >= c.Arg(1) && id <= c.Arg(2), _ => false };
}
