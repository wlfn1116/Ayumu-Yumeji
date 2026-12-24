namespace Ayumu_Yumeji.Lcf;

public enum ChaseStart { Attacked, AnyAttacked, EventUsed }

public enum ChaseNotices { Always, Near, OnScreen }

public enum ChaseCatch { Transfer, WakeUp, Disappear, Nothing }

public sealed class Chase
{
    private const int ScreenWidth = 320, ScreenHeight = 240;

    public ChaseStart Start;
    public ChaseNotices Notices;
    public ChaseCatch Catch;
    public int Distance = 5, Speed, Holds, Runs, Wakes;
    public bool Facing, Keeps, OwnCommands;
    public MapEvent? After;
    public Test? Stops;
    public Sound Noticing = Sound.None, Catching = Sound.None;
    public (int Map, int X, int Y) To;

    public bool Watches => Notices != ChaseNotices.Always || Facing || Stops != null || Noticing.Plays;

    public string? Problem =>
        Catch == ChaseCatch.Transfer && To.Map == 0 ? "Pick where the player goes."
        : Catch == ChaseCatch.WakeUp && Wakes == 0 ? DreamEvents.NoWakingUp : null;

    internal void Make(EventPage page, Database db, EventCommand[] own, int hostile)
    {
        var to = new CommandWriter(db);
        to.Play(Catching);
        if (Holds > 0) to.Wait(Holds);
        if (OwnCommands) to.Add(own);
        if (Runs > 0) to.Call(Runs);
        switch (Catch)
        {
            case ChaseCatch.Transfer: to.FadeTo(To.Map, To.X, To.Y); break;
            case ChaseCatch.WakeUp: to.Call(Wakes); break;
            case ChaseCatch.Disappear:
                if (hostile > 0) to.Turn(hostile, false);
                to.Add(Cmd.EraseEvent);
                break;
        }
        (page.Trigger, page.Layer, page.MoveSpeed, page.Commands) = (EventPage.EventTouch, EventPage.SameLayer, Speed > 0 ? Speed : page.MoveSpeed, to.Commands);
        page.MoveQuickly(EventPage.Approaching);
    }

    internal EventCommand[] Watch(NewRecords records, Map map, int ev, int chases, EventCommand[] first, List<Test> ends)
    {
        var to = new CommandWriter(records.Database);
        int seen = records.SharedVariable("Player noticed"), distance = Notices != ChaseNotices.Always || Facing ? records.SharedVariable("Distance to the player") : 0;
        void Lost() => to.Set(seen, 0);
        to.Turn(chases, false);
        to.Add(first);
        to.Loop(() =>
        {
            to.Set(seen, 1);
            if (distance > 0 && Keeps) to.If(Test.Off(chases), () => Look(to, map, ev, distance, chases, Lost));
            else if (distance > 0) Look(to, map, ev, distance, chases, Lost);
            foreach (var end in ends) to.If(end, Lost);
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

    private void Look(CommandWriter to, Map map, int ev, int distance, int chases, Action lost)
    {
        void Along(int at, int length, bool loops, int back, int ahead)
        {
            to.Set(distance, Operand.Of(MapEvent.Player, at));
            to.Lower(distance, Operand.Of(ev, at));
            if (loops)
            {
                to.If(Test.Above(distance, length / 2), () => to.Lower(distance, length));
                to.If(Test.Below(distance, -(length / 2)), () => to.Raise(distance, length));
            }
            if (Notices == ChaseNotices.Near) Within(to, distance, -Distance, Distance, lost);
            if (!Facing) return;
            void Turned()
            {
                to.If(Test.Faces(ev, back), () => to.If(Test.AtLeast(distance, 0), lost));
                to.If(Test.Faces(ev, ahead), () => to.If(Test.AtMost(distance, 0), lost));
            }
            if (Keeps) Turned();
            else to.If(Test.Off(chases), Turned);
        }
        if (Facing || Notices == ChaseNotices.Near)
        {
            Along(Operand.MapX, map.Width, map.LoopsHorizontally, EventPage.Left, EventPage.Right);
            Along(Operand.MapY, map.Height, map.LoopsVertically, EventPage.Up, EventPage.Down);
        }
        if (Notices != ChaseNotices.OnScreen) return;
        foreach (var (at, size) in (ReadOnlySpan<(int, int)>)[(Operand.ScreenX, ScreenWidth), (Operand.ScreenY, ScreenHeight)])
        {
            to.Set(distance, Operand.Of(ev, at));
            Within(to, distance, 0, size, lost);
        }
    }

    private static void Within(CommandWriter to, int distance, int from, int upTo, Action lost)
    {
        to.If(Test.Below(distance, from), lost);
        to.If(Test.Above(distance, upTo), lost);
    }
}
