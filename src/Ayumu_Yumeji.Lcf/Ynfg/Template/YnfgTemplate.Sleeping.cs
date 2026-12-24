namespace Ayumu_Yumeji.Lcf;

public sealed partial class YnfgTemplate
{
    private const int FramesInBed = 180, BeforeKeys = 5, Pinching = 8, FadingMusic = 1000;

    private static void GetIn(CommandWriter to) => to.Climb(MoveStep.Forward);

    private static void GetUp(CommandWriter to) => to.Climb(MoveStep.TurnAround, MoveStep.Forward);

    private static void Rest(CommandWriter to, NewRecords records)
    {
        GetIn(to);
        to.ReadKey(records.SharedVariable(DreamEvents.KeyPressed), GameKeys.Decision);
        GetUp(to);
    }

    private static void GoToSleep(CommandWriter to, NewRecords records, int sleep)
    {
        int pressed = records.SharedVariable(DreamEvents.KeyPressed), time = records.Variable(TimeInBed);
        GetIn(to);
        to.Wait(BeforeKeys);
        to.Set(time, 0);
        to.Loop(() =>
        {
            to.Wait(0);
            to.Raise(time, 1);
            to.If(Test.AtLeast(time, FramesInBed), () =>
            {
                to.Call(sleep);
                to.Add(Cmd.EndEvent);
            });
            to.ReadKey(pressed, GameKeys.Decision, waits: false);
            to.If(Test.Is(pressed, GameKeys.Decision), () => to.Add(Cmd.BreakLoop));
        });
        GetUp(to);
    }

    private int MakeSleeping(NewRecords records, Map bedroom, Spot dream, int walking)
    {
        var db = records.Database;
        int dreaming = KeyWakes ? records.Switch(Dreaming) : 0, waking = KeyWakes || WakingSkill.On ? records.Switch(WakingUp) : 0;
        var skill = WakingSkill.On ? MakeSkill(records, waking) : default;
        int sleep = records.CommonEvent(DreamEvents.FallAsleep, EventPage.CallOnly, 0, []);
        int wake = records.CommonEvent(DreamEvents.WakeUp, waking > 0 ? EventPage.Autorun : EventPage.CallOnly, waking, []);
        if (KeyWakes) WakeWithKey(records, dreaming, waking);
        var (unequip, grayOut, makeUsable) = GraysOutEffects ? (new EffectSystem(db).UnequipEvent(records), SharedEvent.GrayOut.Of(records), SharedEvent.MakeUsable.Of(records)) : default;
        foreach (var effect in Effects.Find(db)) EffectSwaps.Add(records, effect.Items, EffectSwaps.Made(db));

        var (to, back) = (new CommandWriter(db), new CommandWriter(db));
        to.Add(Cmd.FadeOutBgm, FadingMusic);
        to.HideScreen(CommandWriter.Mosaic);
        if (CountsNights) to.Raise(records.Variable(NightsSlept), 1);
        foreach (var number in Nightly) to.Set(records.Variable(number.Name), Operand.Random(1, number.Highest));
        if (dreaming > 0) to.Turn(dreaming, true);
        if (WakingSkill.On) Exchange(to, skill.GrayedOut, skill.Usable);
        if (makeUsable > 0) to.Call(makeUsable);
        to.Teleport(dream.Map.Id, dream.X, dream.Y);
        to.Move(MoveStep.FaceDown);
        to.Wait(Second);
        to.ShowScreen(CommandWriter.Mosaic);
        db.SetCommands(sleep, to.Commands);

        if (waking > 0) back.If(Test.On(waking), () =>
        {
            back.Move(MoveStep.FaceDown);
            back.Wait(Pinching);
            back.Turn(waking, false);
        });
        back.Add(Cmd.FadeOutBgm, FadingMusic);
        back.HideScreen(CommandWriter.Mosaic);
        if (dreaming > 0) back.Turn(dreaming, false);
        if (WakingSkill.On) Exchange(back, skill.Usable, skill.GrayedOut);
        back.Teleport(bedroom.Id, Middle, BedY);
        back.Add(Cmd.Weather, 0, 1);
        back.Tint(Bright, 0);
        back.Add(Cmd.PanScreen, 1, 0, 1, 4, 0);
        back.Move(MoveStep.FaceDown);
        back.Wait(Second);
        if (GraysOutEffects)
        {
            back.Call(unequip);
            back.Call(grayOut);
        }
        back.Call(walking);
        back.ShowScreen(CommandWriter.Mosaic);
        back.Wait(BeforeKeys);
        back.Climb(MoveStep.Forward);
        db.SetCommands(wake, back.Commands);
        return sleep;
    }

    private static void Exchange(CommandWriter write, int skill, int with)
    {
        write.Learn(skill, learns: false);
        write.Learn(with, learns: true);
    }

    private void WakeWithKey(NewRecords records, int dreaming, int waking)
    {
        int pressed = records.SharedVariable(DreamEvents.KeyPressed);
        var to = new CommandWriter(records.Database);
        to.ReadKey(pressed, Key);
        to.If(Test.Is(pressed, Key), () => to.Turn(waking, true));
        records.CommonEvent(KeyEvent, EventPage.Parallel, dreaming, to.Commands);
    }
}
