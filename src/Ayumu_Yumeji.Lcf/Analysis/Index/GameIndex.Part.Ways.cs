using System.Runtime.CompilerServices;

namespace Ayumu_Yumeji.Lcf;

public sealed partial class GameIndex
{
    private sealed partial class Part
    {
        private sealed record Caller(Ways Ways, int Line);

        private readonly record struct Way(Terms? Terms, HashSet<Own> Followed, bool Alone);

        private readonly record struct Point(Own Own, int Line, bool Alone = true);

        private enum Asking : byte { Alone, Beside, Kept, Given }

        private sealed class Answer(Own own, Asking asking, Value value, Need[] given)
        {
            public readonly Own Own = own;
            public readonly Asking Asking = asking;
            public readonly Value Value = value;
            public readonly Need[] Given = given;
            public List<Answer>? In;
            public Answer? Next;

            public bool Same(Answer other) => Value == other.Value && Given.AsSpan().SequenceEqual(other.Given);
        }

        private sealed record Outcome<T>(Answer[] On, T Made);

        private sealed class Outcomes<TKey, T>(IEqualityComparer<TKey>? comparer = null) where TKey : notnull
        {
            private readonly Dictionary<TKey, List<Outcome<T>>> _of = new(comparer);

            public List<Outcome<T>> Of(TKey key)
            {
                if (!_of.TryGetValue(key, out var outcomes)) _of[key] = outcomes = [];
                return outcomes;
            }
        }

        private sealed class Ways(Scene scene, Need[] given, Caller? caller)
        {
            private static readonly Way Straight = new(Terms.None, [], true);

            private Dictionary<Own, Answer>? _answers;
            private Dictionary<HashSet<Own>, Outcome<Paths>>? _alone, _beside;
            private List<Answer>? _asked;
            private Paths? _plain;

            public Scene Scene => scene;

            public Need[] With(Need[] needs) => [.. given, .. Array.FindAll(needs, need => !given.Contains(need))];

            public Terms? To(int line, Own? first = null) => WayTo(line, first).Terms;

            private Way WayTo(int line, Own? first = null)
            {
                if (!scene.Turns(line)) return Straight;
                var known = scene.Ways.Of(new Point(first ?? Own.Any, line));
                if (Find(known) is { } way) return way.Made;
                var outer = Begin();
                HashSet<Own> followed = first is { } own ? [own] : [];
                bool alone = true;
                while (true)
                {
                    var terms = Following(followed, alone).To(line);
                    if (terms == null && alone && followed.Count > 0) alone = false;
                    else if (terms == null || terms.Open.Count == 0 || followed.Count + terms.Open.Count > scene.Limits.HeldAtJump) return Keep(known, new Way(terms, followed, alone), outer).Made;
                    else followed = [.. followed, .. terms.Open];
                }
            }

            private Paths Following(HashSet<Own> followed, bool alone)
            {
                if (followed.Count == 0) return _plain ??= new Paths(scene.Plain, this);
                ref var mine = ref alone ? ref _alone : ref _beside;
                mine ??= new(HashSet<Own>.CreateSetComparer());
                if (mine.TryGetValue(followed, out var bound))
                {
                    Ask(bound.On);
                    return bound.Made;
                }
                var known = (alone ? scene.Alone : scene.Beside).Of(followed);
                if (Find(known) is { } shape) bound = shape with { Made = new Paths(shape.Made, this) };
                else
                {
                    var outer = Begin();
                    bound = Keep(known, scene.Walk(this, [.. followed], alone), outer);
                }
                return (mine[followed] = bound).Made;
            }

            private Value At(Own own, int line, bool alone)
            {
                var known = scene.Values.Of(new Point(own, line, alone));
                if (Find(known) is { } found) return found.Made;
                var outer = Begin();
                return Keep(known, Found(own, line, alone), outer).Made;
            }

