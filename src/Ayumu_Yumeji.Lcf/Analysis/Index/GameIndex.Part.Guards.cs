using System.Runtime.InteropServices;

namespace Ayumu_Yumeji.Lcf;

public sealed partial class GameIndex
{
    private sealed partial class Part
    {
        internal sealed record Draw(CommandPlace At, int Variable, int Low, int High, byte Op = 1, long Value = int.MinValue)
        {
            public bool Again { get; init; }

            public Draw Whole => this with { Op = 1, Value = int.MinValue };

            public bool SameRoll(Draw other) => At == other.At && Variable == other.Variable;
        }

        private sealed record Chance(Draw Roll, Odds? Alone);

        private readonly record struct Picked(Own? By, Odds Odds);

        private sealed record Frame(Ways Ways, Guard Outer, List<Draw> Asked)
        {
            public Scene Scene => Ways.Scene;

            public Guard Under(int line, Picked picked = default) =>
                Reached(Ways.To(line, picked.By), picked.Odds.Chance ? new Guard(Outer.Needs, Outer.Unless, Outer.Odds.And(picked.Odds)) : Outer, Asked);

            public List<Draw> AskedAt(int line, Own? picks = null) =>
                Ways.To(line, picks) is { Rolls.Count: > 0 } terms ? [.. Asked, .. terms.Rolls.Select(roll => roll with { Again = true })] : Asked;
        }

        private Frame? _frame;
        private CommandPlace _place;
        private readonly Stack<List<Paths.Spot>> _spots = [];

        private Frame Current => _frame ??= Page?.Frame ?? Start(new CommandList(_list, _place, _event), _along, []);

        private Frame Start(CommandList list, bool along, Need[] needs, Need[]? known = null) =>
            new(new Ways(SceneOf(list, new Surroundings(along, _map != null, _map == null, _map?.Id, list.Event, Erases: !along && _map != null)), known ?? needs, null), new Guard(needs, []), []);

        private int GuardId(int line, int map, Picked picked = default) => Guards.Id(Page?.Unrun ?? Page?.Shown(Current.Under(line, picked), map) ?? Current.Under(line, picked));

        private bool Skips(int line) => Page?.Unrun == Guard.Hidden || Current.Under(line).Never;

        private static List<Draw> About(Draw about, List<Draw> rolls) => rolls.FindAll(about.SameRoll);

        private static Odds? ChanceOf(List<Draw> about) => Hits(about) is > 0 and var hits ? Odds.Reduced(hits, Hits(about.Select(roll => roll.Again ? roll : roll.Whole))) : null;

        private static Guard Reached(Terms? terms, Guard given, List<Draw> asked)
        {
            if (terms == null) return Guard.Missed;
            if (terms is { Needs.Count: 0, Unless.Count: 0, Rolls.Count: 0 }) return given;
            var odds = given.Odds;
            foreach (var (roll, alone) in terms.Chances)
            {
                var before = About(roll, asked);
                if ((before.Count == 0 ? alone : ChanceOf([.. before, .. About(roll, terms.Rolls)])) is not { } chance) return Guard.Missed;
                odds = odds.And(chance);
            }
            if (terms is { Needs.Count: 0, Unless.Count: 0 }) return new Guard(given.Needs, given.Unless, odds);
            var needs = new List<Need>(given.Needs.Length + terms.Needs.Count);
            needs.AddRange(given.Needs);
            foreach (var (need, _) in terms.Needs)
                if (!needs.Contains(need)) needs.Add(need);
            if (Shorter([.. given.Unless, .. terms.Unless], needs) is not { } unless) return Guard.Missed;
            foreach (var (need, around) in terms.Needs)
                if (!around && !given.Needs.Contains(need)) Drop(needs, need);
            return new Guard([.. needs], [.. unless], odds);
        }

        private static void Drop(List<Need> needs, Need implied)
        {
            foreach (var other in needs)
                if (other != implied && other.Implies(implied))
                {
                    needs.Remove(implied);
                    return;
                }
        }

