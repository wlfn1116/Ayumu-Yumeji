namespace Ayumu_Yumeji.Lcf;

public readonly record struct Change(NeedKind Kind, int Id, int Now, int Becomes);

public sealed class Satisfaction
{
    private sealed record Fix(int Step, int Want, long Lo, long Hi, int[] Not)
    {
        public int? Nearest(int now)
        {
            if (Lo > Hi) return null;
            long start = Math.Clamp(now, Lo, Hi);
            for (int d = 0; d <= Not.Length; d++)
            {
                if (start + d <= Hi && !Not.Contains((int)(start + d))) return (int)(start + d);
                if (start - d >= Lo && !Not.Contains((int)(start - d))) return (int)(start - d);
            }
            return null;
        }
    }

    private sealed class Fixes(PageOverlay state, PageOverlay joined, Dictionary<(NeedKind Kind, int Id), Fix> set) : IPageState
    {
        public Fixes(PageOverlay state) : this(state, state, []) { }

        public Fixes Copy() => new(state, joined, new(set));

        public Fix? Of((NeedKind Kind, int Id) key) => set.GetValueOrDefault(key);

        public void Put((NeedKind Kind, int Id) key, Fix fix)
        {
            set[key] = fix;
            if (key.Kind == NeedKind.Actor) joined = joined.With(key.Kind, key.Id, fix.Want);
        }

        public int Changed => set.Keys.Count(key => Now(key.Kind, key.Id) != Becomes(key.Kind, key.Id));

        public IEnumerable<Change> Changes =>
            set.Keys.OrderBy(key => key.Kind).ThenBy(key => key.Id)
                .Select(key => new Change(key.Kind, key.Id, Now(key.Kind, key.Id), Becomes(key.Kind, key.Id)))
                .Where(change => change.Now != change.Becomes);

        public bool Switch(int id) => Becomes(NeedKind.Switch, id) != 0;

        public int Variable(int id) => Becomes(NeedKind.Variable, id);

        public bool Held(int item) => Becomes(NeedKind.Item, item) != 0;

        public bool Carries(int item) => Held(item) && !OnlyWorn(item);

        public bool OnlyWorn(int item) => joined.OnlyWorn(item);

        public bool InParty(int actor) => Becomes(NeedKind.Actor, actor) != 0;

        public int TimerSeconds(int timer) => state.TimerSeconds(timer);

        public SaveFile? Save => state.Save;

        public IReadOnlyList<int> Party => joined.Party;

        public int Now(NeedKind kind, int id) => kind switch
        {
            NeedKind.Switch => state.Switch(id) ? 1 : 0,
            NeedKind.Variable => state.Variable(id),
            NeedKind.Item => joined.Held(id) ? 1 : 0,
            _ => state.InParty(id) ? 1 : 0,
        };

        public int Becomes(NeedKind kind, int id) =>
            !set.TryGetValue((kind, id), out var fix) ? Now(kind, id) : kind == NeedKind.Variable ? fix.Nearest(state.Variable(id)) ?? state.Variable(id) : fix.Want;
    }

    private sealed record Trial(Fixes After, List<string> Problems, int Cost, Odds Odds, int Earlier = -1);

    private sealed record Unmet(int Step, int Earlier);

    public Change[] Changes { get; private init; } = [];
    public string[] Problems { get; private init; } = [];
    public string[] Chances { get; private init; } = [];

    public static Satisfaction Of(IReadOnlyList<IReadOnlyList<WayTeleport>> steps, IReadOnlyList<string> names, Guard[] guards, PageOverlay state, Database db, Translation? translation) =>
        new Solver(steps, names, guards, state, db, translation).Run();

    private sealed class Solver(IReadOnlyList<IReadOnlyList<WayTeleport>> steps, IReadOnlyList<string> names, Guard[] guards, PageOverlay state, Database db, Translation? translation)
    {
        private const int Unsettable = 1000, Elsewhere = 100, Random = 50;

        public Satisfaction Run()
        {
            List<int> order = [.. Enumerable.Range(0, steps.Count)];
            var (best, tried) = (Settle(order), new HashSet<int>());
            for (var last = best; last.Left.Find(left => tried.Add(left.Step) && Settle([left.Step, left.Earlier]).Left.Count == 0) is { Step: var step };)
            {
                order.Remove(step);
                order.Insert(0, step);
                last = Settle(order);
                if (last.Left.Count < best.Left.Count) best = last;
            }
            return best.Result;
        }

