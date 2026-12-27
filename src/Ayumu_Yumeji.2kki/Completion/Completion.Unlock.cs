using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.Yume2kki;

public sealed partial class Completion
{
    private readonly Dictionary<string, (List<Way> Ways, bool Locks)> _ways = [];
    private readonly Dictionary<int, short[]> _parameters = [];

    private sealed record Way(List<(EventCommand Branch, bool Want)> Atoms);

    private static List<Way> Paths(EventCommand[] commands, Func<EventCommand, bool> target, bool skipFirst = true)
    {
        var found = new List<Way>();
        var stack = new List<(EventCommand Branch, bool Want)>();
        foreach (var c in commands)
        {
            while (stack.Count > 0 && c.Indent <= stack[^1].Branch.Indent &&
                   !(c.Code == Cmd.Else && c.Indent == stack[^1].Branch.Indent && stack[^1].Want))
                stack.RemoveAt(stack.Count - 1);
            if (c.Code == Cmd.Else && stack.Count > 0 && c.Indent == stack[^1].Branch.Indent)
            {
                stack[^1] = (stack[^1].Branch, false);
                continue;
            }
            if (c.Code == Cmd.Branch)
            {
                stack.Add((c, true));
                continue;
            }
            if (target(c)) found.Add(new Way([.. stack.Skip(skipFirst ? 1 : 0)]));
        }
        return found;
    }

    private (List<Way> Ways, bool Locks) Ways(Entry entry)
    {
        lock (_ways)
        {
            if (_ways.TryGetValue(entry.Key, out var known)) return known;
            var s = _scheme;
            (List<Way>, bool) found = entry.Group switch
            {
                GroupKind.Wallpapers when s.Walls.TryGetValue(entry.Number, out var block) =>
                    (Paths(block.Commands, c => c.SetsVariableToNumber && c.Arg(1) == s.V.WallOwned && c.Arg(5) == 1)
                        .Select(w => new Way([.. w.Atoms.Where(a => !(a.Branch.Arg(0) == 5 && a.Branch.Arg(1) == s.NewActor && s.NewActor > 0))])).ToList(), false),
                GroupKind.SoundRoom when s.Tracks.TryGetValue(entry.Number, out var track) && track.Variants.Find(v => v.Number == entry.Variant) is { } variant =>
                    (Paths(track.Commands[variant.Start..variant.End],
                        c => c.Code == Cmd.Variable && c.Arg(0) == 0 && c.Arg(1) == s.V.VariantLocked && c.Arg(3) == 1), true),
                GroupKind.Puzzles when s.Designs.Find(d => d.Number == entry.Number) is { } design &&
                                       _code.Db.CommonEvents.TryGetValue(s.PuzzleEvent, out var puzzles) =>
                    (Paths(puzzles.Commands[design.Start..design.End],
                        c => c.Code == Cmd.Variable && c.Arg(0) == 0 && c.Arg(1) == s.V.PuzzleGot && c.Arg(3) == 1, skipFirst: false), false),
                GroupKind.Worlds when s.MapEntries.Values.FirstOrDefault(m => m.Key == entry.Key) is { Branch: { } branch } => ([new Way([(branch, true)])], false),
                _ when s.Lists.Find(l => l.Kind == entry.Group && Id(l.Kind, entry.Number, l.Key) == entry.Key) is { } list =>
                    (list.Blocks.TryGetValue(entry.Number, out var item)
                        ? Paths(list.Commands[item.Start..item.End], c => c.Code == Cmd.Switch && c.Arg(0) == 0 && c.Arg(1) == list.Lock && c.Arg(3) == 0)
                        : [], true),
                _ => ([], false),
            };
            return _ways[entry.Key] = found;
        }
    }

    private int VisitMap(int variable) =>
        Scan.Visits.FirstOrDefault(v => v.Kind == VisitKind.Counter && v.Id == variable && v.Map > 0)?.Map ?? 0;