        private static List<Need[]>? Shorter(List<Need[]> pages, List<Need> needs)
        {
            for (bool more = true; more; )
            {
                more = false;
                var kept = new List<Need[]>(pages.Count);
                foreach (var page in pages)
                {
                    if (Need.Denied(CollectionsMarshal.AsSpan(needs), page)) continue;
                    Need[] left = Least(page, needs);
                    if (left.Length == 0) return null;
                    if (left is [{ Checkable: true } only])
                    {
                        needs.Add(only.Not());
                        more = true;
                    }
                    else Join(kept, left);
                }
                pages = kept;
                for (int i = 0; i < pages.Count; i++)
                    for (int j = 0; j < pages.Count; j++)
                        if (Without(pages[i], pages[j]) is { } shorter) (pages[i], more) = (shorter, true);
            }
            return pages;
        }

        private static void Join(List<Need[]> pages, Need[] page)
        {
            foreach (var known in pages)
                if (Need.Granted(page, known)) return;
            for (int i = pages.Count - 1; i >= 0; i--)
                if (Need.Granted(pages[i], page)) pages.RemoveAt(i);
            pages.Add(page);
        }

        private static Need[] Least(Need[] page, List<Need> needs)
        {
            var left = new List<Need>(page.Length);
            foreach (var part in page)
            {
                if (part.Checkable && Need.Implied(CollectionsMarshal.AsSpan(needs), part) || Need.Granted(CollectionsMarshal.AsSpan(left), part)) continue;
                if (left.Count > 0) left.RemoveAll(part.Implies);
                left.Add(part);
            }
            return [.. left];
        }

        private static Need[]? Without(Need[] page, Need[] other)
        {
            foreach (var need in other)
                if (need.Checkable && page.Contains(need.Not())) return Without(page, other, need);
            return null;
        }

        private static Need[]? Without(Need[] page, Need[] other, Need need)
        {
            Need[] left = Array.FindAll(page, part => part != need.Not());
            return Array.TrueForAll(other, part => part == need || left.Contains(part)) ? left : null;
        }

        private static Draw? Drawn(Numbers? values, int variable) =>
            values is Numbers.Rolled { Anything: false, Runs: [var (low, high)] } rolled ? new Draw(rolled.At, rolled.Variable > 0 ? rolled.Variable : variable, low, high) : null;

        internal static long Hits(IEnumerable<Draw> roll)
        {
            var (from, to, skipped) = Fitting(roll);
            return Math.Max(0, to - from + 1 - skipped.Count);
        }

        private static Numbers Fit(IEnumerable<Draw> roll)
        {
            var (from, to, skipped) = Fitting(roll);
            var fit = new Numbers();
            foreach (long skip in skipped.Order().Append(to + 1))
            {
                if (from < skip) fit.Add((int)from, (int)(skip - 1));
                from = skip + 1;
            }
            return fit;
        }

        private static (long From, long To, HashSet<long> Skipped) Fitting(IEnumerable<Draw> roll)
        {
            long from = long.MinValue, to = long.MaxValue;
            var skipped = new HashSet<long>();
            foreach (var draw in roll)
            {
                (from, to) = (Math.Max(from, draw.Low), Math.Min(to, draw.High));
                switch (draw.Op)
                {
                    case 0: (from, to) = (Math.Max(from, draw.Value), Math.Min(to, draw.Value)); break;
                    case 1: from = Math.Max(from, draw.Value); break;
                    case 2: to = Math.Min(to, draw.Value); break;
                    case 3: from = Math.Max(from, draw.Value + 1L); break;
                    case 4: to = Math.Min(to, draw.Value - 1L); break;
                    default: skipped.Add(draw.Value); break;
                }
            }
            skipped.RemoveWhere(value => value < from || value > to);
            return (from, to, skipped);
        }
    }
}
