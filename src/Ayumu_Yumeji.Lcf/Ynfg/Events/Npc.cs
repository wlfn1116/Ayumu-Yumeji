namespace Ayumu_Yumeji.Lcf;

public enum NpcKind { Normal, Docile, Aggressive }

public enum NpcWitness { Nothing, RunsAway, Stares }

public sealed partial class Npc
{
    private static readonly Ability[] Others = [Ability.Hide, Ability.Scare, Ability.Call, Ability.Stop];

    private readonly Database _db;
    private readonly Map _map;
    private readonly Abilities _abilities;
    private readonly Dictionary<MapEvent, List<EventPage>> _usual;
    private readonly Dictionary<(EventPage Usual, int Switch), bool> _answered = [];
    private readonly NpcDeath _usualDeath;
    private readonly int _alarm, _freeSquares;
    private readonly bool _diesAlready, _hasNoCharacter;
    private bool _died;

    public Npc(Game game, GameIndex index, Abilities abilities, Map map, IReadOnlyList<MapEvent> events)
    {
        (_db, _map, _abilities) = (game.Database, map, abilities);
        To = [.. Others.Prepend(Ability.Kill).Where(ability => !abilities.Learned || abilities.Known(ability).Length > 0)];
        if (UsualKill(game, index) is var (armed, page)) (Death, FearsWeapons) = (NpcDeath.Like(_db, armed, page.Commands), page.MoveType == EventPage.Fleeing);
        Death.Wakes = Chase.Wakes = DreamEvents.WakingUp(_db);
        _usualDeath = Death with { };
        (_alarm, _freeSquares) = (_db.Find(DbSections.Switches, Alarm), MapEdits.FreeSquares(map).Take(events.Count + 1).Count());
        _usual = events.Where(ev => !Needs(ev, Chasing(ev))).ToDictionary(ev => ev, Usual);
        if (events is [var only] && _usual.TryGetValue(only, out var pages)) (Pages, _hasNoCharacter) = (pages, pages.TrueForAll(page => page.UsesTile));
        _diesAlready = events.Any(ev => ev.Pages.Exists(page => page.Condition.Switches.Any(id => abilities.Of(id) == Ability.Kill)));
    }

    public HashSet<Ability> To { get; }
    public NpcTalk Talk { get; } = new();
    public NpcDeath Death { get; } = new();
    public Chase Chase { get; } = new();
    public IReadOnlyList<EventPage> Pages { get; } = [];
    public NpcWitness Seeing;
    public EventPage? Only;
    public bool FearsWeapons;

    public NpcKind Kind
    {
        get;
        set
        {
            if (field == NpcKind.Normal && value != NpcKind.Normal) _died = !_diesAlready && To.Remove(Ability.Kill);
            else if (value == NpcKind.Normal && _died) To.Add(Ability.Kill);
            field = value;
        }
    }

    public bool Dies => To.Contains(Ability.Kill);

    public bool Struck => Dies || Provoked;

    public bool Talks => Kind != NpcKind.Aggressive || Chase.Watches;

    public bool Sees => Kind == NpcKind.Normal && Seeing != NpcWitness.Nothing;

    private bool Watched => Kind == NpcKind.Docile || Kind == NpcKind.Aggressive && Chase.Watches;

    private bool ByAlarm => Kind == NpcKind.Docile && Chase.Start == ChaseStart.AnyAttacked;

    private bool Provoked => Kind == NpcKind.Docile && Chase.Start != ChaseStart.EventUsed;

    private bool ChangesDeath => Dies && Death != _usualDeath;

    private string Alarm => $"An NPC was attacked on {_map.Id:0000}";

    private string Chasing(MapEvent ev) => $"{ev.On(_map)} chases";

