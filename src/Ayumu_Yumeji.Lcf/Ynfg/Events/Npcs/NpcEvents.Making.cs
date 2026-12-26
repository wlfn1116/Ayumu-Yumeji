namespace Ayumu_Yumeji.Lcf;

public sealed partial class NpcEvents
{
    public void Make(IReadOnlyDictionary<(int Event, int Page), Npc> wanted, bool again = false)
    {
        bool sees = wanted.Values.Any(npc => npc.Sees);
        int alarm = Alarm == 0 && (sees || wanted.Values.Any(npc => npc.ByAlarm)) ? _records.SharedSwitch(NpcMarks.AlarmOn(Map.Id)) : Alarm;
        var made = new List<(NpcEvent Npc, NpcMarks Marks, Npc? Chaser)>();
        var resets = again ? [] : RareRoll.ResetsOn(Map, Database);
        foreach (var npc in _events.Where(npc => npc.Pages.Exists(page => wanted.ContainsKey(page.At))))
            made.Add(Make(npc, [.. npc.Pages.Where(page => page.Made || wanted.ContainsKey(page.At)).Select(page => (page, Leaving(wanted.GetValueOrDefault(page.At, page.Settings).Copy(), resets)))],
                again ? npc.Marks.Alarm : alarm, again));
        foreach (var page in made.SelectMany(one => one.Npc.Event.Pages)) page.Commands = LeavingMap.Resetting(page.Commands, Map.Id, resets);
        if (alarm > 0 && !again) Raise(alarm);
        foreach (var (npc, marks, chaser) in made)
        {
            SetOff(npc, marks.Hostile, chaser is { Kind: NpcKind.Docile, Chase.Start: ChaseStart.EventUsed } ? chaser.Chase.After : 0);
            if (chaser != null) Watch(npc, chaser, marks, again);
            else if (!again && npc.Watcher is { } watcher && watcher.Owner == npc.Event.Id && npc.Pages.Exists(page => page.Settings.Chases)) _change.Delete(watcher.Event);
        }
        if (sees && !again && !Map.Events.Values.Any(ev => ev.Pages.Exists(page => Array.Exists(page.Commands, c => EffectParts.Switches(c, alarm, on: false)))))
            Watch(Calms, EventCommand.Ended([CommandWriter.Turns(alarm, false), new EventCommand(Cmd.EraseEvent, 0, [], [])]));
        foreach (var answering in Enumerable.Reverse(_answering)) answering.Page.Commands = answering.Answer(answering.Page.Commands);
    }

    private Npc Leaving(Npc to, EventCommand[][] resets)
    {
        if (to.Chase.To.Map == Map.Id) to.Chase = to.Chase with { Resets = [.. to.Chase.Resets.Where(line => !Array.Exists(resets, reset => Array.Exists(reset, line.Same)))] };
        return to;
    }

    private static Npc? Lead(List<(NpcPage Page, Npc To)> units, Predicate<Npc> which, Setting<Npc>[] shared)
    {
        var lead = units.Where(unit => which(unit.To)).OrderBy(unit => unit.To.Equals(unit.Page.Settings)).FirstOrDefault().To;
        if (lead != null)
            foreach (var (_, to) in units.Where(unit => which(unit.To)))
                foreach (var setting in shared) setting.Take(to, lead);
        return lead;
    }

    private (NpcEvent Npc, NpcMarks Marks, Npc? Chaser) Make(NpcEvent npc, List<(NpcPage Page, Npc To)> units, int alarm, bool again)
    {
        var ev = npc.Event;
        _change.Edit(ev);
        var chaser = Lead(units, to => to.Watched, [NpcSettings.Kind, .. NpcSettings.Watching]);
        var death = Lead(units, to => to.Dies, NpcSettings.Lying);
        int Marked(bool needed, int known, string mark, bool kept = false) => !needed ? 0 : again ? known : Owned(npc, known, mark, kept);
        var marks = new NpcMarks(alarm,
            Marked(chaser != null, npc.Marks.Chases, NpcMarks.Chasing),
            Marked(chaser is { Kind: NpcKind.Docile, ByAlarm: false } || units.Exists(unit => unit.To.Watched && (unit.To.Dies || unit.To.Chase.Catch == ChaseCatch.Disappear)), npc.Marks.Hostile, NpcMarks.Angry),
            Marked(death != null && death.Death.Stays != StaysDead.ThisVisit, npc.Marks.Dead, NpcMarks.Buried,
                   kept: death != null && (death.Death.Stays, death.Death.Stays == StaysDead.ThisDream ? death.Death.Wakes : 0) == (npc.Stays, npc.Revives)));

        var making = new NpcMaking(_records, this, npc, marks, again);
        if (marks.Dead > 0) making.Lie(death!.Death);
        foreach (var (page, to) in units) making.Make(page, to);
        making.Finish(units.Select(unit => unit.Page));
        foreach (var (was, own) in new[] { (npc.Marks.Chases, marks.Chases), (npc.Marks.Hostile, marks.Hostile), (npc.Marks.Dead, marks.Dead) })
            if (was > 0 && own > 0 && was != own)
                foreach (var page in making.Order.Where(page => page.Condition.Switches.Contains(was)))
                    page.Condition = page.Condition.Without(Test.On(was)).WithSwitch(own);
        _change.Arrange(ev, making.Order);

        var stays = death?.Death.Stays ?? StaysDead.ThisVisit;
        bool dreams = marks.Dead > 0 && stays == StaysDead.ThisDream;
        if (!again && npc.Stays == StaysDead.ThisDream && (!dreams || death!.Death.Wakes != npc.Revives) && !Shared(ev, npc.Marks.Dead)) DreamEvents.StayDead(Database, npc.Marks.Dead, stays);
        if (dreams && (marks.Dead, death!.Death.Wakes) != (npc.Marks.Dead, npc.Revives)) DreamEvents.BringBackOnWaking(_records, death.Death.Wakes, marks.Dead, npc.Revives);
        return (npc, marks, chaser);
    }

