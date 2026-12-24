using System.Text;

namespace Ayumu_Yumeji.Lcf;

internal sealed record SoundPick(int Variable, SoundSet Set, CommandPart[] Steps)
{
    public static SoundPick? In(EventCommand[] list, CommandPart part, Predicate<CommandPart> runs, Encoding encoding)
    {
        CommandPart[] steps = [.. part.Steps(list)];
        foreach (int variable in steps.Select(step => Test.Of(list[step.From])?.Variable ?? 0).Where(id => id > 0).Distinct())
        {
            var picks = Array.ConvertAll(steps, step => Cases(list, step, variable, encoding));
            int first = Array.FindIndex(picks, pick => pick != null);
            var cases = picks.SelectMany(pick => pick ?? []).ToList();
            if (cases.Count < 2 || cases.Index().Any(own => own.Item.Value != cases[0].Value + own.Index)) continue;
            bool Counting(CommandPart step) => Counts(step.In(list).ToArray(), variable);
            CommandPart[] counting = [.. steps[..first].Reverse().TakeWhile(Counting)];
            if (counting.Length == 0) counting = Array.FindAll(steps, Counting);
            if (OrderOf(Array.ConvertAll(counting, step => list[step.From]), cases.Count, cases[0].Value) is { } order)
                return new(variable, new(order, [.. cases.Select(own => own.Sound)]), [.. steps.Where((step, i) => picks[i] != null || counting.Contains(step))]);
        }
        return steps.Where(step => list[step.From].Code == Cmd.Branch).Select(step => CommandPart.Of(list, step.From))
                    .Select(inside => runs(inside.Then) ? In(list, inside.Then, runs, encoding) : inside.Otherwise is { } other && runs(other) ? In(list, other, runs, encoding) : null)
                    .FirstOrDefault(pick => pick != null);
    }

    private static List<(int Value, PlayedSound Sound)>? Cases(EventCommand[] list, CommandPart step, int variable, Encoding encoding)
    {
        if (Test.Of(list[step.From])?.Exactly is not var (tested, value) || tested != variable) return null;
        var (then, otherwise) = CommandPart.Of(list, step.From);
        if (PlayedSound.In([.. then.In(list).ToArray().Select(c => c.Moved(-then.Depth))], encoding) is not { } sound) return null;
        List<(int, PlayedSound)> cases = [(value, sound)];
        foreach (var inner in otherwise?.Steps(list) ?? [])
        {
            if (Cases(list, inner, variable, encoding) is not { } more) return null;
            cases.AddRange(more);
        }
        return cases;
    }

    private static bool Counts(EventCommand[] step, int variable) =>
        Array.TrueForAll(step, c => c.Code is Cmd.Else or Cmd.End or Cmd.EndBranch || c.Code == Cmd.Variable && c.Arg(0) == 0 && c.Arg(1) == variable || Test.Of(c)?.Variable == variable);

    private static SoundOrder? OrderOf(EventCommand[] changes, int count, int first)
    {
        if (Array.Find(changes, c => c.RandomNumbers > 0) is { } roll)
            return roll.Arg(3) == 0 && roll.RandomNumbers == count && Math.Min(roll.Arg(5), roll.Arg(6)) == first ? SoundOrder.Random
                : roll.Arg(3) == 1 && roll.RandomNumbers == count - 1 ? SoundOrder.NoRepeats : null;
        bool Next(EventCommand c) => c.Code == Cmd.Variable && c.Arg(3) == 1 && c.Arg(4) == 0 && c.Arg(5) == 1;
        return changes.Length > 1 && first is 0 or 1 && Array.Exists(changes, Next) ? SoundOrder.InOrder : null;
    }

    public static void Write(CommandWriter to, SoundSet set, int variable)
    {
        if (!set.Several)
        {
            set.Sounds[0].Write(to);
            return;
        }
        int count = set.Sounds.Length;
        if (set.Order == SoundOrder.Random) to.Set(variable, Operand.Random(1, count));
        else
        {
            if (set.Order == SoundOrder.NoRepeats) to.Raise(variable, Operand.Random(0, count - 2));
            to.Remainder(variable, count);
            to.Raise(variable, 1);
        }
        foreach (var (i, sound) in set.Sounds.Index()) to.If(Test.Is(variable, i + 1), () => sound.Write(to));
    }
}