    private Need Describe(EventCommand b, bool want)
    {
        var s = _scheme;
        int op = want ? b.Arg(4) : Lcf.Need.Opposite(b.Arg(4));
        switch (b.Arg(0))
        {
            case 0: return new Need { Kind = NeedKind.Switch, Id = b.Arg(1), On = (b.Arg(2) == 0) == want, Branch = b, Want = want };
            case 1 when b.Arg(2) == 0:
                int variable = b.Arg(1), value = b.Arg(3);
                var kind = variable == s.V.PuzzleGot ? NeedKind.Puzzles
                    : s.EffectFlags.Contains(variable) ? NeedKind.AllEffects
                    : variable == Yume2kkiGame.Profile.NightsVariable ? NeedKind.Nights
                    : VisitMap(variable) > 0 && (op is 1 or 3 || (op == 5 && value == 0)) ? NeedKind.Visit
                    : NeedKind.Variable;
                int needed = op switch { 3 => value + 1, 4 => value - 1, 5 => value == 0 ? 1 : value + 1, _ => value };
                return new Need { Kind = kind, Id = kind == NeedKind.Visit ? VisitMap(variable) : variable, Value = needed, Op = op, Branch = b, Want = want };
            case 4: return new Need { Kind = NeedKind.Item, Id = b.Arg(1), On = (b.Arg(2) == 0) == want, Branch = b, Want = want };
            case 5 when b.Arg(2) == 2 && want && b.Arg(1) == s.EffectActor:
                return new Need { Kind = NeedKind.Effects, Id = b.Arg(1), Value = b.Arg(3) - 1, Branch = b, Want = want };
            case 5 when b.Arg(2) == 3 && want: return new Need { Kind = NeedKind.Hp, Id = b.Arg(1), Value = b.Arg(3), Branch = b, Want = want };
            case 5 when b.Arg(2) == 4 && b.Arg(1) == Scan.Recorder && want:
                return new Need { Kind = NeedKind.Visit, Id = b.Arg(3), Value = 1, Branch = b, Want = want };
            case 5 when b.Arg(2) == 4: return new Need { Kind = NeedKind.Skill, Id = b.Arg(1), Value = b.Arg(3), On = want, Branch = b, Want = want };
            default: return new Need { Kind = NeedKind.Other, Id = b.Arg(1), Branch = b, Want = want };
        }
    }

    private bool Makeable(Need need, RunState state, Tally tally, bool all)
    {
        var s = _scheme;
        switch (need.Kind)
        {
            case NeedKind.Switch:
                if (!need.On) return !state.Switch(need.Id);
                return Effect(need.Id) || (need.Id != Yume2kkiGame.Profile.DebugSwitch && !tally.CountedSwitches.Contains(need.Id) &&
                       !Scan.Temporary.Contains(need.Id) && (all || Scan.FirstOn.ContainsKey(need.Id)));
            case NeedKind.Visit when need.Branch?.Arg(0) == 5:
                return true;
            case NeedKind.Variable or NeedKind.Visit or NeedKind.Nights:
                int variable = need.Branch?.Arg(1) ?? need.Id, now = state.Variable(variable);
                if (need.Branch != null && EventRun.Compare(now, need.Op, need.Branch.Arg(3))) return true;
                if (tally.Counted.Contains(variable) || s.Options.Contains(variable) || need.Op is not (0 or 1 or 3 or 5)) return false;
                return need.Value > now || (need.Op == 0 && need.Value < 0 && now >= 0 && s.Constants.TryGetValue(variable, out var values) && values.Contains(need.Value));
            case NeedKind.Skill: return need.On && need.Id != s.NewActor;
            case NeedKind.Item: return need.On && need.Id != Yume2kkiGame.Profile.DebugItem;
            case NeedKind.Effects: return need.Value <= s.EffectSwitches.Count(e => e.Amount > 0);
            case NeedKind.AllEffects or NeedKind.Hp: return true;
            case NeedKind.Puzzles: return need.Op is 1 or 3 && need.Value <= s.Designs.Count;
            default: return false;
        }
    }