    private (int Armed, EventPage Page)? UsualKill(Game game, GameIndex index)
    {
        foreach (int armed in _abilities.Known(Ability.Kill))
        {
            List<EventPage> On(Map map) =>
                [.. map.Events.Values.SelectMany(ev => ev.Pages).Where(page => page.Trigger == EventPage.ActionButton && page.Shows() == Ability.Kill && page.Condition.Switches.Contains(armed))];
            var pages = On(_map);
            if (pages.Count == 0)
            {
                int other = (index.Switches.GetValueOrDefault(armed) ?? []).LastOrDefault(use => use.Kind == UseKind.PageCondition && use.Op == (int)Ability.Kill).At.Map;
                if (game.HasMap(other)) pages = On(game.LoadMap(other));
            }
            if (pages.GroupBy(page => string.Join(' ', page.Commands.Select(c => c.Code))).MaxBy(same => same.Count())?.Last() is { } page) return (armed, page);
        }
        return null;
    }

    private List<EventPage> Usual(MapEvent ev) =>
        ev.Pages.FindAll(page => page.Trigger < EventPage.Autorun && !Reacts(ev, page) && PageRules.HiddenBy(ev.Pages, ev.Pages.IndexOf(page), _db.Is2003) < 0);

    private bool Reacts(MapEvent ev, EventPage page) =>
        page.Condition.Switches.Any(id => id == _alarm || _abilities.Of(id) != Ability.None || _db.SwitchName(id) == NpcDeath.SwitchName(ev.On(_map)));

    private bool Needs(MapEvent ev, string name) => ev.Pages.Exists(page => page.Condition.Switches.Any(id => _db.SwitchName(id) == name));

    private int SwitchesNeeded => Watched || Sees ? Dies ? 2 : 1 : Math.Min(1, To.Count);

    private bool Drawn(EventPage page) => _hasNoCharacter || !page.UsesTile;

    private bool HasRoom(EventPage page) => page.Condition.Switches.Length + SwitchesNeeded <= 2;

    private bool Fits(EventPage page) => (Only == null ? Drawn(page) : page == Only) && HasRoom(page);

    private EventPage? Known(MapEvent ev, EventPage usual, PageCondition condition)
    {
        var needs = Need.Of(condition, _db.Is2003).ToHashSet();
        int at = ev.Pages.FindIndex(ev.Pages.IndexOf(usual) + 1, page => needs.SetEquals(Need.Of(page.Condition, _db.Is2003)));
        return at < 0 ? null : ev.Pages[at];
    }

    private bool Has(MapEvent ev, EventPage usual, int needing)
    {
        if (!_answered.TryGetValue((usual, needing), out bool has)) _answered[(usual, needing)] = has = needing > 0 && Known(ev, usual, usual.Condition.WithSwitch(needing)) != null;
        return has;
    }

    private bool Wanted(EventPage usual, Ability ability) =>
        To.Contains(ability) && (ability != Ability.Hide || Kind == NpcKind.Aggressive && !Watched || Kind == NpcKind.Normal && usual.Follows());

    private bool Changes(MapEvent ev, EventPage usual) =>
        Kind != NpcKind.Normal || Talk.Any || ChangesDeath || Sees && !Has(ev, usual, _alarm) ||
        To.Any(ability => Wanted(usual, ability) && !(_abilities.Known(ability) is { Length: > 0 } known && Array.TrueForAll(known, id => Has(ev, usual, id))));

    public int Able => _usual.Values.Count(pages => pages.Exists(Fits));

    public (int Able, int All) AllPages => (Pages.Count(page => Drawn(page) && HasRoom(page)), Pages.Count(Drawn));

    private int SquaresNeeded => (Watched ? Able : 0) + (Sees ? 1 : 0);

    public string? Problem =>
        _usual.Count == 0 ? "It already chases the player."
        : Able == 0 ? $"It needs a page with a character graphic{(SwitchesNeeded == 0 ? "" : $" and room for {(SwitchesNeeded == 1 ? "one more switch" : "two more switches")} in its conditions")}."
        : SquaresNeeded > _freeSquares ? "This map has no free square for the event that watches the player."
        : (Dies ? Death.Problem : null) ?? (Kind == NpcKind.Normal ? null : Chase.Problem) ??
          (Kind == NpcKind.Docile && Chase.Start == ChaseStart.EventUsed && Chase.After == null ? "Pick the event that sets it off."
           : _usual.Any(npc => npc.Value.Exists(page => Fits(page) && Changes(npc.Key, page))) ? null : "It already does all of that.");
}
