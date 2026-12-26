namespace Ayumu_Yumeji.Lcf;

public sealed class RareEvents
{
    private readonly NewRecords _records;
    private readonly EffectSystem _system;
    private readonly MapChange _change;

    public RareEvents(NewRecords records, EffectSystem system, int map, IReadOnlyList<int> events, bool anew = false)
    {
        (_records, _system, _change) = (records, system, records.On(map)!);
        var chosen = events.Select(id => Map.Events.GetValueOrDefault(id)).OfType<MapEvent>().ToList();
        var units = anew ? [] : Entering(chosen).Concat(Answering(chosen)).ToList();
        var plain = chosen.FindAll(ev => !units.Exists(unit => unit.Holds(ev))).SelectMany(ev => ev.Pages.Select(page => new RarePage(ev, page) { On = units.Count == 0 })).ToArray();
        if (plain.Length > 0 && units is [var only]) units = [only.With(plain)];
        else if (plain.Length > 0) units.Add(new(Map, new Rare { Variable = records.Free(switches: false), Wakes = Waking }, plain));
        Units = units;
    }

    public IReadOnlyList<RareEvent> Units { get; }

    public bool ClearedOutside(IReadOnlySet<int> commonEvents) => Units.Any(unit => unit.Made && Clearing(unit.Settings.Variable).Any(id => !commonEvents.Contains(id)));

    private Map Map => _change.Map;

    private int Waking => DreamEvents.WakingUp(_records.Database);

    public void Make(IReadOnlySet<int>? only = null, bool again = false)
    {
        foreach (var unit in Units)
            if (again ? unit.Made : unit.Changed) unit.Make(_records, _change, _system, only, again);
    }

    private IEnumerable<RareEvent> Entering(List<MapEvent> chosen)
    {
        foreach (var (ev, page, roll) in RareRoll.On(Map))
        {
            var events = Map.Events.Values.Where(other => other.Pages.Exists(own => roll.Shows(own.Condition) != null)).ToList();
            if (events.Count == 0 || !chosen.Contains(ev) && !events.Exists(chosen.Contains)) continue;
            var pages = events.SelectMany(other => other.Pages.Select(own => new RarePage(other, own, roll))).ToList();
            int[] starts = [.. pages.Where(own => own.Roll != null).Select(own => own.Shows.From).Distinct().Order()];
            bool CanRead(PageCondition asks) => asks.Operator == 1 || asks.Operator == 0 && (asks.Value == roll.Highest || starts.Contains(asks.Value + 1));
            if (pages.Exists(own => own is { Roll: not null, Switch: 0 } && !CanRead(own.Page.Condition))) continue;
            bool appears = starts is [> 1];
            int[] byVariable = [.. pages.Where(own => own is { Roll: not null, Switch: 0 }).Select(own => own.Shows.From)];
            if (!appears && (starts[0] != 1 || byVariable.Length > 0 && events.Count > 1 || byVariable.Zip(byVariable.Skip(1)).Any(pair => pair.First >= pair.Second))) continue;
            foreach (var own in pages.Where(own => !appears && own.Roll != null))
                own.Weight = Math.Max(1, (own.Switch > 0 ? own.Shows.To + 1 : Array.Find(starts, start => start > own.Shows.From) is > 0 and var next ? next : roll.Highest + 1) - own.Shows.From);
            var settings = Read(roll, new Rare
            {
                Kind = appears ? RareKind.Appears : RareKind.Variants, PerDream = roll.PerDream, Wakes = roll.PerDream ? WakesUp(roll) : Waking,
                Chance = Math.Max(2, (int)Math.Round((double)roll.Highest / Math.Max(1, roll.Highest - starts[^1] + 1))),
            });
            yield return new(Map, settings, appears ? pages : pages.GroupBy(own => own.Event).OrderBy(group => group.Min(own => own.Roll == null ? int.MaxValue : own.Shows.From)).SelectMany(group => group), roll, (ev, page));
        }
    }

    private IEnumerable<RareEvent> Answering(List<MapEvent> chosen)
    {
        var pages = Map.Events.Values.SelectMany(ev => ev.Pages.SelectMany(page => RarePage.Answering(ev, page))).ToList();
        while (pages.Find(page => chosen.Contains(page.Event)) is { Roll: { } roll } first)
        {
            var together = pages.FindAll(page => page.AnswersLike(first) && (chosen.Contains(page.Event) || roll.Done > 0 || roll.Misses > 0));
            pages.RemoveAll(together.Contains);
            var all = together.Select(page => page.Event).Distinct().SelectMany(ev => ev.Pages.Select(page => together.Find(own => own.Page == page) ?? new RarePage(ev, page) { On = false }));
            yield return new(Map, Read(roll, new Rare { Kind = RareKind.Responds, Runs = first.Runs, Wakes = Waking, Chance = roll.Highest }), all, roll);
        }
    }

    private Rare Read(RareRoll roll, Rare rare)
    {
        rare.Variable = roll.Variable;
        if (rare.Weighs) return rare;
        rare.Grows = roll.Grows;
        rare.End = roll.Done == 0 ? RareEnd.Never : roll.Tells || rare.Kind == RareKind.Responds ? RareEnd.Appeared : RareEnd.Used;
        if (roll.Better is { } better) (rare.Better, rare.BetterChance) = (EventCondition.In(_system, _records.Database, better), roll.BetterChance);
        else rare.BetterChance = Math.Min(rare.BetterChance, rare.Chance);
        return rare;
    }

    private int WakesUp(RareRoll roll)
    {
        var db = _records.Database;
        var reset = roll.Resets(db);
        bool ClearsAll(int id) => Array.TrueForAll(reset, line => Array.Exists(db.Commands(id), c => c.Same(line.Moved(c.Indent))));
        return Clearing(roll.Variable).OrderByDescending(ClearsAll).ThenByDescending(id => id == Waking).ThenByDescending(id => DreamEvents.Wakes(db, id)).FirstOrDefault();
    }

    private int[] Clearing(int variable) =>
        [.. _records.Database.CommonEvents.Values.Where(common => Array.Exists(common.Commands, c => c.SetsVariableToNumber && c.Arg(1) == variable && c.Arg(5) == 0)).Select(common => common.Id)];
}
