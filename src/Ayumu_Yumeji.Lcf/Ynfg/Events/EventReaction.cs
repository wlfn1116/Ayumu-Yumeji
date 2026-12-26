namespace Ayumu_Yumeji.Lcf;

public enum ReactionKind { RunAway, ComeCloser, StandStill, LetThrough, ChangeLook, Disappear, RunEvent, OnlyThere, OnlyWork }

public sealed class EventReaction(Map map, MapEvent ev, EventPage at)
{
    private const int ThickestWall = 10;
    private static readonly (int Direction, int X, int Y)[] Sides = [(EventPage.Up, 0, -1), (EventPage.Right, 1, 0), (EventPage.Down, 0, 1), (EventPage.Left, -1, 0)];

    public EventPage Page = at;
    public ReactionKind Kind;
    public Test When;
    public int Place, Runs;
    public string Graphic = "", Refusal = "";
    public Sound Refusing = Sound.None;
    public bool ShakesHead;

    public string? Problem(Database db, Test when) =>
        Kind != ReactionKind.OnlyWork && !Page.Condition.Takes(when) ? "This page's conditions have no room for another one of that kind."
        : Kind == ReactionKind.LetThrough && !Open(db, ev.X, ev.Y) && Ways(db).TrueForAll(way => way.Steps == 0) ? "The player can't stand anywhere behind this wall."
        : Kind == ReactionKind.ChangeLook && Graphic.Length == 0 ? "Pick the graphic it changes to."
        : Kind == ReactionKind.RunEvent && Runs == 0 ? "Pick the common event." : null;

    public void Make(NewRecords records)
    {
        var (db, change) = (records.Database, records.On(map.Id)!);
        var on = change.Map.Events[ev.Id];
        var page = on.Page(Page.Number)!;
        change.Edit(on);
        if (Kind == ReactionKind.OnlyThere) page.Condition = page.Condition.With(When);
        else if (Kind == ReactionKind.OnlyWork) page.Commands = Guarded(db);
        else change.Insert(on, page, Reacting(db));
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
        var reacting = (Kind == ReactionKind.Disappear ? new EventPage { Condition = Page.Condition } : Page).Needing(When);
        switch (Kind)
        {
            case ReactionKind.RunAway: reacting.MoveQuickly(EventPage.Fleeing); break;
            case ReactionKind.ComeCloser: reacting.MoveQuickly(EventPage.Approaching); break;
            case ReactionKind.StandStill: reacting.StandStill(); break;
            case ReactionKind.LetThrough: LetThrough(db, reacting); break;
            case ReactionKind.ChangeLook: (reacting.CharSet, reacting.CharIndex) = (Graphic, Place); break;
            case ReactionKind.RunEvent:
                var to = new CommandWriter(db);
                to.Call(Runs);
                reacting.Commands = to.Commands;
                break;
        }
        return reacting;
    }

    private void LetThrough(Database db, EventPage page)
    {
        var to = new CommandWriter(db);
        if (Open(db, ev.X, ev.Y)) page.Layer = page.UsesTile && !TileSet.Passable(Tiles(db)!, 0, TileId.Upper + page.CharIndex) ? EventPage.AboveCharacters : EventPage.BelowCharacters;
        else
        {
            void Walk(int steps)
            {
                to.Move([MoveStep.ThroughOn, .. Enumerable.Repeat(MoveStep.Forward, steps), MoveStep.ThroughOff]);
                to.FinishMoving();
            }
            var ways = Ways(db);
            if (ways.DistinctBy(way => way.Steps).Count() == 1) Walk(ways[0].Steps);
            else
                foreach (var (direction, steps) in ways.Where(way => way.Steps > 0)) to.If(Test.Faces(MapEvent.Player, direction), () => Walk(steps));
            (page.Trigger, page.Layer) = (EventPage.PlayerTouch, EventPage.SameLayer);
        }
        page.Commands = to.Commands;
    }

    private Chipset? Tiles(Database db) => db.Chipsets.GetValueOrDefault(map.ChipsetId);

    private bool Open(Database db, int x, int y)
    {
        var (column, line) = map.Square(x, y);
        return map.Holds(column, line) && Tiles(db) is { } chipset && TileSet.Passable(chipset, map.LowerAt(column, line), map.UpperAt(column, line));
    }

    private List<(int Direction, int Steps)> Ways(Database db)
    {
        var ways = new List<(int, int)>();
        foreach (var (direction, x, y) in Sides)
            if (Open(db, ev.X - x, ev.Y - y)) ways.Add((direction, Enumerable.Range(1, ThickestWall).FirstOrDefault(step => Open(db, ev.X + x * step, ev.Y + y * step), -1) + 1));
        return ways;
    }
}
