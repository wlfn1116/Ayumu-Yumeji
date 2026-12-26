using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.Yume2kki;

public sealed partial class Completion
{
    private sealed class Maker(Completion owner, RunState state, IReadOnlyDictionary<int, int> prefer, bool all)
    {
        private const int HpGain = 180;

        public Tally Tally = new();
        private readonly Scheme _s = owner._scheme;
        private readonly EventRun _run = new(owner._code, state);
        private readonly bool _dreaming = owner._scheme.Asleep > 0 ? state.Switch(owner._scheme.Asleep) : owner.Scan.Effects.Any(e => state.Item(e.Item) > 0);
        private int _depth;

        private int Top => owner._code.Db.Is2003 ? 99 : 50;

        private bool Holds(Way way) => way.Atoms.TrueForAll(a => Holds(a.Branch, a.Want));

        private bool Holds(EventCommand branch, bool want) => _run.Holds(branch) == want;

        public bool Make(Entry entry)
        {
            int mark = state.Mark;
            bool made = entry.Group switch
            {
                GroupKind.Effects => Effect(entry.Number),
                GroupKind.Other => entry.Needs.All(Need),
                _ => Ways(entry),
            };
            if (!made) state.Undo(mark);
            return made;
        }

        public void Break(Entry entry)
        {
            if (!Open(entry)) return;
            int mark = state.Mark;
            bool broke = entry.Group switch
            {
                GroupKind.Effects => Unpick(entry.Number),
                GroupKind.Other => Unearn(entry),
                _ => Unmake(entry),
            };
            if (!broke || Open(entry)) state.Undo(mark);
        }

        private bool Ways(Entry entry)
        {
            var (ways, locks) = owner.Ways(entry);
            if (!locks)
            {
                foreach (var way in ways.OrderBy(w => w.Atoms.Count(a => !Holds(a.Branch, a.Want) && !owner.Natural(owner.Describe(a.Branch, a.Want))))
                                        .ThenBy(w => w.Atoms.Count(a => !a.Want && !Holds(a.Branch, a.Want)))
                                        .ThenBy(w => w.Atoms.Count(a => !Holds(a.Branch, a.Want))))
                {
                    int mark = state.Mark;
                    if (way.Atoms.All(a => Need(owner.Describe(a.Branch, a.Want))) && Verify(entry)) return true;
                    state.Undo(mark);
                }
                return false;
            }
            for (int round = 0; round < 4; round++)
            {
                if (Verify(entry)) return true;
                var holding = ways.Where(Holds).ToList();
                if (holding.Count == 0) return false;
                foreach (var way in holding)
                    if (!way.Atoms.OrderBy(a => owner.Natural(owner.Describe(a.Branch, !a.Want)) ? 0 : 1).Any(a => Flip(a.Branch, a.Want))) return false;
            }
            return Verify(entry);
        }

        private bool Flip(EventCommand branch, bool want)
        {
            int mark = state.Mark;
            if (Need(owner.Describe(branch, !want)) && !Holds(branch, want)) return true;
            state.Undo(mark);
            return false;
        }

        private bool Verify(Entry entry)
        {
            try
            {
                return owner.Unlocked(entry, state);
            }
            catch (CountLimitException)
            {
                return false;
            }
        }

        private bool Open(Entry entry)
        {
            try
            {
                return owner.Unlocked(entry, state);
            }
            catch (CountLimitException)
            {
                return true;
            }
        }

        private int Raised(int variable, int value) => prefer.TryGetValue(variable, out int wanted) && wanted > value ? wanted : value;

        private bool Need(Need need)
        {
            if (need.Kind == NeedKind.Puzzles) return Puzzles(need.Value);
            if (need.Branch != null && Holds(need.Branch, need.Want)) return true;
            switch (need.Kind)
            {
                case NeedKind.Visit when need.Branch?.Arg(0) == 5:
                    state.SetSkill(need.Branch.Arg(1), need.Id, true);
                    return true;
                case NeedKind.Skill when need.On && need.Id != _s.NewActor:
                    state.SetSkill(need.Id, need.Value, true);
                    return true;
                case NeedKind.Switch when need.On && owner.Effect(need.Id):
                    return Effect(need.Id);
                case NeedKind.Effects:
                    if (!Effects(need.Value)) return false;
                    if (need.Branch != null && !Holds(need.Branch, need.Want)) Level(need.Id, need.Branch.Arg(3));
                    return true;
                case NeedKind.AllEffects:
                    if (!Effects(_s.EffectSwitches.Sum(e => e.Amount))) return false;
                    state.SetVariable(need.Branch!.Arg(1), need.Value);
                    return true;
                case NeedKind.Hp:
                    return Hp(need.Id, need.Value);
            }
            if (!owner.Makeable(need, state, Tally, all)) return false;
            switch (need.Kind)
            {
                case NeedKind.Switch:
                    state.SetSwitch(need.Id, true);
                    return true;
                case NeedKind.Item:
                    state.SetItem(need.Id, Math.Max(1, state.Item(need.Id)));
                    return true;
                case NeedKind.Skill:
                    state.SetSkill(need.Id, need.Value, true);
                    return true;
                case NeedKind.Nights:
                    foreach (var (variable, value) in Yume2kkiRules.Nights(owner._code.Db.VariableName, Raised(need.Branch!.Arg(1), need.Value)))
                        state.SetVariable(variable, value);
                    return true;
                case NeedKind.Variable or NeedKind.Visit:
                    int id = need.Branch?.Arg(1) ?? need.Id;
                    state.SetVariable(id, Raised(id, need.Value));
                    return true;
                default:
                    return false;
            }
        }