    private bool Effect(int id) => _scheme.EffectSwitches.Exists(e => e.Switch == id);

    private bool Natural(Need need)
    {
        int variable = need.Branch?.Arg(1) ?? need.Id;
        return need.Kind switch
        {
            NeedKind.Switch => !need.On || Scan.FirstOn.ContainsKey(need.Id),
            NeedKind.Variable when need.Op == 0 => _scheme.Constants.TryGetValue(variable, out var values) && values.Contains(need.Value),
            NeedKind.Variable => Scan.FirstWrites.ContainsKey(variable),
            NeedKind.Skill => Scan.Learned.ContainsKey(need.Value),
            _ => true,
        };
    }

    private bool Holds(Need need, RunState state) => new EventRun(_code, state).Holds(need.Branch!) == need.Want;

    private void Locate(Group group, RunState state, Tally tally)
    {
        if (group.Kind == GroupKind.Other || group.Broken) return;
        var maker = new Maker(this, state, new Dictionary<int, int>(), all: false) { Tally = tally };
        foreach (var entry in group.Entries)
        {
            if (entry.Done)
            {
                entry.Lockable = maker.CanBreak(entry);
                entry.Needs = Met(entry, state);
            }
            else
            {
                var needs = Chosen(entry, state, tally, all: false);
                entry.Unlockable = needs.Count > 0;
                entry.Needs = needs.Count > 0 ? needs : Chosen(entry, state, tally, all: true);
            }
            entry.Place = PlaceOf(entry, state) ?? (entry.Done ? Anywhere(entry, state) : null);
        }
    }

    private Place? Anywhere(Entry entry, RunState state)
    {
        var (ways, locks) = Ways(entry);
        return ways.SelectMany(w => w.Atoms).Select(a => PlaceOf(Describe(a.Branch, a.Want != locks), state)).FirstOrDefault(place => place != null);
    }

    private List<Need> Met(Entry entry, RunState state)
    {
        if (entry.Group == GroupKind.Effects)
            return [new Need { Kind = NeedKind.Switch, Id = entry.Number }];
        var (ways, locks) = Ways(entry);
        var run = new EventRun(_code, state);
        var met = new List<Need>();
        if (!locks)
        {
            var held = ways.Where(w => w.Atoms.All(a => run.Holds(a.Branch) == a.Want))
                .Select(w => w.Atoms.Select(a => Describe(a.Branch, a.Want)).ToList())
                .OrderBy(needs => needs.Any(n => PlaceOf(n, state) != null) ? 0 : 1).FirstOrDefault();
            if (held == null) return met;
            met.AddRange(held);
        }
        else
            foreach (var way in ways)
            {
                int open = way.Atoms.FindIndex(a => run.Holds(a.Branch) != a.Want);
                if (open < 0) return [];
                var (branch, want) = way.Atoms[open];
                if (!met.Any(n => n.Branch == branch)) met.Add(Describe(branch, !want));
            }
        return met.Count > 0 ? met : [new Need { Kind = NeedKind.Nothing }];
    }

    private List<Need> Chosen(Entry entry, RunState state, Tally tally, bool all)
    {
        if (entry.Group == GroupKind.Effects)
            return [new Need { Kind = NeedKind.Switch, Id = entry.Number }];
        var (ways, locks) = Ways(entry);
        if (!locks)
        {
            List<Need>? best = null;
            var least = (Unnatural: 0, Count: 0, Negative: 0);
            foreach (var way in ways)
            {
                var needs = way.Atoms.Select(a => Describe(a.Branch, a.Want)).Where(n => !Holds(n, state)).ToList();
                if (!needs.All(n => Makeable(n, state, tally, all))) continue;
                var score = (needs.Count(n => !Natural(n)), needs.Count, way.Atoms.Count(a => !a.Want));
                if (best == null || score.CompareTo(least) < 0) (best, least) = (needs, score);
            }
            return best ?? [];
        }
        var flips = new List<Need>();
        bool Stands((EventCommand Branch, bool Want) atom) =>
            flips.Find(f => f.Branch == atom.Branch) is { } met ? met.Want == atom.Want : Holds(Describe(atom.Branch, atom.Want), state);
        while (ways.Find(way => way.Atoms.TrueForAll(Stands)) is { } way)
        {
            var flip = way.Atoms.Where(a => !flips.Exists(f => f.Branch == a.Branch)).Select(a => Describe(a.Branch, !a.Want))
                .Where(n => Makeable(n, state, tally, all)).OrderBy(n => Natural(n) ? 0 : 1).FirstOrDefault();
            if (flip == null) return [];
            flips.Add(flip);
        }
        return flips;
    }

