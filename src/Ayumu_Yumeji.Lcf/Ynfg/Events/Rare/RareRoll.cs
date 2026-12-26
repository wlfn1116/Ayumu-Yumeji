namespace Ayumu_Yumeji.Lcf;

internal readonly record struct RareShown(int Switch, int From, int To);

internal sealed record RareRoll(int Variable, int Highest)
{
    public int Misses, Grows, Done, BetterChance;
    public Test? Better;
    public bool PerDream, Tells, HidesOnEntering;
    public List<RareShown> Shown = [];

    public static IEnumerable<(RareRoll Roll, int From, int To)> In(EventCommand[] list)
    {
        for (int i = 0; i < list.Length; i++)
            if (Rolls(list[i]) && (list[i].Arg(5), list[i].Arg(6)) is (1, > 0) && !Lucky(list, i)) yield return Read(list, i);
    }

    public static IEnumerable<(MapEvent Event, EventPage Page, RareRoll Roll)> On(Map map)
    {
        foreach (var ev in map.Events.Values)
            foreach (var page in ev.Pages)
                if (page.Trigger == EventPage.Parallel && Array.Exists(page.Commands, c => c.Code == Cmd.EraseEvent && c.Indent == 0) && In(page.Commands).ToArray() is [var (roll, _, _)] && !ev.Pages.Exists(own => roll.Shows(own.Condition) != null))
                    yield return (ev, page, roll);
    }

    public (int Switch, int From, int To)? Shows(PageCondition condition) =>
        !condition.TakesVariable && condition.Variable == Variable ? (0, condition.Value, Highest)
        : Shown.FindIndex(shown => condition.Switches.Contains(shown.Switch)) is >= 0 and var at ? (Shown[at].Switch, Shown[at].From, Shown[at].To) : null;

    public EventCommand[] Resets(Database db)
    {
        var to = new CommandWriter(db);
        to.Set(Variable, 0);
        Hide(to);
        return to.Lines;
    }

    private void Hide(CommandWriter to)
    {
        foreach (var shown in Shown) to.Turn(shown.Switch, false);
    }

    public static EventCommand[][] ResetsOn(Map map, Database db) => [.. On(map).Where(rolling => !rolling.Roll.PerDream).Select(rolling => rolling.Roll.Resets(db))];

    public EventCommand[] OnEntering(Database db)
    {
        var to = new CommandWriter(db);
        void Once()
        {
            Write(to);
            if (Misses > 0 || Tells) Tell(to, null, null);
        }
        void Unless()
        {
            if (Done > 0) to.If(Test.Off(Done), Once, PerDream ? null : () => to.Set(Variable, 0));
            else Once();
        }
        if (PerDream) to.If(Test.Is(Variable, 0), () =>
        {
            if (!HidesOnEntering) Hide(to);
            Unless();
        });
        else Unless();
        foreach (var (shown, from, upTo) in Shown)
        {
            if (!PerDream || HidesOnEntering) to.Turn(shown, false);
            to.If(Test.AtLeast(Variable, from), () =>
            {
                if (upTo < Highest) to.If(Test.AtMost(Variable, upTo), () => to.Turn(shown, true));
                else to.Turn(shown, true);
            });
        }
        to.Add(Cmd.EraseEvent);
        return to.Commands;
    }

    public EventCommand[] OnUse(Database db, EventCommand[] own, int runs)
    {
        var to = new CommandWriter(db);
        if (Done > 0)
        {
            to.Set(Variable, 0);
            to.If(Test.Off(Done), () => Write(to));
        }
        else Write(to);
        Tell(to, () =>
        {
            if (runs > 0) to.Call(runs);
        }, () => to.Add(own));
        return to.Lines;
    }

    private void Write(CommandWriter to)
    {
        void Usual() => to.Set(Variable, Operand.Random(1, Highest));
        if (Better is { } better) to.If(better, () => to.Set(Variable, Operand.Random(Highest - BetterChance + 1, Highest)), Usual);
        else Usual();
        if (Misses > 0) to.Raise(Variable, Operand.Variable(Misses));
    }

    private void Tell(CommandWriter to, Action? hit, Action? miss) => to.If(Test.AtLeast(Variable, Highest), () =>
    {
        if (Misses > 0) to.Set(Misses, 0);
        if (Tells) to.Turn(Done, true);
        hit?.Invoke();
    }, Misses == 0 && miss == null ? null : () =>
    {
        if (Misses > 0) to.Raise(Misses, Grows);
        miss?.Invoke();
    });

    private static bool Rolls(EventCommand c) => c.RandomNumbers > 0 && c.Arg(0) == 0 && c.Arg(3) == 0;

    private static bool Adds(EventCommand c, int to, int kind) => c.Code == Cmd.Variable && c.Arg(0) == 0 && c.Arg(1) == to && c.Arg(3) == 1 && c.Arg(4) == kind;

    public bool CountsMiss(EventCommand c) => Misses > 0 && Adds(c, Misses, 0);

    private static bool Alike(EventCommand a, EventCommand b) => Rolls(a) && Rolls(b) && (a.Arg(1), a.Arg(6)) == (b.Arg(1), b.Arg(6));

    private static bool Lucky(EventCommand[] list, int line) =>
        CommandPart.Holding(list, line) is (var branch, _, false) && CommandPart.Of(list, branch).Otherwise is { } other && other.In(list) is [var usual, ..] && Alike(usual, list[line]);

    private static (RareRoll Roll, int From, int To) Read(EventCommand[] list, int line)
    {
        var roll = new RareRoll(list[line].Arg(1), list[line].Arg(6));
        int from = line;
        if (CommandPart.Holding(list, line) is (var choice, _, true) && CommandPart.Of(list, choice).Then.In(list) is [var lucky, ..] && Alike(lucky, list[line]))
            (roll.Better, roll.BetterChance, from) = (Test.Of(list[choice]), lucky.RandomNumbers, choice);
        int next = CommandEdit.End(list, from), told = next;
        if (next < list.Length && Adds(list[next], roll.Variable, 1)) (roll.Misses, told) = (list[next].Arg(5), next + 1);
        roll.Grows = Array.Find(list, roll.CountsMiss)?.Arg(5) ?? 0;
        if (CommandPart.Holding(list, from) is (var unless, _, false) && Test.Of(list[unless])?.OffSwitch is > 0 and var done) (roll.Done, from) = (done, unless);
        if (CommandPart.Holding(list, from) is (var once, _, false) && Test.Of(list[once])?.Exactly == (roll.Variable, 0)) (roll.PerDream, from) = (true, once);
        for (int i = 0; i < list.Length; i++)
        {
            if (list[i] is not { Code: Cmd.Switch } turned || !EffectParts.Switches(turned, turned.Arg(1), on: true)) continue;
            roll.Tells |= turned.Arg(1) == roll.Done;
            int least = 0, most = roll.Highest;
            for (int at = i; CommandPart.Holding(list, at) is (var branch, _, false); at = branch)
                if (Test.Of(list[branch]) is { } test && test.Variable == roll.Variable) (least, most) = (test.Least?.Value ?? least, test.Most?.Value ?? most);
            if (least > 0 && turned.Arg(1) != roll.Done) roll.Shown.Add(new(turned.Arg(1), least, most));
        }
        roll.HidesOnEntering = roll.PerDream && Array.Exists(list, c => c.Indent == 0 && roll.Shown.Exists(shown => EffectParts.Switches(c, shown.Switch, on: false)));
        return (roll, from, Math.Max(told, CommandEdit.End(list, from)));
    }
}
