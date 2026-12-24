namespace Ayumu_Yumeji.Lcf;

internal sealed class NpcEvent
{
    private readonly List<HashSet<Need>> _needs;
    private readonly bool _byAlarm;

    public NpcEvent(NpcEvents all, MapEvent ev)
    {
        var (db, map) = (all.Database, all.Map);
        int[] needed = [.. ev.Pages.SelectMany(page => page.Condition.Switches).Distinct()], armed = all.Abilities.Known(Ability.Kill);
        int Named(string mark) => needed.Where(id => NpcMarks.Named(db.SwitchName(id), mark)).OrderBy(id => db.SwitchName(id) != ev.On(map) + mark).FirstOrDefault();
        Event = ev;
        _needs = ev.Pages.ConvertAll(page => Need.Of(page.Condition, db.Is2003).ToHashSet());
        Watcher = all.Watchers.Find(watcher => watcher.Owner == ev.Id) ?? all.Watchers.Find(watcher => needed.Contains(watcher.Chases));
        var marks = new NpcMarks
        {
            Alarm = needed.Contains(all.Alarm) ? all.Alarm : needed.FirstOrDefault(id => db.SwitchName(id).StartsWith(NpcMarks.AnyAttackedOn, StringComparison.Ordinal), all.Alarm),
            Chases = Watcher?.Chases ?? Named(NpcMarks.Chasing),
        };
        foreach (var (id, on) in Watcher?.Guards ?? [])
        {
            if (marks.Hostile == 0 && id != marks.Alarm) marks = marks with { Hostile = id };
            else (marks, _byAlarm) = (marks with { Alarm = id }, true);
            Docile |= !on;
        }
        if (marks.Hostile == 0)
            marks = marks with { Hostile = ev.Pages.SelectMany(page => page.Commands).FirstOrDefault(c => c.Code == Cmd.Switch && db.SwitchName(c.Arg(1)) == ev.On(map) + NpcMarks.Angry)?.Arg(1) ?? 0 };
        bool Turned(int id) => ev.Pages.Exists(page => page.Condition.Switches.Any(armed.Contains) && Array.Exists(page.Commands, c => EffectParts.Switches(c, id, on: true)));
        bool Free(int id) => id > 0 && !marks.Holds(id) && all.Abilities.Of(id) == Ability.None;
        var shared = _needs.Count < 2 ? [] : _needs.Skip(1).Aggregate(_needs[0].AsEnumerable(), (common, needs) => common.Where(needs.Contains)).ToHashSet();
        int Alone(HashSet<Need> needs) => needs.Count == shared.Count + 1 && needs.First(need => !shared.Contains(need)) is { Kind: NeedKind.Switch } only ? only.Id : 0;
        int dead = _needs.Select(Alone).FirstOrDefault(id => Free(id) && Turned(id));
        Marks = marks with { Dead = dead > 0 ? dead : Named(NpcMarks.Buried) };
        Body = Marks.Dead > 0 && _needs.FindIndex(needs => Alone(needs) == Marks.Dead) is >= 0 and var lies ? ev.Pages[lies] : null;
        var usual = ev.Pages.FindAll(page => page.Trigger < EventPage.Autorun && Array.TrueForAll(page.Condition.Switches, id => !Marks.Holds(id) && all.Abilities.Of(id) == Ability.None) &&
                                             PageRules.HiddenBy(ev.Pages, ev.Pages.IndexOf(page), db.Is2003) < 0);
        if (Docile && !_byAlarm && Marks.Hostile > 0)
            After = map.Events.Values.FirstOrDefault(other => (other == ev ? usual : other.Pages).Exists(page => page.Trigger < EventPage.Autorun && NpcEvents.RaisedAt(page.Commands, Marks.Hostile) >= 0))?.Id ?? 0;
        if (Marks.Dead > 0) (Stays, Revives) = all.Returns(Marks.Dead);
        Pages = usual.ConvertAll(page => new NpcPage(all, this, page));
        foreach (var page in Pages)
            page.Settings.Chase.Start = _byAlarm ? ChaseStart.AnyAttacked : After > 0 || Docile && !Pages.Exists(other => other.Provokes) ? ChaseStart.EventUsed : ChaseStart.Attacked;
    }

    public MapEvent Event { get; }
    public Watcher? Watcher { get; }
    public NpcMarks Marks { get; }
    public EventPage? Body { get; }
    public bool Docile { get; }
    public int After { get; }
    public StaysDead Stays { get; }
    public int Revives { get; }
    public List<NpcPage> Pages { get; }

    public IEnumerable<(EventPage Page, int[] Switches)> Later(EventPage page)
    {
        int at = Event.Pages.IndexOf(page);
        for (int i = at + 1; i < Event.Pages.Count; i++)
            if (_needs[i].Count > _needs[at].Count && _needs[i].IsSupersetOf(_needs[at]) && _needs[i].Except(_needs[at]).ToArray() is var more && Array.TrueForAll(more, need => need.Kind == NeedKind.Switch))
                yield return (Event.Pages[i], [.. more.Select(need => need.Id)]);
    }
}