    private int? Lowered(EventCommand b, bool result, RunState state, Tally tally)
    {
        var s = _scheme;
        switch (b.Arg(0))
        {
            case 0:
                int id = b.Arg(1);
                bool on = (b.Arg(2) == 0) == result;
                if (on) return null;
                return Effect(id) || (id != Yume2kkiGame.Profile.DebugSwitch && !tally.CountedSwitches.Contains(id) && !s.RoutineSwitches.Contains(id) && !Scan.Replays.Contains(id)) ? 0 : null;
            case 1 when b.Arg(2) == 0:
                int variable = b.Arg(1), value = b.Arg(3), op = b.Arg(4), now = state.Variable(variable);
                if (tally.Counted.Contains(variable) || s.Options.Contains(variable) || s.EffectFlags.Contains(variable)) return null;
                int? to = (op, result) switch
                {
                    (0, true) or (5, false) or (2, true) or (3, false) => value,
                    (4, true) or (1, false) => value - 1,
                    (0, false) or (5, true) when value > 0 => 0,
                    _ => null,
                };
                return to is { } lower && lower < now && lower >= Math.Min(0, value) && EventRun.Compare(lower, op, value) == result ? lower : null;
            case 4:
                bool held = (b.Arg(2) == 0) == result;
                return !held && b.Arg(1) != Yume2kkiGame.Profile.DebugItem ? 0 : null;
            case 5 when b.Arg(2) == 4:
                return !result && b.Arg(1) != s.NewActor ? 0 : null;
            default:
                return null;
        }
    }

    private static (int, int, int) Condition(EventCommand b) => (b.Arg(0), b.Arg(1), b.Arg(0) == 5 ? b.Arg(3) : 0);

    private Dictionary<(int, int, int), int> Usage(Tally tally)
    {
        var usage = new Dictionary<(int, int, int), int>();
        void Note((int, int, int) condition) => usage[condition] = usage.GetValueOrDefault(condition) + 1;
        foreach (var group in tally.Groups)
            foreach (var entry in group.Entries.Where(e => e.Done))
            {
                if (group.Kind != GroupKind.Other)
                    foreach (var condition in Ways(entry).Ways.SelectMany(w => w.Atoms).Select(a => Condition(a.Branch)).Distinct()) Note(condition);
                else if (entry.Needs is [var need])
                    Note(need.Kind switch
                    {
                        NeedKind.Switch => (0, need.Id, 0),
                        NeedKind.Item => (4, need.Id, 0),
                        NeedKind.Skill => (5, need.Id, need.Value),
                        _ => (1, need.Id, 0),
                    });
            }
        return usage;
    }

