namespace Ayumu_Yumeji.Lcf;

public sealed partial class GameIndex
{
    private sealed partial class Part
    {
        internal readonly record struct Draw(CommandPlace At, int Variable, int Low, int High, byte Op, int Value);

        private PageCondition _condition = PageCondition.None;
        private Need[]? _pageNeeds;
        private List<(int Indent, Need[] Needs, bool Unless, Draw? Draw)> _branches = [];
        private int _version;
        private IReadOnlyList<EventPage>? _pages;
        private int _page;
        private (Need[]? Needs, int[] Leads)[]? _eventPages;
        private Guard _outer = Guard.None;
        private readonly Dictionary<(int Version, int Target, Odds Extra), int> _guardIds = [];

        private void Page(IReadOnlyList<EventPage>? pages, int page)
        {
            (_pages, _page, _condition, _pageNeeds) = (pages, page, pages?[page].Condition ?? PageCondition.None, null);
            _guardIds.Clear();
            _version++;
        }

        private void Nest(EventCommand c)
        {
            while (_branches.Count > 0)
            {
                var (indent, needs, _, draw) = _branches[^1];
                if (c.Indent > indent) break;
                _version++;
                if (c.Indent == indent && c.Code == Cmd.Else)
                {
                    _branches[^1] = (indent, needs.Length > 1 ? needs : [.. needs.Select(need => need.Not())], needs.Length > 1,
                                     draw is { } d ? d with { Op = (byte)Need.Opposite(d.Op) } : null);
                    return;
                }
                _branches.RemoveAt(_branches.Count - 1);
                if (c.Indent == indent && c.Code == Cmd.EndBranch) return;
            }
            if (c.Code != Cmd.Branch) return;
            var drawn = c.Arg(0) == 1 && c.Arg(2) == 0 && Drawn(c.Arg(1)) is { } roll
                ? roll with { Op = (byte)Math.Clamp(c.Arg(4), 0, 5), Value = c.Arg(3) } : (Draw?)null;
            _branches.Add((c.Indent, Need.Of(c), false, drawn));
            _version++;
        }

        private int GuardId(int target, Odds extra = default)
        {
            bool later = _pages != null && _page < _pages.Count - 1;
            if (!_outer.Any && !_outer.Odds.Chance && !extra.Chance && !_condition.Any && _branches.Count == 0 && !later) return 0;
            if (_guardIds.TryGetValue((_version, target, extra), out int id)) return id;
            var odds = _outer.Odds.And(extra);
            HashSet<(CommandPlace, int)>? chanced = null;
            if (_branches.Exists(static b => b.Draw != null))
                foreach (var roll in _branches.Select(b => b.Draw).OfType<Draw>().GroupBy(d => (d.At, d.Variable)))
                    if (Hits(roll) is > 0 and long hits)
                    {
                        (chanced ??= []).Add(roll.Key);
                        odds = odds.And(Odds.Reduced(hits, (long)roll.First().High - roll.First().Low + 1));
                    }
            var needs = new List<Need>(_outer.Needs);
            foreach (var need in _pageNeeds ??= Need.Of(_condition, is2003))
                if (!needs.Contains(need)) needs.Add(need);
            var unless = new List<Need[]>(_outer.Unless);
            foreach (var (_, branch, negated, draw) in _branches)
                if (draw is { } drawn && chanced != null && chanced.Contains((drawn.At, drawn.Variable))) continue;
                else if (negated)
                {
                    if (!unless.Exists(known => known.AsSpan().SequenceEqual(branch))) unless.Add(branch);
                }
                else
                    foreach (var need in branch)
                        if (!needs.Contains(need)) needs.Add(need);
            if (later)
            {
                var pages = _eventPages ??= EventPages(_pages!);
                for (int i = _page + 1; i < pages.Length; i++)
                    if (pages[i].Needs is { Length: > 0 } shows && (target == 0 || Array.IndexOf(pages[i].Leads, target) < 0)) unless.Add(shows);
            }
            id = Guards.Id(new Guard([.. needs], [.. unless], odds));
            _guardIds[(_version, target, extra)] = id;
            return id;
        }

        private (Need[]? Needs, int[] Leads)[] EventPages(IReadOnlyList<EventPage> pages)
        {
            var found = new (Need[]?, int[])[pages.Count];
            var leads = new List<int>();
            for (int i = 0; i < found.Length; i++)
            {
                leads.Clear();
                foreach (var c in pages[i].Commands)
                    if (c.PartyTarget is { } to) leads.Add(to.Map);
                    else if (c.Code == Cmd.CallEvent && c.Arg(0) == 0) leads.Add(-c.Arg(1));
                var needs = Need.Of(pages[i].Condition, is2003);
                found[i] = (Array.TrueForAll(needs, need => need.Checkable) ? needs : null, [.. leads]);
            }
            return found;
        }

        private Draw? Drawn(int variable) =>
            Held(variable).Maps is { Anything: false, Runs: [var (low, high)] } values && _rolls.TryGetValue(values, out var at)
                ? new Draw(at, variable, low, high, 0, 0)
                : null;

        private Odds Picks(int variable) =>
            Drawn(variable) is { } draw && draw.High > draw.Low && !_branches.Exists(b => b.Draw is { } other && other.At == draw.At && other.Variable == variable)
                ? new Odds(1, (long)draw.High - draw.Low + 1)
                : default;

        internal static long Hits(IEnumerable<Draw> roll)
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
            return Math.Max(0, to - from + 1 - skipped.Count(value => value >= from && value <= to));
        }
    }
}
