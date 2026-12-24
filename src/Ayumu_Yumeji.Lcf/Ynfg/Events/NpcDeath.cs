namespace Ayumu_Yumeji.Lcf;

public enum StaysDead { ThisVisit, ThisDream, ForGood }

public sealed record NpcDeath
{
    private const int UsualMoney = 100, UsualOdds = 8, BodyPause = 5;

    private int _armed, _rolled;
    private bool _waits;
    private Sound _rings = Sound.None;
    private EventCommand[] _before = [], _between = [], _after = [];

    public int Animation, Runs, Money = UsualMoney, OneIn = UsualOdds, MoneyAnimation, Wakes, BodyPlace;
    public string Body = "";
    public Sound Sound = Sound.None;
    public StaysDead Stays;

    public string? Problem => Stays == StaysDead.ThisDream && Wakes == 0 ? DreamEvents.NoWakingUp : null;

    private bool LeavesBody => Stays != StaysDead.ThisVisit && Body.Length > 0;

    internal static string SwitchName(string npc) => $"{npc} is dead";

    internal static NpcDeath Like(Database db, int armed, EventCommand[] killing)
    {
        var steps = new List<EventCommand[]>();
        for (int i = 0, next; i < killing.Length && killing[i].Code != Cmd.EraseEvent; i = next)
        {
            next = CommandEdit.End(killing, i);
            if (killing[i].Code != Cmd.Comment) steps.Add(killing[i..next]);
        }
        var death = new NpcDeath { Money = 0 };
        int fades = steps.FindIndex(step => step[0].Code == Cmd.MoveEvent && MoveRoute.StepsFromArgs(step[0].Args, db.Encoding).Exists(move => move.Code == MoveStep.LessOpaque));
        if (fades < 0) fades = steps.Count;
        int hurts = steps.FindIndex(0, fades, step => step[0].Animates(MapEvent.This)), screams = steps.FindLastIndex(Math.Max(0, fades - 1), fades, step => step[0].Code == Cmd.PlaySound);
        if (hurts >= 0) (death.Animation, death._waits) = (steps[hurts][0].Arg(0), steps[hurts][0].Arg(2) != 0);
        if (screams >= 0) death.Sound = Sound.Of(steps[screams][0], db.Encoding);
        foreach (var step in steps.Skip(fades))
            if (step[0].RandomNumbers > 0) (death.OneIn, death._rolled) = (step[0].RandomNumbers, step[0].Arg(1));
            else if (Array.Find(step, c => c.Code == Cmd.Gold) is { } earned)
            {
                (death.Money, death.MoneyAnimation) = (earned.Arg(2), Array.Find(step, c => c.Animates(MapEvent.This))?.Arg(0) ?? 0);
                if (Array.Find(step, c => c.Code == Cmd.PlaySound) is { } rings) death._rings = Sound.Of(rings, db.Encoding);
            }
        if (steps is [[var first], ..] && first.Calls(SharedEvent.Attack.In(db))) return death;
        EventCommand[] Kept(int from, int to) => [.. steps.Index().Where(step => step.Index >= from && step.Index < to && step.Index != hurts && step.Index != screams).SelectMany(step => step.Item)];
        int struck = hurts >= 0 ? hurts : screams >= 0 ? screams : fades;
        (death._armed, death._before, death._between) = (armed, Kept(0, struck), Kept(struck, fades));
        death._after = [.. steps.Skip(fades).Where(step => step[0].Code == Cmd.CallEvent).SelectMany(step => step)];
        return death;
    }

    internal int Switch(NewRecords records, MapChange change, MapEvent ev, string npc)
    {
        if (Stays == StaysDead.ThisVisit) return 0;
        int dead = records.SharedSwitch(SwitchName(npc));
        if (!ev.Pages.Exists(page => page.Condition.Switches.Contains(dead)))
            change.Insert(ev, ev.Pages[^1], new EventPage { Condition = PageCondition.None.WithSwitch(dead), CharSet = Body, CharIndex = BodyPlace, AnimationType = EventPage.FixedGraphic });
        if (Stays == StaysDead.ThisDream) DreamEvents.BringBackOnWaking(records, Wakes, dead);
        return dead;
    }

    internal void Hit(NewRecords records, CommandWriter to, int armed)
    {
        if (armed == _armed) to.Add(_before);
        else to.Call(SharedEvent.Attack.Of(records));
        to.Animate(Animation, _waits, MapEvent.This);
        to.Play(Sound);
        if (armed == _armed) to.Add(_between);
    }

    internal void End(CommandWriter to, int armed)
    {
        if (armed == _armed) to.Add(_after);
    }

    internal void Die(NewRecords records, CommandWriter to, int armed, int dead, int hostile)
    {
        Hit(records, to, armed);
        if (LeavesBody) to.Wait(BodyPause);
        else to.FadeOut(MapEvent.This);
        if (Money > 0)
        {
            int rolled = _rolled > 0 ? _rolled : records.SharedVariable("Random number");
            to.Set(rolled, Operand.Random(1, OneIn));
            to.If(Test.Is(rolled, 1), () =>
            {
                to.Play(_rings);
                to.Animate(MoneyAnimation, wait: true, MapEvent.This);
                to.Earn(Money);
            });
        }
        if (dead > 0) to.Turn(dead, true);
        if (hostile > 0) to.Turn(hostile, false);
        if (Runs > 0) to.Call(Runs);
        End(to, armed);
        if (!LeavesBody) to.Add(Cmd.EraseEvent);
    }
}
