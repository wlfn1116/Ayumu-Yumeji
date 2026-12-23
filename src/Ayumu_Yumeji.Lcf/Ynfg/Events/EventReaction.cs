namespace Ayumu_Yumeji.Lcf;

public enum ReactionKind { RunAway, ComeCloser, StandStill, ChangeLook, Disappear, RunEvent, OnlyThere, OnlyWork }

public sealed class EventReaction(Map map, MapEvent ev, EventPage page)
{
    private const int Quick = 6;

    public EventPage Page = page;
    public ReactionKind Kind;
    public Test When;
    public int Place, Runs;
    public string Graphic = "", Refusal = "";
    public Sound Refusing = Sound.None;
    public bool ShakesHead;

    public string? Problem(Test when) =>
        Kind != ReactionKind.OnlyWork && !Page.Condition.Takes(when) ? "This page's conditions have no room for another one of that kind."
        : Kind == ReactionKind.ChangeLook && Graphic.Length == 0 ? "Pick the graphic it changes to."
        : Kind == ReactionKind.RunEvent && Runs == 0 ? "Pick the common event." : null;

    public List<EventChange> Make(Database db)
    {
        var change = new MapChange(map);
        change.Edit(ev);
        if (Kind == ReactionKind.OnlyThere) Page.Condition = Page.Condition.With(When);
        else if (Kind == ReactionKind.OnlyWork) Page.Commands = Guarded(db);
        else change.Insert(ev, Page, Reacting(db));
        return change.Done();
    }

    private EventCommand[] Guarded(Database db)
    {
        var to = new CommandWriter(db);
        to.If(When, () => to.Add(Page.Commands), !ShakesHead && !Refusing.Plays && Refusal.Length == 0 ? null : () =>
        {
            if (ShakesHead) to.ShakeHead();
            to.Play(Refusing);
            to.Say(Refusal);
        });
        return to.Commands;
    }

    private EventPage Reacting(Database db)
    {
        var reacting = Kind == ReactionKind.Disappear ? new EventPage() : Page.Clone();
        reacting.Condition = Page.Condition.With(When);
        switch (Kind)
        {
            case ReactionKind.RunAway: Move(EventPage.Fleeing); break;
            case ReactionKind.ComeCloser: Move(EventPage.Approaching); break;
            case ReactionKind.StandStill: reacting.MoveType = EventPage.Still; break;
            case ReactionKind.ChangeLook: (reacting.CharSet, reacting.CharIndex) = (Graphic, Place); break;
            case ReactionKind.RunEvent:
                var to = new CommandWriter(db);
                to.Call(Runs);
                reacting.Commands = to.Commands;
                break;
        }
        return reacting;

        void Move(int how) => (reacting.MoveType, reacting.MoveFrequency) = (how, Math.Max(reacting.MoveFrequency, Quick));
    }
}