            private Value Found(Own own, int line, bool alone)
            {
                var way = WayTo(line);
                bool by = alone && way.Alone;
                var found = Found(own, line, by, [own], out bool several);
                if (several && way.Followed.Count > 0) found = Found(own, line, by, [.. way.Followed, own], out _);
                return found ?? (alone ? At(own, line, false) : new Value(Source.Unsure, own.Id));
            }

            private Value? Found(Own own, int line, bool alone, HashSet<Own> followed, out bool several)
            {
                while (RuntimeHelpers.TryEnsureSufficientExecutionStack() && followed.Count <= scene.Limits.HeldAtJump)
                {
                    var found = Following(followed, alone).At(line, own, out var open, out several);
                    if (open is not { } more) return found;
                    followed = [.. followed, more];
                }
                several = false;
                return new Value(Source.Unsure, own.Id);
            }

            private List<Answer>? Begin()
            {
                var outer = _asked;
                _asked = [];
                return outer;
            }

            private Outcome<T> Keep<T>(List<Outcome<T>> known, T made, List<Answer>? outer)
            {
                var outcome = new Outcome<T>([.. _asked!], made);
                known.Add(outcome);
                _asked = outer;
                Ask(outcome.On);
                return outcome;
            }

            private Outcome<T>? Find<T>(List<Outcome<T>> known)
            {
                for (int i = 0; i < known.Count; i++)
                    if (Fits(known[i].On))
                    {
                        Ask(known[i].On);
                        return known[i];
                    }
                return null;
            }

            private bool Fits(Answer[] on)
            {
                foreach (var answer in on)
                    if (!AnswerTo(answer.Own, answer.Asking).Same(answer)) return false;
                return true;
            }

            private void Ask(Answer[] on)
            {
                if (_asked == null) return;
                foreach (var answer in on) Ask(answer.Own, answer.Asking);
            }

            private Answer Ask(Own own, Asking asking)
            {
                var answer = AnswerTo(own, asking);
                if (_asked == null || ReferenceEquals(answer.In, _asked)) return answer;
                answer.In = _asked;
                if (!_asked.Contains(answer)) _asked.Add(answer);
                return answer;
            }

            private Answer AnswerTo(Own own, Asking asking)
            {
                _answers ??= [];
                for (var known = _answers.GetValueOrDefault(own); known != null; known = known.Next)
                    if (known.Asking == asking) return known;
                var answer = asking switch
                {
                    Asking.Given => new Answer(own, asking, default, Given(own)),
                    Asking.Kept => new Answer(own, asking, Value.Of(AnswerTo(own, Asking.Alone).Value == new Value(Source.Game, own.Id) ? 1 : 0), []),
                    _ => new Answer(own, asking, First(own, asking == Asking.Alone), []),
                };
                answer.Next = _answers.GetValueOrDefault(own);
                return _answers[own] = answer;
            }

            private Need[] Given(Own own)
            {
                var about = new List<Need>();
                foreach (var need in given)
                    if ((need.Kind, need.Id) == (own.IsSwitch ? NeedKind.Switch : NeedKind.Variable, own.Id)) about.Add(need);
                return [.. about];
            }

            private Value First(Own own, bool alone)
            {
                var from = caller;
                while (alone && from != null && !from.Ways.Scene.Written(own, from.Line)) from = from.Ways.Caller;
                var value = from?.Ways.At(own, from.Line, alone) ?? new Value(Source.Game, own.Id);
                return !alone && value.From == Source.Game && AnswerTo(new Own(own.IsSwitch, value.Id), Asking.Given).Given.Length > 0 ? value with { Read = true } : value;
            }

            private Caller? Caller => caller;

            public Value Start(Own own, bool alone) => Ask(own, alone ? Asking.Alone : Asking.Beside).Value;

            public bool Grants(Need need) => need.Kind is NeedKind.Switch or NeedKind.Variable && Need.Implied(Ask(new Own(need.Kind == NeedKind.Switch, need.Id), Asking.Given).Given, need);

            public bool Changed(Own own, int line) => scene.Written(own, line) || Ask(own, Asking.Kept).Value.By == 0;
        }
    }
}
