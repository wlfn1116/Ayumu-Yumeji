namespace Ayumu_Yumeji.Lcf;

public sealed class NpcHabits
{
    private readonly Dictionary<int, (Killing Found, Killing Usual)> _usual = [];
    private readonly HashSet<int> _calls = [];

    public NpcHabits(NewRecords records, EffectSystem system, int map, int npc)
    {
        var (db, abilities) = (records.Database, system.Abilities);
        int attack = SharedEvent.Attack.In(db);
        foreach (int armed in abilities.Known(Ability.Kill))
        {
            var kills = records.Uses(index => index.Switches, armed).Where(use => use.Kind == UseKind.PageCondition && use.Op == (int)Ability.Kill && use.At.Map > 0)
                               .Select(use => (use.At.Map, use.At.Event, use.At.Page)).Distinct().ToList();
            if ((Most(records.On(map)?.Map, armed) ?? (kills is [.., var last] ? Most(records.On(last.Map)?.Map, armed) : null)) is not var (on, ev, page)) continue;
            var commands = RarePage.Answering(ev, page)?.Own ?? page.Commands;
            commands = commands[new SetOffs(on, db).In(commands)..];
            if (!Array.Exists(commands, c => c.Calls(attack)))
                foreach (int called in commands.Where(c => c.Code == Cmd.CallEvent && c.Arg(0) == 0).Select(c => c.Arg(1)).Distinct())
                    if (records.Uses(index => index.CommonEventCalls, called).Select(use => (use.At.Map, use.At.Event, use.At.Page)).Intersect(kills).Count() * 2 >= kills.Count) _calls.Add(called);
            var found = new Killing(db, commands, new NpcMarks { Alarm = db.Find(DbSections.Switches, NpcMarks.AlarmOn(on.Id)) }, _calls);
            var usual = found.Usual();
            if (_usual.Count == 0) (Usual.Death, Usual.FearsWeapons) = (usual.Death with { }, page.MoveType == EventPage.Fleeing);
            _usual[armed] = (found, usual);
        }
        Usual.Death.Wakes = Usual.Chase.Wakes = DreamEvents.WakingUp(db);
        if (records.On(map)?.Map.Events.GetValueOrDefault(npc) is { } at) Usual.Chase.To = (map, at.X, at.Y);
        foreach (var ability in NpcEvents.Others.Prepend(Ability.Kill)) Usual.Let(ability, !abilities.Learned || abilities.Known(ability).Length > 0);
    }

    public Npc Usual { get; } = new();

    internal IReadOnlySet<int> Calls => _calls;

    internal (Killing? Found, Killing? Usual) Killing(int armed) => _usual.GetValueOrDefault(armed);

    private static (Map Map, MapEvent Event, EventPage Page)? Most(Map? map, int armed) =>
        map?.Events.Values.SelectMany(ev => ev.Pages, (ev, page) => (map, ev, page)).Where(at => at.page.Trigger == EventPage.ActionButton && at.page.Shows() == Ability.Kill && at.page.Condition.Switches.Contains(armed))
            .GroupBy(at => string.Join(' ', at.page.Commands.Select(c => c.Code))).MaxBy(same => same.Count())?.Last();
}
