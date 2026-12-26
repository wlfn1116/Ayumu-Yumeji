namespace Ayumu_Yumeji.Lcf;

internal sealed class Killing
{
    private enum Part { Before, Hurts, Cries, Between, Fades, Rolls, Earns, Dies, Turns, Runs, After, Erases, Rest }

    private readonly record struct Step(Part Part, EventCommand[] Lines, bool Own);

    private const int BodyPause = 5, StunnedFor = 3;

    private readonly Step[] _steps;
    private readonly int _rolled, _wins = 1;
    private readonly bool? _leaves;
    private int _turned;

    private Killing(IEnumerable<Step> steps, NpcDeath death, int rolled = 0, int wins = 1, bool? leaves = null) =>
        (_steps, Death, _rolled, _wins, _leaves) = ([.. steps], death, rolled, wins, leaves);

    public Killing(Database db, EventCommand[] page, NpcMarks marks, IReadOnlySet<int> usualCalls)
    {
        var list = EventCommand.Body(page).ToArray();
        int starts = Array.FindIndex(list, c => c.Code is not (Cmd.Comment or Cmd.CommentLine));
        var whole = starts >= 0 && Test.Of(list[starts]) == Test.Pressed ? CommandPart.Of(list, starts).Then : CommandPart.Whole(list);
        EventCommand[][] steps = [.. whole.Steps(list).Select(step => Array.ConvertAll(list[step.From..step.To], c => c.Moved(-whole.Depth)))];

        MoveStep[] Route(EventCommand[] step) => step[0].Code == Cmd.MoveEvent && step[0].Arg(0) != MapEvent.Player ? [.. MoveRoute.StepsFromArgs(step[0].Args, db.Encoding)] : [];
        bool Fades(EventCommand[] step) => Array.Exists(Route(step), move => move.Code == MoveStep.LessOpaque);
        bool Pauses(EventCommand[] step) => Route(step) is { Length: > 0 } moves && Array.TrueForAll(moves, move => move.Code == MoveStep.Pause);
        bool Turns(EventCommand[] step, int id, bool on) => id > 0 && EffectParts.Switches(step[0], id, on);
        bool Provoking(EventCommand[] step) => Turns(step, marks.Hostile, on: true) || Turns(step, marks.Alarm, on: true);
        bool Erasing(EventCommand[] step) => Array.Exists(step, c => c.Code == Cmd.EraseEvent);
        int Called(EventCommand[] step) => step[0].Code == Cmd.CallEvent && step[0].Arg(0) == 0 ? step[0].Arg(1) : 0;

        Raises = steps is [var first, ..] && Turns(first, marks.Alarm, on: true) && !(steps is [_, var second] && Pauses(second));
        if (Raises) steps = steps[1..];
        Provokes = Array.Exists(steps, Provoking);
        bool erases = Array.Exists(steps, Erasing);
        int struck = Array.FindIndex(steps, step => Erasing(step) || step[0].RandomNumbers > 0 || Fades(step) || Provoking(step) || Turns(step, marks.Dead, on: true) || Turns(step, marks.Hostile, on: false));
        if (struck < 0) struck = steps.Length;
        if (!erases && !Provokes && struck > 0 && struck < steps.Length && !Fades(steps[struck]) && steps[struck - 1][0].Code == Cmd.Wait) struck--;
        int hurts = Array.FindIndex(steps[..struck], step => step[0].Animates(MapEvent.This)), cries = Array.FindLastIndex(steps[..struck], step => step[0].Code == Cmd.PlaySound);
        int runs = Provokes ? -1 : Array.FindLastIndex(steps, step => Called(step) > 0 && !usualCalls.Contains(Called(step)));

        Death = new NpcDeath { Animation = hurts < 0 ? 0 : steps[hurts][0].Arg(0), Sound = cries < 0 ? Sound.None : Sound.Of(steps[cries][0], db.Encoding), Money = 0, OneIn = 1 };
        var (made, last) = (new List<Step>(), Part.Before);
        Part? Known(int at)
        {
            var step = steps[at];
            if (at == hurts) return Part.Hurts;
            if (at == cries) return Part.Cries;
            if (at < struck) return null;
            if (step[0].Code == Cmd.EraseEvent || Provokes && at == steps.Length - 1 && Pauses(step)) return Part.Erases;
            if (last == Part.Rest) return usualCalls.Contains(Called(step)) ? Part.After : null;
            bool waits = step[0].Code is Cmd.Wait or Cmd.ProceedWithMovement;
            if (last < Part.Rolls && (Fades(step) || waits && (at == struck || made is [.., { Part: Part.Fades, Own: false }]))) return Part.Fades;
            if (step[0].RandomNumbers > 0 && !made.Exists(other => other.Part == Part.Rolls)) return Part.Rolls;
            if (step[0].Code is Cmd.Branch or Cmd.Gold && Pays(step) && !made.Exists(other => other.Part == Part.Earns)) return Part.Earns;
            if (Turns(step, marks.Dead, on: true)) return Part.Dies;
            if (Provoking(step) || Turns(step, marks.Hostile, on: false)) return Part.Turns;
            return at == runs ? Part.Runs : usualCalls.Contains(Called(step)) ? Part.After : null;
        }
        for (int at = 0; at < steps.Length; at++)
        {
            var (step, part) = (steps[at], Known(at));
            made.Add(new Step(part ?? last, step, Own: part == null));
            if (last != Part.Rest) last = part switch { Part.Hurts or Part.Cries => Part.Between, Part.Erases => Part.Rest, _ => part ?? last };
            if (part == Part.Rolls) (_rolled, _wins, Death.OneIn) = (step[0].Arg(1), Math.Min(step[0].Arg(5), step[0].Arg(6)), step[0].RandomNumbers);
            else if (part == Part.Earns) (Death.Money, Death.MoneyAnimation) = (Array.Find(step, c => c.EarnedMoney > 0)!.EarnedMoney, Array.Find(step, c => c.Animates(MapEvent.This))?.Arg(0) ?? 0);
            else if (part == Part.Runs) Death.Runs = Called(step);
            else if (part == Part.Dies) Dead = marks.Dead;
            else if (part == Part.Turns) _turned = step[0].Arg(1);
        }
        (_steps, _leaves, Kills) = ([.. made], !erases, !Provokes && (erases || Dead > 0));
    }

