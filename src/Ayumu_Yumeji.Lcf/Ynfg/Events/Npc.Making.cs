namespace Ayumu_Yumeji.Lcf;

public sealed partial class Npc
{
    private const int StunnedFor = 3;

    private readonly record struct Making(NewRecords Records, MapChange Change, int Alarm);

    private readonly record struct Marks(int Dead, int Chases, int Hostile);

    public List<EventChange> Make(NewRecords records)
    {
        var making = new Making(records, new MapChange(_map), Sees || ByAlarm ? records.SharedSwitch(Alarm) : _alarm);
        foreach (var (ev, pages) in _usual)
            if (pages.FindAll(Fits) is { Count: > 0 } usual) Make(making, ev, usual);
        if (making.Alarm > 0) Raise(making);
        if (Sees && !_map.Events.Values.Any(ev => ev.Pages.Exists(page => Array.Exists(page.Commands, c => EffectParts.Switches(c, making.Alarm, on: false)))))
            Watch(making, "Calm NPCs down", [CommandWriter.Turns(making.Alarm, false), new EventCommand(Cmd.EraseEvent, 0, [], [])]);
        return making.Change.Done();
    }

    private void Make(Making making, MapEvent ev, List<EventPage> pages)
    {
        var (records, change, alarm) = making;
        string name = ev.On(_map);
        change.Edit(ev);
        var marks = new Marks(
            Dies ? Death.Switch(records, change, ev, name) : 0,
            Watched ? records.Switch(Chasing(ev)) : 0,
            Watched && (Kind == NpcKind.Docile && !ByAlarm || Dies || Chase.Catch == ChaseCatch.Disappear) ? records.Switch($"{name} is hostile") : 0);
        foreach (var page in pages) AddPages(making, ev, page, marks);
        if (Kind == NpcKind.Docile && Chase is { Start: ChaseStart.EventUsed, After: { } after })
        {
            change.Edit(after);
            foreach (var used in after.Pages.Where(used => used.Trigger < EventPage.Autorun)) used.Commands = [CommandWriter.Turns(marks.Hostile, true), .. used.Commands];
        }
        if (!Watched) return;
        var first = new CommandWriter(_db);
        var ends = new List<Test>();
        if (marks.Hostile > 0)
        {
            first.Turn(marks.Hostile, Kind == NpcKind.Aggressive || ByAlarm);
            ends.Add(Test.Off(marks.Hostile));
        }
        if (ByAlarm)
        {
            first.Turn(alarm, false);
            ends.Add(Test.Off(alarm));
        }
        if (marks.Dead > 0) ends.Add(Test.On(marks.Dead));
        if (To.Contains(Ability.Hide)) ends.AddRange(_abilities.Needed(records, Ability.Hide).Select(Test.On));
        Watch(making, $"Watch for {MapEvent.DefaultName(ev.Id)}", Chase.Watch(records, _map, ev.Id, marks.Chases, first.Lines, ends));
    }

    private void Watch(Making making, string name, EventCommand[] commands)
    {
        if (MapEdits.FreeSquare(_map) is not var (x, y)) return;
        var watching = making.Change.Add(x, y, name).Pages[0];
        (watching.Trigger, watching.Commands) = (EventPage.Parallel, EventCommand.Ended(commands));
    }

