namespace Ayumu_Yumeji.Lcf;

public enum ChaserNotices { Always, Near, OnScreen }

public enum ChaserCatch { Transfer, WakeUp, Disappear, Nothing }

public sealed class Chaser(Map map, MapEvent ev, EventPage page)
{
    private const int ScreenWidth = 320, ScreenHeight = 240, Up = 0, Right = 1, Down = 2, Left = 3, Quick = 6;

    public ChaserNotices Notices;
    public ChaserCatch Catch;
    public EventPage Page = page;
    public int Distance = 5, Speed = page.MoveSpeed, Holds, Runs, Wakes;
    public bool Facing, Keeps, OwnCommands;
    public MapEvent? After;
    public Test? Stops;
    public Sound Noticing = Sound.None, Catching = Sound.None;
    public (int Map, int X, int Y) To;

    private bool Watches => Notices != ChaserNotices.Always || Facing || After != null || Stops != null || Noticing.Plays;

    public string? Problem =>
        Watches && !Page.Condition.TakesSwitch ? "This page already needs two switches, so it can't get a third one for the chase."
        : Watches && MapEdits.FreeSquare(map) == null ? "This map has no free square for the event that watches the player."
        : Catch == ChaserCatch.Transfer && To.Map == 0 ? "Pick where the player goes."
        : Catch == ChaserCatch.WakeUp && Wakes == 0 ? "Pick the common event that wakes the player up." : null;

    public List<EventChange> Make(NewRecords records)
    {
        var db = records.Database;
        var change = new MapChange(map);
        change.Edit(ev);
        if (!Watches || MapEdits.FreeSquare(map) is not var (x, y))
        {
            Chase(Page, db, 0);
            return change.Done();
        }
        string name = $"{MapEvent.DefaultName(ev.Id)} on {map.Id:0000}";
        int chases = records.Switch($"{name} chases");
        int hostile = After != null || Catch == ChaserCatch.Disappear ? records.Switch($"{name} is hostile") : 0;
        var chasing = Page.Clone();
        chasing.Condition = Page.Condition.WithSwitch(chases);
        Chase(chasing, db, hostile);
        if (After != null)
        {
            change.Edit(After);
            foreach (var used in After.Pages.Where(used => used.Trigger < EventPage.Autorun)) used.Commands = [CommandWriter.TurnsOn(hostile), .. used.Commands];
        }
        change.Insert(ev, Page, chasing);
        var watching = change.Add(x, y, $"Watch for {MapEvent.DefaultName(ev.Id)}").Pages[0];
        (watching.Trigger, watching.Commands) = (EventPage.Parallel, Watch(records, chases, hostile));
        return change.Done();
    }

    private void Chase(EventPage page, Database db, int hostile)
    {
        var to = new CommandWriter(db);
        to.Play(Catching);
        if (Holds > 0) to.Wait(Holds);
        if (OwnCommands) to.Add(Page.Commands);
        if (Runs > 0) to.Call(Runs);
        switch (Catch)
        {
            case ChaserCatch.Transfer: to.FadeTo(To.Map, To.X, To.Y); break;
            case ChaserCatch.WakeUp: to.Call(Wakes); break;
            case ChaserCatch.Disappear:
                if (hostile > 0) to.Turn(hostile, false);
                to.Add(Cmd.EraseEvent);
                break;
        }
        (page.Trigger, page.Layer, page.MoveType, page.MoveFrequency, page.MoveSpeed, page.Commands) =
            (EventPage.EventTouch, EventPage.SameLayer, EventPage.Approaching, Math.Max(page.MoveFrequency, Quick), Speed, to.Commands);
    }

    private EventCommand[] Watch(NewRecords records, int chases, int hostile)
    {
        var to = new CommandWriter(records.Database);
        int seen = records.SharedVariable("Player noticed"), distance = Notices != ChaserNotices.Always || Facing ? records.SharedVariable("Distance to the player") : 0;
        void Lost() => to.Set(seen, 0);
        to.Turn(chases, false);
        if (hostile > 0) to.Turn(hostile, After == null);
        to.Loop(() =>
        {
            to.Set(seen, 1);
            if (distance > 0 && Keeps) to.If(Test.Off(chases), () => Look(to, distance, chases, Lost));
            else if (distance > 0) Look(to, distance, chases, Lost);
            if (hostile > 0) to.If(Test.Off(hostile), Lost);
            if (Stops is { } stops) to.If(stops, Lost);
            to.If(Test.Is(seen, 0), () => to.Turn(chases, false), () => to.If(Test.Off(chases), () =>
            {
                to.Turn(chases, true);
                to.Play(Noticing);
            }));
            to.Wait(1);
        });
        return to.Commands;
    }

    private void Look(CommandWriter to, int distance, int chases, Action lost)
    {
        void Along(int at, int length, bool loops, int back, int ahead)
        {
            to.Set(distance, Operand.Of(MapEvent.Player, at));
            to.Lower(distance, Operand.Of(ev.Id, at));
            if (loops)
            {
                to.If(Test.Above(distance, length / 2), () => to.Lower(distance, length));
                to.If(Test.Below(distance, -(length / 2)), () => to.Raise(distance, length));
            }
            if (Notices == ChaserNotices.Near) Within(to, distance, -Distance, Distance, lost);
            if (!Facing) return;
            void Turned()
            {
                to.If(Test.Faces(ev.Id, back), () => to.If(Test.AtLeast(distance, 0), lost));
                to.If(Test.Faces(ev.Id, ahead), () => to.If(Test.AtMost(distance, 0), lost));
            }
            if (Keeps) Turned();
            else to.If(Test.Off(chases), Turned);
        }
        if (Facing || Notices == ChaserNotices.Near)
        {
            Along(Operand.MapX, map.Width, map.LoopsHorizontally, Left, Right);
            Along(Operand.MapY, map.Height, map.LoopsVertically, Up, Down);
        }
        if (Notices != ChaserNotices.OnScreen) return;
        foreach (var (at, size) in (ReadOnlySpan<(int, int)>)[(Operand.ScreenX, ScreenWidth), (Operand.ScreenY, ScreenHeight)])
        {
            to.Set(distance, Operand.Of(ev.Id, at));
            Within(to, distance, 0, size, lost);
        }
    }

    private static void Within(CommandWriter to, int distance, int from, int upTo, Action lost)
    {
        to.If(Test.Below(distance, from), lost);
        to.If(Test.Above(distance, upTo), lost);
    }
}