    private bool Unlocked(Entry entry, RunState state)
    {
        var s = _scheme;
        int mark = state.Mark;
        try
        {
            switch (entry.Group)
            {
                case GroupKind.Effects:
                    return state.Switch(entry.Number);
                case GroupKind.Other:
                    return entry.Needs is [var need] && need.Kind switch
                    {
                        NeedKind.Switch => state.Switch(need.Id),
                        NeedKind.Item => state.Item(need.Id) > 0,
                        NeedKind.Skill => state.Hero(need.Id).Skills.Contains(need.Value),
                        _ => state.Variable(need.Id) >= 1,
                    };
                case GroupKind.Wallpapers when s.Walls.TryGetValue(entry.Number, out var block):
                    new EventRun(_code, state).Common(s.PuzzleEvent);
                    return Owned(state, block, entry.Number);
                case GroupKind.SoundRoom when s.Tracks.TryGetValue(entry.Number, out var track):
                    new EventRun(_code, state).Common(s.PuzzleEvent);
                    return !Locked(state, track, entry.Number, entry.Variant);
                case GroupKind.Puzzles:
                    var puzzles = new Group { Kind = GroupKind.Puzzles };
                    Puzzles(state, puzzles);
                    return puzzles.Entries.Any(e => e.Number == entry.Number && e.Done);
                case GroupKind.Worlds:
                    return Ways(entry).Ways.FirstOrDefault()?.Atoms is [var atom] && new EventRun(_code, state).Holds(atom.Branch) == atom.Want;
                default:
                    return s.Lists.Find(l => Id(l.Kind, entry.Number, l.Key) == entry.Key) is { } list &&
                           (!list.Blocks.TryGetValue(entry.Number, out var item) || !Closed(state, list, entry.Number, item));
            }
        }
        finally { state.Undo(mark); }
    }

    private Place? PlaceOf(Entry entry, RunState state)
    {
        if (entry.Group == GroupKind.Worlds && entry.Number > 0)
        {
            var visit = entry.Needs.FirstOrDefault(n => n.Kind == NeedKind.Visit && n.Branch?.Arg(0) == 5);
            if (visit != null && At(Scan.Learned.GetValueOrDefault(visit.Id)) is { } learned && learned.Map == entry.Number) return learned;
            return _code.Game.MapFiles.ContainsKey(entry.Number) ? new Place(entry.Number, -1, -1, 0) : null;
        }
        if (entry.Group == GroupKind.Effects)
            return _scheme.Pickups.TryGetValue(entry.Number, out var pickup) ? At(pickup.Effect.First) : null;
        foreach (var need in entry.Needs)
            if (PlaceOf(need, state) is { } place) return place;
        return null;
    }

    private Place? PlaceOf(Need need, RunState state) => need.Kind switch
    {
        NeedKind.Switch when need.On => At(Scan.FirstOn.GetValueOrDefault(need.Id)),
        NeedKind.Visit when need.Branch?.Arg(0) == 5 && At(Scan.Learned.GetValueOrDefault(need.Id)) is { } learned && learned.Map == need.Id => learned,
        NeedKind.Visit => _code.Game.MapFiles.ContainsKey(need.Id) ? new Place(need.Id, -1, -1, 0) : null,
        NeedKind.Item when need.On => Scan.Items.FirstOrDefault(i => i.Id == need.Id) is { } item ? At(item.First)
            : Scan.Effects.FirstOrDefault(e => e.Item == need.Id) is { } effect ? At(effect.First) : null,
        NeedKind.Effects or NeedKind.AllEffects => _scheme.EffectSwitches.FirstOrDefault(e => !state.Switch(e.Switch) && _scheme.Pickups.ContainsKey(e.Switch)) is ({ } id, _) &&
                                                   _scheme.Pickups.TryGetValue(id, out var pickup) ? At(pickup.Effect.First) : null,
        NeedKind.Variable or NeedKind.Nights when need.Branch is { } asked && Scan.FirstWrites.TryGetValue(asked.Arg(1), out var writes) =>
            At(writes.Where(w => w.Key.LeadsTo(need.Op, asked.Arg(3))).Select(w => w.Value).DefaultIfEmpty().Min()),
        _ => null,
    };

    private Place? At(CommandPlace at)
    {
        if (at.Map <= 0) return null;
        var (x, y) = Scan.Squares.TryGetValue((at.Map, at.Event), out var square) ? square : (-1, -1);
        return new Place(at.Map, x, y, at.Event);
    }