    public NpcDeath Death { get; }
    public int Dead { get; private init; }
    public bool Raises { get; }
    public bool Provokes { get; }
    public bool Kills { get; }

    public static Killing Plain(NewRecords records) =>
        new([new(Part.Before, Lines(records.Database, to => to.Call(SharedEvent.Attack.Of(records))), Own: true)], new NpcDeath { Money = 0 });

    private Killing Hit(Func<Predicate<Killing>, bool> known)
    {
        bool Stays(Step step) => step.Part <= Part.Between || (step.Own ? !known(other => other.Holds(step)) : step.Part == Part.After);
        Step[] steps = [.. _steps.Where(step => !step.Own || Stays(step))
            .Select(step => Pays(step.Lines) ? step with { Lines = Unpaid(step.Lines, known), Own = true } : step).Where(step => step.Lines.Length > 0)];
        bool rolls = _rolled > 0 && Array.Exists(steps, step => step.Own && Stays(step) && Array.Exists(step.Lines, c => Test.Of(c)?.Variable == _rolled));
        return new(steps.Where(step => Stays(step) || rolls && step.Part == Part.Rolls).Select(step => rolls && step.Part is Part.Rolls or Part.Earns ? step with { Part = Part.Fades, Own = true } : step),
            new NpcDeath { Animation = Death.Animation, Sound = Death.Sound, Money = 0 });
    }

    private Killing Dying(Killing like) =>
        new([.. _steps.Concat(like._steps.Where(step => step.Part > Part.Between && (step.Own || step.Part != Part.After || !Has(Part.After)))).OrderBy(step => step.Part)], like.Death with { Animation = Death.Animation, Sound = Death.Sound }, like._rolled, like._wins, like._leaves)
        {
            Dead = like.Dead, _turned = like._turned,
        };

    private bool Holds(Step own) => Array.Exists(_steps, step => step.Own && step.Lines.Length == own.Lines.Length && CommandEdit.StandsAt(step.Lines, 0, own.Lines));

    public Killing Usual() =>
        new(_steps.Where(step => step.Lines[0].Code != Cmd.Comment && (step.Part <= Part.Between || !step.Own && step.Part is not (Part.Dies or Part.Turns or Part.Runs))), Death with { Runs = 0 }, _rolled, _wins, _leaves);

    private bool Has(Part part) => Array.Exists(_steps, step => step.Part == part && !step.Own);

    private EventCommand[] Own(Part part) => Array.Find(_steps, step => step.Part == part && !step.Own).Lines ?? [];

    private static EventCommand[] Lines(Database db, Action<CommandWriter> write)
    {
        var to = new CommandWriter(db);
        write(to);
        return to.Lines;
    }

    private EventCommand[] Write(Func<Part, EventCommand[]?> change)
    {
        var (lines, written) = (new List<EventCommand>(), new HashSet<Part>());
        var missing = new Queue<(Part Part, EventCommand[] Lines)>(Enum.GetValues<Part>().Where(part => !Has(part)).Select(part => (part, change(part) ?? [])));
        foreach (var step in _steps)
        {
            while (missing.TryPeek(out var next) && next.Part <= step.Part) lines.AddRange(missing.Dequeue().Lines);
            if (step.Own || change(step.Part) is not { } changed) lines.AddRange(step.Lines);
            else if (written.Add(step.Part)) lines.AddRange(changed);
        }
        lines.AddRange(missing.SelectMany(part => part.Lines));
        return [.. lines];
    }

    private EventCommand[]? Struck(Database db, Part part, NpcDeath death) => part switch
    {
        Part.Hurts when death.Animation != Death.Animation =>
            death.Animation > 0 && Own(part) is [var line] ? [line.With([death.Animation, .. line.Args[1..]])] : Lines(db, to => to.Animate(death.Animation, wait: false, MapEvent.This)),
        Part.Cries when death.Sound != Death.Sound => Lines(db, to => to.Play(death.Sound)),
        _ => null,
    };

