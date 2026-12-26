namespace Ayumu_Yumeji.Lcf;

internal sealed class NpcMaking(NewRecords records, NpcEvents all, NpcEvent npc, NpcMarks marks, bool again)
{
    private readonly Database _db = records.Database;
    private readonly List<EventPage> _order = [.. npc.Event.Pages];
    private readonly HashSet<EventPage> _kept = [];

    public EventPage[] Order => [.. _order];

    private int[] Switches(Ability ability) => again ? all.Abilities.Known(ability) : all.Abilities.Needed(records, ability);

    private void Overwrite(EventPage found, EventPage made, EventCommand[] settingOff)
    {
        var (number, condition) = (found.Number, found.Condition);
        found.PutBack(made);
        (found.Number, found.Commands) = (number, [.. settingOff, .. made.Commands]);
        if (Need.Of(made.Condition, _db.Is2003).ToHashSet().SetEquals(Need.Of(condition, _db.Is2003))) found.Condition = condition;
        _kept.Add(found);
    }

    public void Lie(NpcDeath death)
    {
        var condition = npc.Body is { } lying && lying.Condition.Switches.Contains(marks.Dead) ? lying.Condition : PageCondition.None.WithSwitch(marks.Dead);
        var body = new EventPage { Condition = condition, CharSet = death.Body, CharIndex = death.BodyPlace, AnimationType = EventPage.FixedGraphic };
        if (npc.Body != null) Overwrite(npc.Body, body, npc.Body.Commands[..all.SetsOff(npc.Body.Commands)]);
        else if (!again) _order.Add(body);
    }

    public void Finish(IEnumerable<NpcPage> units)
    {
        if (again) return;
        var gone = units.SelectMany(unit => unit.Recognized).ToHashSet();
        if (npc.Body != null && npc.Pages.Exists(page => page.Settings.Dies)) gone.Add(npc.Body);
        gone.ExceptWith(_kept);
        _order.RemoveAll(gone.Contains);
    }

    public void Make(NpcPage unit, Npc to)
    {
        EventCommand[] Answer(bool moves) => !to.Talks ? unit.Own : (again ? to.Talk : to.Talk with { Waits = false }).With(_db, unit.Own, moves);
        var usual = unit.Calm.Clone();
        usual.Commands = Answer(moves: true);
        var (page, last, settingOff) = (usual.Clone(), unit.Page, unit.SettingOff(unit.Page));
        if (to.Kind == NpcKind.Aggressive && !to.Watched) to.Chase.Make(page, _db, unit.Own, 0);
        bool moves = unit.Made && unit.Settings.Kind == NpcKind.Normal && to.Kind != NpcKind.Normal;

        void Put(NpcRole role, int key, EventPage made)
        {
            if (unit.Found(role, key) is { } found)
            {
                Overwrite(found, made, unit.SettingOff(found));
                found.Commands = [.. found.Commands.Where(c => !NpcPage.Calls([c], npc.Event.Id, found))];
                if (moves)
                {
                    _order.Remove(found);
                    _order.Insert(_order.IndexOf(last) + 1, found);
                }
                last = found;
            }
            else if (!again)
            {
                var added = made.Clone();
                added.Commands = [.. settingOff, .. made.Commands];
                _order.Insert(_order.IndexOf(last) + 1, added);
                last = added;
            }
        }
        void Strike(NpcRole role, EventPage from, bool provokes)
        {
            foreach (int armed in Switches(Ability.Kill)) Put(role, armed, Hit(unit, role, armed, from, to, provokes));
        }

        Overwrite(unit.Page, page, settingOff);
        if (to.Struck) Strike(NpcRole.Attacked, page, to.Provoked);
        if (to.Sees)
        {
            var alarmed = usual.Needing(Test.On(marks.Alarm));
            if (to.Seeing == NpcWitness.RunsAway) alarmed.MoveQuickly(EventPage.Fleeing);
            else alarmed.Stare(_db.Encoding);
            Put(NpcRole.Alarmed, 0, alarmed);
            if (to.Dies) Strike(NpcRole.AlarmedAttacked, alarmed, provokes: false);
        }
        if (to.Watched)
        {
            var chasing = usual.Needing(Test.On(marks.Chases));
            to.Chase.Make(chasing, _db, unit.Own, marks.Hostile);
            Put(NpcRole.Chasing, 0, chasing);
            if (to.Dies) Strike(NpcRole.ChasingAttacked, chasing, provokes: false);
        }
        foreach (var ability in NpcEvents.Others)
            if (to.Wants(usual, ability))
                foreach (int id in Switches(ability)) Put(NpcRole.Reacting, id, Under(usual, ability, id, Answer(moves: false), to.Kind));
    }

    private EventPage Hit(NpcPage unit, NpcRole role, int armed, EventPage usual, Npc to, bool provokes)
    {
        var page = usual.Needing(Test.On(armed));
        var (own, kills) = (unit.Killing(role, armed), to.Dies ? unit.Killing(NpcRole.ChasingAttacked, armed) : null);
        bool Known(Predicate<Killing> holds) => own == null || (provokes && kills != null ? holds(kills) : all.Habits.Known(armed, holds));
        var like = own ?? all.Habits.Killing(armed) ?? Killing.Plain(records);
        EventCommand[] strikes = provokes ? like.Provoke(_db, to.Death, to.ByAlarm ? marks.Alarm : marks.Hostile, Known) : like.Kill(records, to.Death, marks.Dead, marks.Hostile, Known, kills);
        if (like.Raises && !(provokes && to.ByAlarm)) strikes = [CommandWriter.Turns(marks.Alarm, true), .. strikes];
        var written = new CommandWriter(_db);
        if (usual.Trigger == EventPage.ActionButton) written.Add(strikes);
        else written.If(Test.Pressed, () => written.Add(strikes), () => written.Add(usual.Commands));
        page.Commands = written.Commands;
        if (to.FearsWeapons && to.Kind == NpcKind.Normal) page.MoveQuickly(EventPage.Fleeing);
        return page;
    }

    private static EventPage Under(EventPage usual, Ability ability, int id, EventCommand[] standing, NpcKind kind)
    {
        var page = usual.Needing(Test.On(id));
        if (ability == Ability.Scare) page.MoveQuickly(EventPage.Fleeing);
        else if (ability == Ability.Call) page.MoveQuickly(EventPage.Approaching);
        else if (page.Follows()) page.MoveType = EventPage.Wandering;
        if (ability == Ability.Stop)
        {
            page.StandStill();
            page.Commands = standing;
        }
        if (ability is Ability.Scare or Ability.Call || (kind != NpcKind.Normal || ability == Ability.Hide) && page.Trigger != EventPage.ActionButton)
            (page.Trigger, page.Commands) = (EventPage.ActionButton, EventCommand.Ended([]));
        return page;
    }
}
