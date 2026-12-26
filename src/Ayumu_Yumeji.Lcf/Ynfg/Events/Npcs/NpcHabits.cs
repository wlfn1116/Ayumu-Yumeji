namespace Ayumu_Yumeji.Lcf;

public sealed class NpcHabits
{
    private const int NearMaps = 10;

    private readonly Dictionary<int, (Killing Usual, Lazy<Killing[][]> Elsewhere)> _usual = [];
    private readonly HashSet<int> _calls = [];

    public NpcHabits(NewRecords records, EffectSystem system, int map, int npc)
    {
        var (db, abilities) = (records.Database, system.Abilities);
        int attack = SharedEvent.Attack.In(db);
        foreach (int armed in abilities.Known(Ability.Kill))
        {
            var kills = records.Uses(DbSections.Switches, armed).Where(use => use.Kind == UseKind.PageCondition && use.Op == (int)Ability.Kill && use.At.Map > 0).Select(PageOf).ToHashSet();
            int[] others = [.. kills.Select(kill => kill.Map).Where(other => other != map).Distinct().OrderDescending()];
            var pages = others.Take(1).Prepend(map).SelectMany(on => MostUsual(records.On(on)?.Map, armed)).SelectMany(same => same.Reverse());
            if (pages.Where(at => Array.Exists(Own(at, db), c => c.Code == Cmd.EraseEvent && c.Indent == 0)).Concat(pages).FirstOrDefault() is not { Page: { } page } most) continue;
            var commands = Own(most, db);
            if (!Array.Exists(commands, c => c.Calls(attack)))
                foreach (int called in commands.Where(c => c.Code == Cmd.CallEvent && c.Arg(0) == 0).Select(c => c.Arg(1)).Distinct())
                    if (records.Uses(DbSections.CommonEvents, called).Select(PageOf).Where(kills.Contains).Distinct().Count() * 2 >= kills.Count) _calls.Add(called);
            Killing Read((Map Map, MapEvent Event, EventPage Page) at) => new(db, Own(at, db), new NpcMarks { Alarm = db.Find(DbSections.Switches, NpcMarks.AlarmOn(at.Map.Id)) }, _calls);
            var usual = Read(most).Usual();
            if (_usual.Count == 0) (Usual.Death, Usual.FearsWeapons) = (usual.Death with { }, page.MoveType == EventPage.Fleeing);
            _usual[armed] = (usual, new(() => [.. others.OrderBy(other => Math.Abs(other - map)).Take(NearMaps).Select(on => MostUsual(records.On(on)?.Map, armed).Select(same => Read(same.First())).ToArray())]));
        }
        Usual.Death.Wakes = Usual.Chase.Wakes = DreamEvents.WakingUp(db);
        if (records.On(map)?.Map.Events.GetValueOrDefault(npc) is { } at) Usual.Chase.To = (map, at.X, at.Y);
        foreach (var ability in NpcEvents.Others.Prepend(Ability.Kill)) Usual.Let(ability, !abilities.Learned || abilities.Known(ability).Length > 0);
    }

    public Npc Usual { get; } = new();

    internal IReadOnlySet<int> Calls => _calls;

    internal Killing? Killing(int armed) => _usual.GetValueOrDefault(armed).Usual;

    internal bool Known(int armed, Predicate<Killing> holds) => _usual.TryGetValue(armed, out var found) && found.Elsewhere.Value.Count(map => Array.Exists(map, holds)) > 1;

    private static (int Map, int Event, int Page) PageOf(Use use) => (use.At.Map, use.At.Event, use.At.Page);

    private static EventCommand[] Own((Map Map, MapEvent Event, EventPage Page) at, Database db)
    {
        var commands = RarePage.Answering(at.Event, at.Page).LastOrDefault()?.Own ?? at.Page.Commands;
        return commands[new SetOffs(at.Map, db).In(commands)..];
    }

    private static IEnumerable<IGrouping<string, (Map Map, MapEvent Event, EventPage Page)>> MostUsual(Map? map, int armed) =>
        map == null ? [] : map.Events.Values.SelectMany(ev => ev.Pages, (ev, page) => (map, ev, page))
            .Where(at => at.page.Trigger == EventPage.ActionButton && at.page.Shows() == Ability.Kill && at.page.Condition.Switches.Contains(armed) && !Array.Exists(at.page.Commands, c => c.Code is Cmd.EraseScreen or Cmd.Teleport))
            .GroupBy(at => string.Join(' ', at.page.Commands.Select(c => c.Code))).OrderByDescending(same => same.Count());
}