    public EventCommand[] Provoke(Database db, NpcDeath death, int turns, Func<Predicate<Killing>, bool> known) => Provokes
        ? Write(part => part == Part.Turns && turns > 0 && turns != _turned ? [CommandWriter.Turns(turns, true)] : Struck(db, part, death))
        : Hit(known).Write(part => part switch
        {
            Part.Turns => turns > 0 ? [CommandWriter.Turns(turns, true)] : [],
            Part.Erases => Lines(db, to => to.Route(MapEvent.This, CommandWriter.Quickest, [.. Enumerable.Repeat(MoveStep.Pause, StunnedFor)])),
            _ => Struck(db, part, death),
        });

    public EventCommand[] Kill(NewRecords records, NpcDeath death, int dead, int hostile, Func<Predicate<Killing>, bool> known, Killing? kills)
    {
        if (Provokes) return (kills is { Kills: true } ? Hit(holds => holds(kills)).Dying(kills) : Hit(_ => false)).Kill(records, death, dead, hostile, known, null);
        var db = records.Database;
        bool pays = death.Money > 0 ? (death.Money, death.OneIn, death.MoneyAnimation) == (Death.Money, Death.OneIn, Death.MoneyAnimation) : Death.Money == 0;
        return Write(part => part switch
        {
            Part.Fades when _leaves != death.LeavesBody => Lines(db, to =>
            {
                if (death.LeavesBody) to.Wait(BodyPause);
                else to.FadeOut(MapEvent.This);
            }),
            Part.Rolls or Part.Earns when !pays => death.Money == 0 ? Unpaid(Own(Part.Earns), known) is not { Length: > 0 } left ? [] : part == Part.Earns ? left : null : part == Part.Earns ? Earn(records, death) : death.OneIn == Death.OneIn && Has(part) ? null
                : Lines(db, to => to.Set(Rolled(records), Operand.Random(1, death.OneIn))),
            Part.Dies when dead != Dead => dead > 0 ? [CommandWriter.Turns(dead, true)] : [],
            Part.Turns when hostile != _turned => hostile > 0 ? [CommandWriter.Turns(hostile, false)] : [],
            Part.Runs when death.Runs != Death.Runs => death.Runs > 0 ? Lines(db, to => to.Call(death.Runs)) : [],
            Part.Erases when _leaves != death.LeavesBody => death.LeavesBody ? [] : Lines(db, to => to.Add(Cmd.EraseEvent)),
            _ => Struck(db, part, death),
        });
    }

    private static bool Pays(EventCommand[] step) => Array.Exists(step, c => c.EarnedMoney > 0);

    private static EventCommand[] Unpaid(EventCommand[] block, Func<Predicate<Killing>, bool> known)
    {
        if (block is not [{ Code: Cmd.Branch }, ..]) return [];
        var (then, otherwise) = CommandPart.Of(block, 0);
        EventCommand[] Left(CommandPart part) => [.. part.Steps(block).Select(step => block[step.From..step.To]).SelectMany(step => Pays(step) ? Unpaid(step, known)
            : step[0].Animates(MapEvent.This) && Pays(block[part.From..part.To]) || known(other => Array.Exists(other.Own(Part.Earns), step[0].Same)) ? [] : step)];
        var (won, lost) = (Left(then), otherwise is { } part ? Left(part) : []);
        if (won.Length + lost.Length == 0) return [];
        return [.. block[..then.From], .. won, .. otherwise is { } other ? [.. block[then.To..other.From], .. lost, .. block[other.To..]] : block[then.To..]];
    }

    private int Rolled(NewRecords records) => _rolled > 0 ? _rolled : records.SharedVariable("Random number");

    private EventCommand[] Earn(NewRecords records, NpcDeath death)
    {
        var (db, block) = (records.Database, Own(Part.Earns).ToArray());
        bool rolls = death.OneIn != Death.OneIn || !Has(Part.Rolls);
        EventCommand[] Shown() => Lines(db, to => to.Animate(death.MoneyAnimation, wait: true, MapEvent.This));
        if (block is not [{ Code: Cmd.Branch } test, ..])
            return Lines(db, to => to.If(Test.Is(Rolled(records), rolls ? 1 : _wins), () =>
            {
                to.Add(Shown());
                to.Earn(death.Money);
            }));
        if (rolls) block[0] = test.With(Test.Is(Rolled(records), 1).Args(test.Arg(5) != 0));
        int gold = Array.FindIndex(block, c => c.EarnedMoney > 0), shows = Array.FindIndex(block, c => c.Animates(MapEvent.This));
        block[gold] = block[gold].With([0, 0, death.Money]);
        if (death.MoneyAnimation == Death.MoneyAnimation) return block;
        if (shows < 0) return CommandEdit.InsertAt(block, gold, block[gold].Indent, Shown());
        if (death.MoneyAnimation == 0) return [.. block[..shows], .. block[(shows + 1)..]];
        block[shows] = block[shows].With([death.MoneyAnimation, .. block[shows].Args[1..]]);
        return block;
    }
}