    private bool Shared(MapEvent ev, int id) =>
        Watchers.Exists(watcher => watcher.Owner != ev.Id && (watcher.Chases == id || Array.Exists(watcher.Guards, guard => guard.Switch == id))) ||
        Map.Events.Values.Any(other => other != ev && other.Pages.Exists(page => page.Condition.Switches.Contains(id))) ||
        _records.Uses(DbSections.Switches, id).Any(use => use.Kind == UseKind.PageCondition && use.At.Map > 0 && use.At.Map != Map.Id);

    private int Owned(NpcEvent npc, int known, string mark, bool kept)
    {
        string name = npc.Event.On(Map) + mark;
        if (known > 0 && Database.SwitchName(known) is var has && (has == name || kept && !NpcMarks.Named(has, mark) || !Shared(npc.Event, known))) return known;
        return Database.Find(DbSections.Switches, name) is > 0 and var named && !Shared(npc.Event, named) ? named : _records.Switch(name);
    }

    private void SetOff(NpcEvent npc, int hostile, int after)
    {
        void Change(int id, Func<EventCommand[], EventCommand[]?> change)
        {
            if (Map.Events.GetValueOrDefault(id) is not { } ev) return;
            _change.Edit(ev);
            foreach (var page in ev.Pages.Where(PlayerUses)) page.Commands = change(page.Commands) ?? page.Commands;
        }
        int known = npc.Marks.Hostile;
        if (npc.After > 0 && (npc.After, known) != (after, hostile) && !Shared(npc.Event, known))
            Change(npc.After, commands => RaisedAt(commands, known) is >= 0 and var line ? [.. commands[..line], .. commands[(line + 1)..]] : null);
        if (after > 0 && hostile > 0) Change(after, commands => RaisedAt(commands, hostile) >= 0 ? null : [CommandWriter.Turns(hostile, true), .. commands]);
    }

    private void Watch(NpcEvent npc, Npc chaser, NpcMarks marks, bool again)
    {
        var known = npc.Watcher is { } watcher && watcher.Owner == npc.Event.Id ? watcher : null;
        if (known == null && again) return;
        var first = new CommandWriter(Database);
        var ends = new List<Test>();
        if (marks.Hostile > 0)
        {
            first.Turn(marks.Hostile, chaser.Kind == NpcKind.Aggressive || chaser.ByAlarm);
            ends.Add(Test.Off(marks.Hostile));
        }
        if (chaser.ByAlarm)
        {
            first.Turn(marks.Alarm, false);
            ends.Add(Test.Off(marks.Alarm));
        }
        if (marks.Dead > 0) ends.Add(Test.On(marks.Dead));
        if (chaser.To(Ability.Hide)) ends.AddRange((again ? Abilities.Known(Ability.Hide).Select(Test.On).Where(known!.Ends.Contains) : Abilities.Needed(_records, Ability.Hide).Select(Test.On)));
        var commands = Watcher.Write(_records, Map, npc.Event.Id, chaser.Chase, chaser.Chase.Stops.Of(_records, System), first.Lines, marks, ends, known);
        if (known == null) Watch(Watcher.NameFor(npc.Event.Id), commands);
        else
        {
            _change.Edit(known.Event);
            known.Page.Commands = commands;
        }
    }

    private void Watch(string name, EventCommand[] commands)
    {
        if (MapEdits.FreeSquare(Map) is not var (x, y)) return;
        var watching = _change.Add(x, y, name).Pages[0];
        (watching.Trigger, watching.Commands) = (EventPage.Parallel, commands);
    }

    private void Raise(int alarm)
    {
        int attack = SharedEvent.Attack.In(Database);
        int[] armed = Abilities.Known(Ability.Kill);
        bool Strikes(EventCommand c) => c.Code == Cmd.EraseEvent || c.Animates(MapEvent.This) || attack > 0 && c.Calls(attack);
        foreach (var ev in Map.Events.Values)
            foreach (var page in ev.Pages.FindAll(page => page.Condition.Switches.Any(armed.Contains) && Array.Exists(page.Commands, Strikes) &&
                                                          !Array.Exists(page.Commands, c => EffectParts.Switches(c, alarm, on: true))))
            {
                _change.Edit(ev);
                int first = SetsOff(page.Commands), depth = Test.Of(page.Commands[first]) == Test.Pressed ? 1 : 0;
                page.Commands = CommandEdit.InsertAt(page.Commands, first + depth, depth, [CommandWriter.Turns(alarm, true)]);
            }
    }
}