        private bool Take(EventCommand branch, bool result)
        {
            if (Holds(branch, result)) return true;
            if (owner.Lowered(branch, result, state, Tally) is not { } value) return false;
            int mark = state.Mark;
            switch (branch.Arg(0))
            {
                case 0 when owner.Effect(branch.Arg(1)):
                    Unpick(branch.Arg(1));
                    break;
                case 0:
                    state.SetSwitch(branch.Arg(1), false);
                    break;
                case 1 when branch.Arg(1) == Yume2kkiGame.Profile.NightsVariable:
                    foreach (var (variable, set) in Yume2kkiRules.Nights(owner._code.Db.VariableName, value)) state.SetVariable(variable, set);
                    break;
                case 1:
                    state.SetVariable(branch.Arg(1), value);
                    break;
                case 4:
                    state.SetItem(branch.Arg(1), 0);
                    break;
                default:
                    state.SetSkill(branch.Arg(1), branch.Arg(3), false);
                    break;
            }
            if (Holds(branch, result)) return true;
            state.Undo(mark);
            return false;
        }

        private int Used((EventCommand Branch, bool Want) atom) => Tally.Usage.GetValueOrDefault(Condition(atom.Branch));

        public bool CanBreak(Entry entry)
        {
            if (entry.Group == GroupKind.Effects) return true;
            var (ways, locks) = owner.Ways(entry);
            if (locks) return ways.Any(w => w.Atoms.All(a => Holds(a.Branch, a.Want) || owner.Lowered(a.Branch, a.Want, state, Tally) != null));
            if (!ways.Exists(Holds)) return false;
            int mark = state.Mark;
            bool can = Close(ways, () => ways.Exists(Holds));
            state.Undo(mark);
            return can;
        }

        private bool Unmake(Entry entry)
        {
            var (ways, locks) = owner.Ways(entry);
            if (!locks) return Close(ways, () => Open(entry));
            foreach (var way in ways.OrderBy(w => w.Atoms.Count(a => !Holds(a.Branch, a.Want))).ThenBy(w => w.Atoms.Where(a => !Holds(a.Branch, a.Want)).Sum(Used)))
            {
                int mark = state.Mark;
                if (way.Atoms.All(a => Take(a.Branch, a.Want)) && !Open(entry)) return true;
                state.Undo(mark);
            }
            return false;
        }

        private bool Close(List<Way> ways, Func<bool> open)
        {
            for (int round = 0; round < 8 && open(); round++)
            {
                var holding = ways.Where(Holds).ToList();
                if (holding.Count == 0) return false;
                foreach (var way in holding)
                    if (Holds(way) && !way.Atoms.OrderBy(Used).Any(a => Take(a.Branch, !a.Want)))
                        return false;
            }
            return !open();
        }

        private bool Unearn(Entry entry)
        {
            if (entry.Needs is not [var need]) return false;
            switch (need.Kind)
            {
                case NeedKind.Switch:
                    state.SetSwitch(need.Id, false);
                    return true;
                case NeedKind.Item:
                    state.SetItem(need.Id, 0);
                    return true;
                case NeedKind.Skill:
                    state.SetSkill(need.Id, need.Value, false);
                    return true;
                case NeedKind.Variable:
                    state.SetVariable(need.Id, 0);
                    return true;
                default:
                    return false;
            }
        }

        private int Effects() => _s.EffectSwitches.Where(e => state.Switch(e.Switch)).Sum(e => e.Amount);

