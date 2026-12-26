using System.Text;

namespace Ayumu_Yumeji.Lcf;

internal sealed class Watcher
{
    private const int ScreenWidth = 320, ScreenHeight = 240;

    public required MapEvent Event { get; init; }
    public required EventPage Page { get; init; }
    public required int Chases { get; init; }
    public required int Seen { get; init; }
    public int Owner { get; private set; }
    public int Distance { get; private set; }
    public int Near { get; private set; }
    public ChaseNotices Notices { get; private set; }
    public bool Facing { get; private set; }
    public bool Keeps { get; private set; }
    public Sound Noticing { get; private set; } = Sound.None;
    public (int Switch, bool On)[] Guards { get; private set; } = [];
    public List<Test> Ends { get; } = [];

    public static string NameFor(int ev) => $"Watch for {MapEvent.DefaultName(ev)}";

    public static Watcher? In(Map map, MapEvent ev, Encoding encoding)
    {
        foreach (var page in ev.Pages)
        {
            if (page.Trigger != EventPage.Parallel || Array.FindIndex(page.Commands, c => c.Code == Cmd.Loop && c.Indent == 0) is not (>= 0 and var loop)) continue;
            var (before, body) = (page.Commands[..loop], page.Commands[(loop + 1)..CommandEdit.End(page.Commands, loop)]);
            int chases = before.Where(c => c.TurnsOff).Select(c => c.Arg(1)).FirstOrDefault(id => Array.Exists(body, c => EffectParts.Switches(c, id, on: true)));
            if (chases == 0 || Array.Find(body, c => c.SetsVariableToNumber) is not { } seen || seen.Arg(5) != 1) continue;
            var watcher = new Watcher { Event = ev, Page = page, Chases = chases, Seen = seen.Arg(1) };
            watcher.Read(loop, encoding);
            watcher.Guards = [.. before.Where(c => c.Code == Cmd.Switch && !c.Toggles && watcher.Ends.Contains(Test.Off(c.Arg(1)))).GroupBy(c => c.Arg(1), (id, turns) => (id, !turns.Last().TurnsOff))];
            if (watcher.Owner == 0)
                watcher.Owner = (map.Events.Values.FirstOrDefault(other => NameFor(other.Id) == ev.Name) ?? map.Events.Values.FirstOrDefault(other => other.Pages.Exists(own => own.Condition.Switches.Contains(chases))))?.Id ?? 0;
            return watcher;
        }
        return null;
    }

    private void Read(int loop, Encoding encoding)
    {
        var list = Page.Commands;
        bool Loses(int branch) => CommandPart.Of(list, branch).Then.In(list) is [var first, ..] && first.SetsVariableToNumber && first.Arg(1) == Seen && first.Arg(5) == 0;
        int end = CommandEdit.End(list, loop);
        if (Array.Find(list[loop..end], c => c.ReadsPlace > 0) is { } place) (Distance, Keeps) = (place.Arg(1), place.Indent > 1);
        for (int i = loop + 1; i < end; i++)
        {
            var c = list[i];
            if (c.ReadsPlace is > 0 and var ev && c.Arg(1) == Distance)
            {
                if (ev != MapEvent.Player) Owner = ev;
                if (c.Arg(6) is Operand.ScreenX or Operand.ScreenY) Notices = ChaseNotices.OnScreen;
            }
            else if (EffectParts.Switches(c, Chases, on: true) && i + 1 < end && list[i + 1] is { Code: Cmd.PlaySound } heard) Noticing = Sound.Of(heard, encoding);
            else if (Test.Of(c) is { } test)
                if (test.Turned > 0) (Facing, Owner) = (true, test.Turned);
                else if (Loses(i) && test.Variable != 0 && test.Variable == Distance)
                {
                    if (test.Under < 0) (Notices, Near) = (ChaseNotices.Near, -test.Under);
                }
                else if (c.Indent == 1 && Loses(i)) Ends.Add(test);
        }
    }

    public static EventCommand[] Write(NewRecords records, Map map, int ev, Chase chase, Test? stops, EventCommand[] first, NpcMarks marks, List<Test> ends, Watcher? known)
    {
        var to = new CommandWriter(records.Database);
        int seen = known?.Seen ?? records.SharedVariable("Player noticed");
        int distance = chase is { Notices: ChaseNotices.Always, Facing: false } ? 0 : known is { Distance: > 0 } ? known.Distance : records.SharedVariable("Distance to the player");
        void Lost() => to.Set(seen, 0);
        void Look()
        {
            if (chase.Facing || chase.Notices == ChaseNotices.Near)
            {
                Along(Operand.MapX, map.Width, map.LoopsHorizontally, EventPage.Left, EventPage.Right);
                Along(Operand.MapY, map.Height, map.LoopsVertically, EventPage.Up, EventPage.Down);
            }
            if (chase.Notices != ChaseNotices.OnScreen) return;
            foreach (var (at, size) in (ReadOnlySpan<(int, int)>)[(Operand.ScreenX, ScreenWidth), (Operand.ScreenY, ScreenHeight)])
            {
                to.Set(distance, Operand.Of(ev, at));
                Within(0, size);
            }
        }
        void Along(int at, int length, bool loops, int back, int ahead)
        {
            to.Set(distance, Operand.Of(MapEvent.Player, at));
            to.Lower(distance, Operand.Of(ev, at));
            if (loops)
            {
                to.If(Test.Above(distance, length / 2), () => to.Lower(distance, length));
                to.If(Test.Below(distance, -(length / 2)), () => to.Raise(distance, length));
            }
            if (chase.Notices == ChaseNotices.Near) Within(-chase.Distance, chase.Distance);
            if (!chase.Facing) return;
            void Turned()
            {
                to.If(Test.Faces(ev, back), () => to.If(Test.AtLeast(distance, 0), Lost));
                to.If(Test.Faces(ev, ahead), () => to.If(Test.AtMost(distance, 0), Lost));
            }
            if (chase.Keeps) Turned();
            else to.If(Test.Off(marks.Chases), Turned);
        }
        void Within(int from, int upTo)
        {
            to.If(Test.Below(distance, from), Lost);
            to.If(Test.Above(distance, upTo), Lost);
        }

        to.Turn(marks.Chases, false);
        to.Add(first);
        to.Loop(() =>
        {
            to.Set(seen, 1);
            if (distance > 0 && chase.Keeps) to.If(Test.Off(marks.Chases), Look);
            else if (distance > 0) Look();
            foreach (var end in ends) to.If(end, Lost);
            if (stops is { } stopped && !ends.Contains(stopped)) to.If(stopped, Lost);
            to.If(Test.Is(seen, 0), () => to.Turn(marks.Chases, false), () => to.If(Test.Off(marks.Chases), () =>
            {
                to.Turn(marks.Chases, true);
                to.Play(chase.Noticing);
            }));
            to.Wait(1);
        });
        return to.Commands;
    }
}
