namespace Ayumu_Yumeji.Lcf;

public sealed class RarePage
{
    private EventCommand[] _before = [], _after = [];
    private RarePage? _around;

    internal RarePage(MapEvent ev, EventPage page)
    {
        (Event, Page, Condition, Own) = (ev, page, page.Condition, page.Commands);
        To = EventCommand.Body(Own).Count;
    }

    internal RarePage(MapEvent ev, EventPage page, RareRoll roll) : this(ev, page)
    {
        On = false;
        if (roll.Shows(Condition) is not var (shown, from, to)) return;
        (On, Roll, Switch, Shows) = (true, roll, shown, (from, to));
        Condition = Condition.Without(shown > 0 ? Test.On(shown) : Test.AtLeast(roll.Variable, from));
        for (int i = 0; roll is { Done: > 0, Tells: false } && i < Own.Length && Own[i].Code == Cmd.Switch; i++)
        {
            if (!EffectParts.Switches(Own[i], roll.Done, on: true)) continue;
            (Ends, From, To, Own) = (true, i, To - 1, [.. Own[..i], .. Own[(i + 1)..]]);
            return;
        }
    }

    public MapEvent Event { get; }
    public EventPage Page { get; }
    public PageCondition Condition { get; }
    public bool On { get; set; } = true;
    public int Weight { get; set; } = 1;

    internal RareRoll? Roll { get; private init; }
    internal int Switch { get; }
    internal (int From, int To) Shows { get; }
    internal bool Ends { get; }
    internal int Runs { get; private init; }
    internal EventCommand[] Own { get; private init; }
    internal int From { get; private init; }
    internal int To { get; private init; }

    internal RarePage Now(RareRoll? shownBy)
    {
        var now = shownBy != null ? new RarePage(Event, Page, shownBy) : Roll != null ? Answering(Event, Page).First(AnswersLike) : new RarePage(Event, Page);
        (now.On, now.Weight) = (On, Weight);
        return now;
    }

    internal bool AnswersLike(RarePage other) => Roll is { } roll && other.Roll is { } its && Runs == other.Runs && its with { Shown = roll.Shown } == roll;

    internal EventCommand[] Whole(EventCommand[] own) => _around == null ? own : _around.Whole(_around.Answer(own));

    internal bool AnswersWithAll => To == EventCommand.Body(Own).Count && Array.TrueForAll(Own[..From], c => c.Code == Cmd.Switch);

    internal EventCommand[] Answer(EventCommand[] with)
    {
        int first = with.Zip(Own[..From]).TakeWhile(pair => pair.First.Same(pair.Second)).Count();
        return [.. with[..first], .. _before, .. EventCommand.Body(with)[first..].Select(c => c.Moved(1)), .. _after];
    }

    internal static IEnumerable<RarePage> Answering(MapEvent ev, EventPage page)
    {
        for (var found = Answering(ev, page, page.Commands, null); found != null; found = found.AnswersWithAll ? Answering(ev, page, found.Own, found) : null) yield return found;
    }

    private static RarePage? Answering(MapEvent ev, EventPage page, EventCommand[] list, RarePage? around)
    {
        foreach (var (roll, from, to) in RareRoll.In(list))
        {
            if (list[from].Indent > 0 || roll.PerDream) continue;
            int told = Array.FindIndex(list, to, c => c.Indent == 0 && Test.Of(c) == Test.AtLeast(roll.Variable, roll.Highest));
            if (told < 0 || CommandPart.Of(list, told) is not (var then, { } otherwise)) continue;
            int start = roll.Done > 0 && from > 0 && list[from - 1].SetsVariableToNumber && list[from - 1].Arg(1) == roll.Variable ? from - 1 : from;
            int inside = otherwise.From + (otherwise.In(list) is [var first, ..] && roll.CountsMiss(first) ? 1 : 0);
            var own = list[inside..otherwise.To];
            return new(ev, page)
            {
                _before = list[start..inside], _after = list[otherwise.To..], _around = around,
                Roll = roll, Runs = Array.Find(then.In(list).ToArray(), c => c.Code == Cmd.CallEvent && c.Arg(0) == 0)?.Arg(1) ?? 0,
                Own = [.. list[..start], .. own.Select(c => c.Moved(-1)), .. list[CommandEdit.End(list, told)..]], From = start, To = start + own.Length,
            };
        }
        return null;
    }
}
