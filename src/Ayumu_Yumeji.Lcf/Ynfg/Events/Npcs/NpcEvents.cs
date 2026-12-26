namespace Ayumu_Yumeji.Lcf;

public sealed partial class NpcEvents
{
    private const string Calms = "Calm NPCs down";

    internal static readonly Ability[] Others = [Ability.Hide, Ability.Scare, Ability.Call, Ability.Stop];

    private readonly NewRecords _records;
    private readonly MapChange _change;
    private readonly List<NpcEvent> _events;
    private readonly SetOffs _setOffs;
    private readonly List<RarePage> _answering;

    public NpcEvents(NewRecords records, EffectSystem system, NpcHabits habits, int map, IReadOnlyList<int> events)
    {
        (_records, _change, System, Habits, Abilities) = (records, records.On(map)!, system, habits, system.Abilities.On(records.Database));
        _setOffs = new SetOffs(Map, Database);
        Alarm = Database.Find(DbSections.Switches, NpcMarks.AlarmOn(map)) is > 0 and var named ? named
            : Map.Events.Values.FirstOrDefault(ev => ev.Name == Calms) is { Pages: [{ Commands: [{ TurnsOff: true } calms, ..] }, ..] } ? calms.Arg(1) : 0;
        var chosen = events.Select(id => Map.Events.GetValueOrDefault(id)).OfType<MapEvent>().ToArray();
        _answering = [.. chosen.SelectMany(ev => ev.Pages.SelectMany(page => RarePage.Answering(ev, page))).Where(page => page.AnswersWithAll)];
        foreach (var answering in _answering)
        {
            _change.Edit(answering.Event);
            answering.Page.Commands = answering.Own;
        }
        _events = [.. chosen.Select(ev => new NpcEvent(this, ev))];
        Pages = [.. _events.SelectMany(npc => npc.Pages)];
    }

    public IReadOnlyList<NpcPage> Pages { get; }

    internal Database Database => _records.Database;
    internal Map Map => _change.Map;
    internal EffectSystem System { get; }
    internal NpcHabits Habits { get; }
    internal Abilities Abilities { get; }
    internal List<Watcher> Watchers => _setOffs.Watchers;
    internal int Alarm { get; }

    public bool HasSquares(IReadOnlyDictionary<(int Event, int Page), Npc> wanted)
    {
        int needed = _events.Count(npc => npc.Watcher?.Owner != npc.Event.Id && npc.Pages.Exists(page => wanted.GetValueOrDefault(page.At)?.Watched == true)) +
                     (wanted.Values.Any(npc => npc.Sees) && !Map.Events.Values.Any(ev => ev.Name == Calms) ? 1 : 0);
        return MapEdits.FreeSquares(Map).Take(needed).Count() == needed;
    }

    public static int WatchedBy(Map map, MapEvent ev, Database db) => Watcher.In(map, ev, db.Encoding)?.Owner ?? 0;

    public static bool PlayerUses(EventPage page) => page.Trigger < EventPage.Autorun;

    internal static int RaisedAt(EventCommand[] commands, int id)
    {
        for (int i = 0; i < commands.Length && commands[i].Code == Cmd.Switch; i++)
            if (EffectParts.Switches(commands[i], id, on: true)) return i;
        return -1;
    }

    internal int SetsOff(EventCommand[] commands) => _setOffs.In(commands);

    internal (StaysDead Stays, int Wakes) Returns(int dead)
    {
        var all = Database.CommonEvents.Values;
        return all.FirstOrDefault(common => Array.Exists(common.Commands, c => EffectParts.Switches(c, dead, on: false))) is { } revives
            ? (StaysDead.ThisDream, all.FirstOrDefault(common => Array.Exists(common.Commands, c => c.Calls(revives.Id)))?.Id ?? revives.Id) : (StaysDead.ForGood, 0);
    }
}