        private (Satisfaction Result, List<Unmet> Left) Settle(IReadOnlyList<int> order)
        {
            var fixes = new Fixes(state);
            var (problems, chances, left) = (new List<string>[steps.Count], new string?[steps.Count], new List<Unmet>());
            foreach (int step in order)
            {
                var trials = steps[step].DistinctBy(teleport => (teleport.Guard, teleport.Several)).Select(teleport => Try(fixes, guards[teleport.Guard], teleport.Several, step)).ToList();
                if (trials.Count == 0)
                {
                    problems[step] = [Words.Capital($"{At(step)} has no teleport.")];
                    continue;
                }
                var open = trials.Where(trial => trial.Earlier < 0).ToList();
                if (open.Count == 0)
                {
                    problems[step] = [trials[0].Problems[^1]];
                    left.Add(new Unmet(step, trials[0].Earlier));
                    continue;
                }
                var best = open.MinBy(trial => trial.Cost)!;
                (fixes, problems[step]) = (best.After, best.Problems);
                if (best.Odds.Chance) chances[step] = Words.Capital($"{At(step)} is down to chance, {best.Odds.Text}.");
            }
            return (new Satisfaction
            {
                Changes = [.. fixes.Changes],
                Problems = [.. problems.OfType<List<string>>().SelectMany(texts => texts).Distinct()],
                Chances = [.. chances.OfType<string>().Distinct()],
            }, left);
        }

        private Trial Try(Fixes before, Guard guard, bool several, int step)
        {
            var fixes = before.Copy();
            var problems = new List<string>();
            foreach (var need in guard.Needs)
            {
                if (!Settable(need))
                {
                    if (need.Status(fixes) != true) problems.Add(Words.Capital($"{At(step)} depends on {need.Text(db, translation)}, which can't be set here."));
                    continue;
                }
                if (!Apply(fixes, need, step, out int earlier)) return Clashed(need, earlier, step);
            }
            foreach (var page in guard.Unless)
            {
                if (page.Length == 0)
                {
                    problems.Add(Words.Capital($"{At(step)} is always skipped."));
                    continue;
                }
                if (page.Any(need => need.Status(fixes) == false))
                {
                    if (page.Any(need => !Settable(need) && need.Status(fixes) == false)) continue;
                    var pin = page.First(need => need.Status(fixes) == false);
                    Apply(fixes, pin.Not(), step, out _);
                    continue;
                }
                Fixes? broken = null;
                int cost = int.MaxValue, last = step;
                Need lastNeed = page[0];
                foreach (var need in page.Where(Settable))
                {
                    var attempt = fixes.Copy();
                    if (!Apply(attempt, need.Not(), step, out int earlier))
                    {
                        (last, lastNeed) = (earlier, need.Not());
                        continue;
                    }
                    int price = attempt.Changed;
                    if (price >= cost) continue;
                    (broken, cost) = (attempt, price);
                }
                if (broken != null) fixes = broken;
                else if (page.Any(Settable)) return Clashed(lastNeed, last, step);
                else problems.Add(Words.Capital($"{At(step)} is skipped while {string.Join(" and ", page.Select(need => need.Text(db, translation)))}, which can't be changed here."));
            }
            if (several) problems.Add(Words.Capital($"{At(step)}'s teleport may lead elsewhere."));
            int changes = fixes.Changed - before.Changed;
            return new Trial(fixes, problems, changes + problems.Count * Unsettable + (several ? Elsewhere : 0) + (guard.Odds.Chance ? Random : 0), guard.Odds);

            bool Settable(Need need) => need.Kind is NeedKind.Switch or NeedKind.Variable or NeedKind.Actor ||
                need.Kind == NeedKind.Item && !(need.Op == Need.InInventory && fixes.OnlyWorn(need.Id));
        }

        private Trial Clashed(Need need, int earlier, int step)
        {
            string text = need.Text(db, translation);
            string why = earlier == step
                ? $"{At(step)} needs {text}, which clashes with its other conditions, so it is left unmet."
                : $"{At(step)} needs {text}, but {At(earlier)} needs the opposite, so it is left unmet.";
            return new Trial(new Fixes(state), [Words.Capital(why)], 0, default, earlier);
        }

        private string At(int step) => names[step];

        private static bool Apply(Fixes fixes, Need need, int step, out int earlier)
        {
            var key = (need.Kind, need.Id);
            if (need.Kind != NeedKind.Variable)
            {
                int want = need.Value != 0 ? 1 : 0;
                if (fixes.Of(key) is not { } held)
                {
                    fixes.Put(key, new Fix(step, want, 0, 0, []));
                    earlier = step;
                    return true;
                }
                earlier = held.Step;
                return held.Want == want;
            }
            var fix = fixes.Of(key) ?? new Fix(step, 0, int.MinValue, int.MaxValue, []);
            earlier = fix.Step;
            long value = need.Value;
            fix = need.Op switch
            {
                0 => fix with { Lo = Math.Max(fix.Lo, value), Hi = Math.Min(fix.Hi, value) },
                2 => fix with { Hi = Math.Min(fix.Hi, value) },
                3 => fix with { Lo = Math.Max(fix.Lo, value + 1) },
                4 => fix with { Hi = Math.Min(fix.Hi, value - 1) },
                5 => fix with { Not = [.. fix.Not, need.Value] },
                _ => fix with { Lo = Math.Max(fix.Lo, value) },
            };
            if (fix.Nearest(0) == null) return false;
            fixes.Put(key, fix with { Step = step });
            return true;
        }
    }
}