    private void CountOther(RunState state, Tally tally, Group group)
    {
        var s = _scheme;
        var counted = new HashSet<int>(s.EffectSwitches.Select(e => e.Switch));
        counted.UnionWith(s.RoutineSwitches);
        foreach (var other in tally.Groups.Where(g => g.Kind != GroupKind.Other))
            foreach (var entry in other.Entries)
                foreach (var way in Ways(entry).Ways)
                    foreach (var (branch, _) in way.Atoms)
                        if (branch.Arg(0) == 0) counted.Add(branch.Arg(1));
        var worldSkills = new HashSet<int>();
        var worldCounters = new HashSet<int>();
        foreach (var entry in s.MapEntries.Values)
            if (entry.Branch is { } branch)
            {
                if (branch.Arg(0) == 5 && branch.Arg(2) == 4) worldSkills.Add(branch.Arg(3));
                else if (branch.Arg(0) == 1) worldCounters.Add(branch.Arg(1));
            }
        foreach (var flag in Scan.Flags)
        {
            if (counted.Contains(flag.Id)) continue;
            bool hostile = Yume2kkiRules.Hostile_(flag.Name) && !flag.AskedElsewhere;
            var kind = !flag.InPlay && Scan.Whole ? OtherKind.OutOfReach : hostile ? OtherKind.Hostile
                : flag.Name.Contains("到達", StringComparison.Ordinal) ? OtherKind.PlaceReached : OtherKind.Event;
            group.Entries.Add(new Entry
            {
                Group = GroupKind.Other, Other = kind, Number = flag.Id, Name = flag.Name, Done = state.Switch(flag.Id), Wanted = flag.InPlay && !hostile,
                Needs = [new Need { Kind = NeedKind.Switch, Id = flag.Id }], Key = $"Other:switch:{flag.Id}", Place = At(flag.First),
                Unlockable = true, Lockable = true,
            });
        }
        foreach (var visit in Scan.Visits)
        {
            bool record = visit.Kind == VisitKind.Record;
            if (record ? worldSkills.Contains(visit.Id) : worldCounters.Contains(visit.Id)) continue;
            group.Entries.Add(new Entry
            {
                Group = GroupKind.Other, Other = !visit.InPlay && Scan.Whole ? OtherKind.MapOutOfReach : record ? OtherKind.MapRecorded : OtherKind.MapVisited,
                Number = visit.Map, Variant = visit.Id, Name = record ? _code.Db.Skills.GetValueOrDefault(visit.Id, "") : _code.Db.VariableName(visit.Id),
                Done = record ? state.Hero(Scan.Recorder).Skills.Contains(visit.Id) : state.Variable(visit.Id) >= 1, Wanted = visit.InPlay,
                Needs = [record ? new Need { Kind = NeedKind.Skill, Id = Scan.Recorder, Value = visit.Id } : new Need { Kind = NeedKind.Variable, Id = visit.Id, Value = 1, Op = 1 }],
                Key = $"Other:{(record ? "record" : "counter")}:{visit.Id}",
                Place = visit.Map > 0 ? new Place(visit.Map, -1, -1, 0) : null,
                Unlockable = true, Lockable = true,
            });
        }
        foreach (var item in Scan.Items)
            group.Entries.Add(new Entry
            {
                Group = GroupKind.Other, Other = item.InPlay || !Scan.Whole ? OtherKind.Item : OtherKind.OutOfReach, Number = item.Id, Name = item.Name,
                Done = state.Item(item.Id) > 0, Wanted = item.InPlay, Needs = [new Need { Kind = NeedKind.Item, Id = item.Id }],
                Key = $"Other:item:{item.Id}", Place = At(item.First), Unlockable = true, Lockable = true,
            });
        group.CountEntries();
    }

    private static readonly GroupKind[] UnlockOrder =
        [GroupKind.Effects, GroupKind.Puzzles, GroupKind.Worlds, GroupKind.Wallpapers, GroupKind.SoundRoom, GroupKind.MenuTypes, GroupKind.SoundEffects,
         GroupKind.ScreenBgm, GroupKind.Endings, GroupKind.Masks, GroupKind.List, GroupKind.Other];