    private void AddPages(Making making, MapEvent ev, EventPage page, Marks marks)
    {
        var (records, change, alarm) = making;
        var own = page.Commands;
        EventCommand[] Answer(bool moves) => Talks && Talk.Any ? Talk.With(_db, own, moves) : own;
        page.Commands = Answer(moves: true);
        EventPage usual = page.Clone(), last = page;

        void Add(EventPage made, bool wanted = true, bool replaces = false)
        {
            var known = Known(ev, page, made.Condition);
            if (known != null && (replaces || Kind != NpcKind.Normal && !wanted))
            {
                change.Remove(ev, known);
                known = null;
            }
            if (known == null && wanted) change.Insert(ev, last, made);
            else if (known != null && Kind != NpcKind.Normal) change.Move(ev, known, last);
            last = known ?? (wanted ? made : last);
        }
        void Attacked(EventPage attacked, bool provokes, bool wanted)
        {
            foreach (int armed in wanted ? _abilities.Needed(records, Ability.Kill) : _abilities.Known(Ability.Kill))
                Add(Hit(making, attacked, armed, marks, provokes), wanted, replaces: provokes || ChangesDeath);
        }

        if (Kind == NpcKind.Aggressive && !Watched) Chase.Make(page, _db, own, 0);
        Attacked(page, Provoked, Struck);
        if (Sees)
        {
            var alarmed = usual.Needing(Test.On(alarm));
            if (Seeing == NpcWitness.RunsAway) alarmed.MoveQuickly(EventPage.Fleeing);
            else alarmed.Stare(_db.Encoding);
            Add(alarmed);
            if (Dies) Attacked(alarmed, provokes: false, wanted: true);
        }
        if (Watched)
        {
            var chasing = usual.Needing(Test.On(marks.Chases));
            Chase.Make(chasing, _db, own, marks.Hostile);
            Add(chasing);
            if (Dies) Attacked(chasing, provokes: false, wanted: true);
        }
        foreach (var ability in Others)
            foreach (int id in Wanted(usual, ability) ? _abilities.Needed(records, ability) : _abilities.Known(ability)) Add(Under(usual, ability, id, Answer(moves: false)), Wanted(usual, ability));
    }

    private EventPage Hit(Making making, EventPage usual, int armed, Marks marks, bool provokes)
    {
        var page = usual.Needing(Test.On(armed));
        var to = new CommandWriter(_db);
        void Struck()
        {
            if (!provokes) Death.Die(making.Records, to, armed, marks.Dead, marks.Hostile);
            else
            {
                Death.Hit(making.Records, to, armed);
                to.Turn(ByAlarm ? making.Alarm : marks.Hostile, true);
                Death.End(to, armed);
                to.Route(MapEvent.This, CommandWriter.Quickest, [.. Enumerable.Repeat(MoveStep.Pause, StunnedFor)]);
            }
        }
        if (usual.Trigger == EventPage.ActionButton) Struck();
        else to.If(Test.Pressed, Struck, () => to.Add(usual.Commands));
        page.Commands = to.Commands;
        if (FearsWeapons && Kind == NpcKind.Normal) page.MoveQuickly(EventPage.Fleeing);
        return page;
    }

    private EventPage Under(EventPage usual, Ability ability, int id, EventCommand[] standing)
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
        if (ability is Ability.Scare or Ability.Call || (Kind != NpcKind.Normal || ability == Ability.Hide) && page.Trigger != EventPage.ActionButton)
            (page.Trigger, page.Commands) = (EventPage.ActionButton, EventCommand.Ended([]));
        return page;
    }

    private void Raise(Making making)
    {
        int attack = SharedEvent.Attack.In(_db);
        int[] armed = _abilities.Known(Ability.Kill);
        bool Strikes(EventCommand c) => c.Code == Cmd.EraseEvent || c.Animates(MapEvent.This) || attack > 0 && c.Calls(attack);
        foreach (var ev in _map.Events.Values)
            foreach (var page in ev.Pages.FindAll(page => page.Condition.Switches.Any(armed.Contains) && Array.Exists(page.Commands, Strikes) &&
                                                          !Array.Exists(page.Commands, c => EffectParts.Switches(c, making.Alarm, on: true))))
            {
                making.Change.Edit(ev);
                int depth = Test.Of(page.Commands[0]) == Test.Pressed ? 1 : 0;
                page.Commands = CommandEdit.InsertAt(page.Commands, depth, depth, [CommandWriter.Turns(making.Alarm, true)]);
            }
    }
}
