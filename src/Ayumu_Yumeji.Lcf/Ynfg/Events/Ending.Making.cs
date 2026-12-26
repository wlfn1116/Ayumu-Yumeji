namespace Ayumu_Yumeji.Lcf;

public sealed partial class Ending
{
    private const int Second = 10, ScreenHeight = 240, ScreenMiddle = 160, RollingPerTenth = 3, FirstPicture = 19, FarthestJump = 2;
    private const string Seen = " seen";

    private int Jump => Enumerable.Range(1, FarthestJump).TakeWhile(far => Holds(x - far, y) && Holds(x + far, y) && Holds(x, y - far) && Holds(x, y + far)).Count();

    private bool Holds(int x, int y) => map.Square(x, y) is var (column, line) && map.Holds(column, line);

    public void Make(NewRecords records)
    {
        var change = records.On(map.Id)!;
        var ev = on == null ? change.Add(x, y, Name) : change.Map.Events[on.Id];
        var before = Page == null ? ev.Pages[0] : ev.Page(Page.Number)!;
        if (on == null && !Hidden)
        {
            Show(before);
            before.Commands = Refusing(records.Database);
        }
        var (ending, afterwards) = (before, new EventPage());
        if (on != null || Needs.Count > 0)
        {
            (ending, afterwards) = (before.Clone(), before.Clone());
            ending.Condition = Needed(records, before.Condition);
            change.Insert(ev, ev.Pages[^1], ending);
        }
        if (on == null) Show(ending);
        int seen = After == AfterEnding.Title ? 0 : records.Switch(Name + Seen);
        (ending.Trigger, ending.Commands) = (Trigger, LeavingMap.Resetting(Write(records, ending, seen), map.Id, RareRoll.ResetsOn(change.Map, records.Database)));
        if (seen > 0)
        {
            afterwards.Condition = afterwards.Condition.WithSwitch(seen);
            change.Insert(ev, ending, afterwards);
            if (Look.Length > 0) Keep(records.Database, seen, Cmd.HeroSprite, "character", to => to.Look(Look, LookPlace));
            if (Face.Length > 0) Keep(records.Database, seen, Cmd.HeroFace, "face", to => to.Face(Face, FacePlace));
        }
    }

    private void Show(EventPage page) => (page.CharSet, page.CharIndex, page.Layer) = (Graphic, Place, EventPage.SameLayer);

    private EventCommand[] Refusing(Database db)
    {
        var to = new CommandWriter(db);
        to.ShakeHead();
        to.Say(Refusal);
        return to.Commands;
    }

    private PageCondition Needed(NewRecords records, PageCondition condition)
    {
        var all = condition;
        foreach (var need in Needs)
        {
            if (!all.Takes(need)) return condition.WithSwitch(Watch(records));
            all = all.With(need);
        }
        return all;
    }

    private int Watch(NewRecords records)
    {
        string name = $"{Name} possible";
        int possible = records.Switch(name);
        var to = new CommandWriter(records.Database);
        to.TurnWhile(possible, [.. Needs]);
        to.Wait(Second);
        records.CommonEvent(name, EventPage.Parallel, 0, to.Commands);
        return possible;
    }

    private EventCommand[] Write(NewRecords records, EventPage page, int seen)
    {
        var to = new CommandWriter(records.Database);
        if (Scene == EndingScene.Door)
        {
            to.OpenDoor();
            to.Climb(MoveStep.Forward);
        }
        if (Scene == EndingScene.Jump)
        {
            to.Climb(MoveStep.Forward);
            to.Wait(Second);
            to.Route(MapEvent.Player, CommandWriter.Quickest, skips: true, [MoveStep.ThroughOn, MoveStep.Jump, .. Enumerable.Repeat(JumpsTo, Jump), MoveStep.Land, MoveStep.ThroughOff]);
        }
        if (Scene != EndingScene.Own) to.Tint(CommandWriter.Dark, Second);
        Written = (page.Number, to.Count);
        to.Note("What happens in the ending goes here.");
        to.Tint(CommandWriter.Dark, Second);
        if (Music.Plays)
        {
            if (seen > 0) to.Add(Cmd.MemorizeBgm);
            to.PlayMusic(Music);
        }
        Roll(to, records);
        if (seen > 0) GoOn(to, records, seen);
        else
        {
            to.Add(Cmd.FadeOutBgm, 2000);
            to.Wait(2 * Second);
            to.Add(Cmd.ReturnToTitle);
        }
        return to.Commands;
    }

    private void Roll(CommandWriter to, NewRecords records)
    {
        if (Credits.Count == 0) return;
        int[] numbers = records.FreePictures(FirstPicture, count: 2);
        foreach (var (i, (name, height)) in Credits.Index())
        {
            to.ShowPicture(numbers[i % 2], name, ScreenMiddle, ScreenHeight + height / 2);
            to.MovePicture(numbers[i % 2], ScreenMiddle, -height / 2, (ScreenHeight + height) / RollingPerTenth);
            to.Wait(height / RollingPerTenth);
        }
        to.Wait(ScreenHeight / RollingPerTenth);
        foreach (int number in numbers.Take(Credits.Count)) to.Add(Cmd.ErasePicture, number);
    }

    private void GoOn(CommandWriter to, NewRecords records, int seen)
    {
        to.Turn(seen, true);
        if (Music.Plays) to.Add(Cmd.PlayMemorizedBgm);
        if (After == AfterEnding.WakeUp) to.Call(Wakes);
        if (After == AfterEnding.Transfer) to.Teleport(To.Map, To.X, To.Y);
        var effects = new EffectSystem(records.Database);
        if (LosesEffects || (Look.Length > 0 || Face.Length > 0) && effects.Effects.Count > 0)
        {
            to.Call(effects.UnequipEvent(records));
            if (LosesEffects) to.Call(effects.LoseEvent(records));
            to.FinishMoving();
        }
        if (Look.Length > 0) to.Look(Look, LookPlace);
        if (Face.Length > 0) to.Face(Face, FacePlace);
        if (After == AfterEnding.Here && Scene == EndingScene.Door) to.Climb(MoveStep.TurnAround, MoveStep.Forward);
        if (After == AfterEnding.Here && Scene == EndingScene.Jump) to.Climb([MoveStep.TurnAround, MoveStep.Forward, .. Enumerable.Repeat(MoveStep.Forward, Jump)]);
        to.Tint(CommandWriter.Bright, Second);
    }

    private static void Keep(Database db, int seen, int code, string what, Action<CommandWriter> change)
    {
        var own = EffectLook.Own(db, what);
        bool Restores(EventCommand c) => c.Code == code && c.Arg(0) == db.Leader && (c.Text(db.Encoding), c.Arg(1)) == own;
        bool Earlier(EventCommand[] list, int line) => Test.Of(list[line])?.OnSwitch > 0 && list.ElementAtOrDefault(line + 1)?.Code == code;
        var keep = new CommandWriter(db);
        keep.If(Test.On(seen), () => change(keep));
        for (int id = db.Count(DbSections.CommonEvents); id > 0; id--)
        {
            var list = db.Commands(id);
            if (!Array.Exists(list, Restores)) continue;
            var kept = new List<EventCommand>();
            for (int i = 0, next; i < list.Length; i = next)
            {
                next = i + 1;
                if (Restores(list[i]))
                    while (next < list.Length && Earlier(list, next)) next = CommandEdit.End(list, next);
                kept.AddRange(list[i..next]);
                if (Restores(list[i])) kept.AddRange(keep.Lines.Select(c => c.Moved(list[i].Indent)));
            }
            db.SetCommands(id, [.. kept]);
        }
    }
}