        private bool Effects(int count)
        {
            foreach (var (id, amount) in _s.EffectSwitches)
            {
                if (Effects() >= count) break;
                if (amount > 0 && !state.Switch(id)) Effect(id);
            }
            return Effects() >= count;
        }

        private List<int> Twins(int actor)
        {
            var hero = state.Hero(actor);
            return [.. state.Party.Where(p => p != actor && state.Hero(p) is var twin && (twin.Level, twin.HpBonus, twin.Hp) == (hero.Level, hero.HpBonus, hero.Hp))];
        }

        private void Level(int actor, int level)
        {
            foreach (int id in Twins(actor).Append(actor)) state.SetLevel(id, Math.Clamp(level, 1, Top));
        }

        private bool Effect(int id)
        {
            if (!_s.Pickups.TryGetValue(id, out var found) || state.Item(found.Effect.Item) > 0 || state.Item(found.Effect.AwakeItem) > 0)
            {
                state.SetSwitch(id, true);
                return true;
            }
            var (effect, pickup) = found;
            foreach (var c in pickup)
                if (owner._flags.Contains(c.Arg(1))) state.SetSwitch(c.Arg(1), true);
            state.SetItem(effect.Item, 1);
            state.SetSwitch(id, true);
            Level(effect.Actor, state.Hero(effect.Actor).Level + 1);
            Name();
            if (!_dreaming && effect.AwakeItem != 0)
            {
                state.SetItem(effect.Item, 0);
                state.SetItem(effect.AwakeItem, 1);
            }
            return true;
        }

        private bool Unpick(int id)
        {
            if (_s.Pickups.TryGetValue(id, out var found) && (state.Item(found.Effect.Item) > 0 || state.Item(found.Effect.AwakeItem) > 0))
            {
                var (effect, pickup) = found;
                foreach (var c in pickup)
                    if (owner._flags.Contains(c.Arg(1)) && !_s.EffectSwitches.Exists(e => e.Switch == c.Arg(1) && e.Switch != id)) state.SetSwitch(c.Arg(1), false);
                state.SetItem(effect.Item, 0);
                if (effect.AwakeItem != 0) state.SetItem(effect.AwakeItem, 0);
                Level(effect.Actor, state.Hero(effect.Actor).Level - 1);
            }
            state.SetSwitch(id, false);
            if (Effects() == 0) Unname();
            return true;
        }

        private IEnumerable<int> Named() =>
            owner._code.Db.CommonEvents.TryGetValue(_s.NamingEvent, out var naming) ? naming.Commands.Where(c => c.Code == Cmd.HeroName).Select(c => c.Arg(0)).Distinct() : [];

        private void Name()
        {
            if (!owner._code.Db.CommonEvents.TryGetValue(_s.NamingEvent, out var naming)) return;
            var names = Named().ToDictionary(id => id, id => state.Hero(id).Name);
            int mark = state.Mark;
            try
            {
                new EventRun(owner._code, state).Run(naming.Commands);
            }
            catch (CountLimitException) { }
            var changed = names.Keys.Where(id => state.Hero(id).Name != names[id]).Select(id => (id, state.Hero(id).Name)).ToList();
            state.Undo(mark);
            foreach (var (id, name) in changed) state.SetName(id, name);
        }

        private void Unname()
        {
            foreach (int id in Named().ToArray())
                if (owner._code.Db.Actors.TryGetValue(id, out var actor)) state.SetName(id, actor.Name);
        }

        private bool Hp(int actor, int least)
        {
            var hero = state.Hero(actor);
            int top = owner._code.Db.Is2003 ? 9999 : 999, bottom = owner.BaseHp(actor, hero.Level);
            int bonus = Math.Max(hero.HpBonus, Math.Max(least - bottom, all ? HpGain : 0)), most = Math.Clamp(bottom + bonus, 1, top);
            if (most < least) return false;
            foreach (int id in Twins(actor).Append(actor)) state.SetHp(id, bonus, most);
            return true;
        }

        private int PuzzleCount()
        {
            var puzzles = new Group { Kind = GroupKind.Puzzles };
            int mark = state.Mark;
            try
            {
                owner.Puzzles(state, puzzles);
            }
            finally { state.Undo(mark); }
            return puzzles.Entries.Count(e => e.Done);
        }

        private bool Puzzles(int count)
        {
            if (_depth > 0) return false;
            _depth++;
            try
            {
                foreach (var entry in Tally.Groups.Where(g => g.Kind == GroupKind.Puzzles).SelectMany(g => g.Entries).Where(e => !e.Done))
                {
                    if (PuzzleCount() >= count) break;
                    Make(entry);
                }
                return PuzzleCount() >= count;
            }
            finally { _depth--; }
        }
    }
}
