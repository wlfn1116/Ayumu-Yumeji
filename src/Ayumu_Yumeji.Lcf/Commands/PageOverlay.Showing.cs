namespace Ayumu_Yumeji.Lcf;

public sealed partial class PageOverlay
{
    private sealed class Showing
    {
        private readonly PageOverlay _from;
        private readonly Dictionary<Fact, int> _set;
        private readonly HashSet<Fact> _read = [];
        private readonly MapEvent _event;
        private readonly EventPage _page;
        private readonly PageCondition _wanted;
        private readonly List<EventPage> _later;
        private readonly bool _is2003;

        public Showing(PageOverlay from, MapEvent ev, EventPage page, bool is2003)
        {
            (_from, _event, _page, _wanted, _is2003) = (from, ev, page, page.Condition, is2003);
            _later = ev.Pages[(ev.Pages.IndexOf(page) + 1)..];
            foreach (var condition in Asked())
                foreach (var (_, kind, id) in PageRules.Reads(condition, is2003)) _read.Add(new Fact(kind, id));
            _set = from._set.Where(fact => !_read.Contains(fact.Key)).ToDictionary();
        }

        private PageOverlay Trial => new(_from.Under, _set);

        public (PageOverlay? Shown, EventPage? Instead, bool Always) Find()
        {
            foreach (var (bit, fact, hold, _) in Literals(_wanted))
                if (fact.Kind == NeedKind.Item || !Holds(_wanted with { Flags = bit })) _set[fact] = hold;
            var stuck = Stuck();
            ChooseVariables(stuck);
            TurnOff();

            var trial = Trial;
            var shown = new PageOverlay(_from.Under, _set.Where(fact => !_read.Contains(fact.Key) || trial.Otherwise(fact.Key) != fact.Value).ToDictionary());
            var active = PageRules.Active(_event, shown, _is2003);
            return active == _page ? (shown, null, false) : (null, active, active != null && stuck.Contains(active) && AlwaysHolds(active.Condition));
        }

        private IEnumerable<PageCondition> Asked() => _later.Select(other => other.Condition).Append(_wanted);

        private bool Holds(PageCondition condition) => PageRules.Holds(condition, Trial, _is2003);

        private T With<T>(Fact fact, int value, Func<T> test)
        {
            bool had = _set.TryGetValue(fact, out int old);
            _set[fact] = value;
            var result = test();
            if (had) _set[fact] = old;
            else _set.Remove(fact);
            return result;
        }

        private HashSet<EventPage> Stuck()
        {
            var plain = _wanted with { Flags = _wanted.Flags & ~PageCondition.UsesVariable };
            return [.. _later.Where(other => !Literals(other.Condition).Any(literal =>
                With(literal.Fact, literal.Fail, () => !Holds(other.Condition with { Flags = literal.Bit }) && Holds(plain))))];
        }

        private void ChooseVariables(HashSet<EventPage> stuck)
        {
            var variables = stuck.Where(other => UsesVariable(other.Condition)).Select(other => other.Condition.Variable).ToHashSet();
            if (UsesVariable(_wanted)) variables.Add(_wanted.Variable);
            foreach (int id in variables)
            {
                var fact = new Fact(NeedKind.Variable, id);
                var asking = _later.Where(other => UsesVariable(other.Condition) && other.Condition.Variable == id).ToList();
                int now = Trial.Variable(id);
                var allowed = Values(id).Where(value => With(fact, value, () => Holds(Own(id)))).ToList();
                if (allowed.Count == 0) continue;
                _set[fact] = allowed.MinBy(value => With(fact, value, () => (asking.Count(other => stuck.Contains(other) && Holds(other.Condition)),
                                                                              asking.Count(other => !stuck.Contains(other) && Holds(other.Condition)),
                                                                              Math.Abs((long)value - now))));
            }
        }

        private void TurnOff()
        {
            foreach (var other in _later)
            {
                if (!Holds(other.Condition)) continue;
                foreach (var (_, fact, _, fail) in Literals(other.Condition))
                    if (With(fact, fail, () => !Holds(other.Condition) && Holds(_wanted)))
                    {
                        _set[fact] = fail;
                        break;
                    }
            }
        }

        private bool AlwaysHolds(PageCondition condition) =>
            !UsesVariable(condition) || Values(condition.Variable).All(value =>
                With(new Fact(NeedKind.Variable, condition.Variable), value,
                     () => !Holds(Own(condition.Variable)) || Holds(condition with { Flags = PageCondition.UsesVariable })));

        private PageCondition Own(int variable) =>
            UsesVariable(_wanted) && _wanted.Variable == variable ? _wanted with { Flags = PageCondition.UsesVariable } : PageCondition.None;

        private SortedSet<int> Values(int variable)
        {
            var values = new SortedSet<int> { Trial.Variable(variable) };
            foreach (var condition in Asked())
            {
                if (!UsesVariable(condition) || condition.Variable != variable) continue;
                values.Add(condition.Value);
                if (condition.Value > int.MinValue) values.Add(condition.Value - 1);
                if (condition.Value < int.MaxValue) values.Add(condition.Value + 1);
            }
            return values;
        }

        private static bool UsesVariable(PageCondition condition) => (condition.Flags & PageCondition.UsesVariable) != 0;

        private IEnumerable<(int Bit, Fact Fact, int Hold, int Fail)> Literals(PageCondition condition)
        {
            foreach (var (bit, kind, id) in PageRules.Reads(condition, _is2003))
            {
                if (bit == PageCondition.UsesVariable) continue;
                int hold = kind != NeedKind.Other ? 1 : id == 1 ? condition.Timer : condition.Timer2;
                yield return (bit, new Fact(kind, id), hold, kind != NeedKind.Other ? 0 : hold + 1);
            }
        }
    }
}
