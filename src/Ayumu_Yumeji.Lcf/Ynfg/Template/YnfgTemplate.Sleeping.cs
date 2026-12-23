namespace Ayumu_Yumeji.Lcf;

public sealed partial class YnfgTemplate
{
    private const int FramesInBed = 180, BeforeKeys = 5;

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

    private int MakeSleeping(NewRecords records, Map bedroom, Spot dream)
    {
        var db = records.Database;
        int dreaming = KeyWakes ? records.Switch(Dreaming) : 0, waking = KeyWakes || WakingSkill.On ? records.Switch(WakingUp) : 0;
        var skill = WakingSkill.On ? MakeSkill(records, waking) : default;
        int sleep = records.CommonEvent(DreamEvents.FallAsleep, EventPage.CallOnly, 0, []);
        int wake = records.CommonEvent(DreamEvents.WakeUp, waking > 0 ? EventPage.Autorun : EventPage.CallOnly, waking, []);
        if (KeyWakes) WakeWithKey(records, dreaming, waking);
        int unequip = EffectsAre == EffectsAwake.Kept ? 0 : new EffectSystem(db).UnequipEvent(records);
        int grayOut = EffectsAre == EffectsAwake.GrayedOut ? SharedEvent.GrayOut.Of(records) : 0, makeUsable = grayOut > 0 ? SharedEvent.MakeUsable.Of(records) : 0;
        int lose = EffectsAre == EffectsAwake.Lost ? EveryEffect.Losing(records) : 0;
        foreach (var effect in Effects.Find(db)) EffectSwaps.Add(records, effect.Items, EffectSwaps.Made(db));

        var (to, back) = (new CommandWriter(db), new CommandWriter(db));
        to.HideScreen();
        if (CountsNights) to.Raise(records.Variable(NightsSlept), 1);
        foreach (var number in Nightly) to.Set(records.Variable(number.Name), Operand.Random(1, number.Highest));
        if (dreaming > 0) to.Turn(dreaming, true);
        if (WakingSkill.On) Exchange(to, skill.GrayedOut, skill.Usable);
        if (makeUsable > 0) to.Call(makeUsable);
        to.Teleport(dream.Map.Id, dream.X, dream.Y);
        to.Move(MoveStep.FaceDown);
        to.ShowScreen();
        db.SetCommands(sleep, to.Commands);

        if (waking > 0) back.Turn(waking, false);
        back.HideScreen();
        if (dreaming > 0) back.Turn(dreaming, false);
        if (WakingSkill.On) Exchange(back, skill.Usable, skill.GrayedOut);
        foreach (int called in (ReadOnlySpan<int>)[unequip, grayOut, lose])
            if (called > 0) back.Call(called);
        back.Teleport(bedroom.Id, Middle, BedY);
        back.Move(MoveStep.FaceDown);
        back.ShowScreen();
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