    private static readonly GroupKind[] LockOrder =
        [GroupKind.Effects, GroupKind.Worlds, GroupKind.Puzzles, GroupKind.Wallpapers, GroupKind.SoundRoom, GroupKind.MenuTypes, GroupKind.SoundEffects,
         GroupKind.ScreenBgm, GroupKind.Endings, GroupKind.Masks, GroupKind.List, GroupKind.Other];

    private static List<Entry> Targets(Tally tally, GroupKind[] order, IReadOnlySet<string>? keys, bool done) =>
        [.. order.SelectMany(kind => tally.Groups.Where(g => g.Kind == kind && !g.Broken)).SelectMany(g => g.Entries)
            .Where(e => e.Done == done && (keys == null ? e.Wanted && e.Group != GroupKind.Other : keys.Contains(e.Key)))];

    public Changes Unlock(SaveCopy copy, IReadOnlySet<string>? keys, IReadOnlyDictionary<int, int>? prefer = null, CancellationToken cancel = default)
    {
        var state = copy.State;
        var before = state.Clone();
        var maker = new Maker(this, state, prefer ?? new Dictionary<int, int>(), all: keys == null);
        Tally first = Count(state, cancel), last = first;
        for (int pass = 0; pass < 3; pass++)
        {
            maker.Tally = last;
            bool any = false;
            foreach (var entry in Targets(last, UnlockOrder, keys, done: false))
            {
                cancel.ThrowIfCancellationRequested();
                any |= maker.Make(entry);
            }
            last = Count(state, cancel);
            if (!any || keys != null) break;
        }
        var (made, also) = Turned(first, last, Targets(first, UnlockOrder, keys, done: false), done: true);
        return new Changes(_code.Db, before, state, made, Targets(last, UnlockOrder, keys, done: false).Count, also);
    }

    public Changes Lock(SaveCopy copy, IReadOnlySet<string>? keys, CancellationToken cancel = default)
    {
        var state = copy.State;
        var before = state.Clone();
        var first = Count(state, cancel);
        var targets = Targets(first, LockOrder, keys, done: true);
        var maker = new Maker(this, state, new Dictionary<int, int>(), all: false) { Tally = first };
        foreach (var entry in targets)
        {
            cancel.ThrowIfCancellationRequested();
            maker.Break(entry);
        }
        var (made, also) = Turned(first, Count(state, cancel), targets, done: false);
        return new Changes(_code.Db, before, state, made, targets.Count - made, also);
    }

    private static (int Made, IReadOnlyList<string> Also) Turned(Tally before, Tally after, List<Entry> asked, bool done)
    {
        var now = new Dictionary<string, bool>();
        foreach (var entry in after.Groups.Where(g => !g.Broken).SelectMany(g => g.Entries)) now.TryAdd(entry.Key, entry.Done);
        var keys = asked.Select(e => e.Key).ToHashSet();
        var turned = before.Groups.SelectMany(g => g.Entries).Where(e => e.Done != done && now.TryGetValue(e.Key, out bool then) && then == done)
            .ToLookup(e => keys.Contains(e.Key), e => e.Key);
        return (turned[true].Count(), [.. turned[false]]);
    }

    private int BaseHp(int actor, int level)
    {
        lock (_parameters)
        {
            if (!_parameters.TryGetValue(actor, out var curve))
            {
                var actors = LcfIO.ReadArray(_code.Db.Parts.GetValueOrDefault(DbSections.Actors.Chunk));
                _parameters[actor] = curve = actors.TryGetValue(actor, out var record) ? LcfIO.Numbers<short>(record.Get(0x1F)) : [];
            }
            int levels = curve.Length / 6;
            return levels == 0 ? 1 : curve[Math.Clamp(level, 1, levels) - 1];
        }
    }
}
