namespace Ayumu_Yumeji.Lcf;

public sealed partial class PageOverlay : IPageState
{
    private readonly record struct Fact(NeedKind Kind, int Id);

    private readonly Dictionary<Fact, int> _set;

    public PageOverlay(IPageState under) : this(under, []) { }

    private PageOverlay(IPageState under, Dictionary<Fact, int> set) => (Under, _set) = (under, set);

    public static PageOverlay From(IPageState under, IEnumerable<(NeedKind Kind, int Id, int Value)> facts)
    {
        var set = new Dictionary<Fact, int>();
        foreach (var (kind, id, value) in facts) set[new Fact(kind, id)] = value;
        return new PageOverlay(under, set);
    }

    public IPageState Under { get; }

    public SaveFile? Save => Under.Save;

    public IReadOnlyList<int> Party
    {
        get
        {
            List<int> party = [.. Under.Party.Where(InParty)];
            party.AddRange(Changes.Where(change => change is { Kind: NeedKind.Actor, Value: not 0 }).Select(change => change.Id).Take(SaveFile.MostParty - party.Count));
            return party;
        }
    }

    public bool Changed => _set.Any(fact => Of(Under, fact.Key) != fact.Value);

    public IEnumerable<(NeedKind Kind, int Id, int Value)> Facts => _set.Select(fact => (fact.Key.Kind, fact.Key.Id, fact.Value));

    public IEnumerable<(NeedKind Kind, int Id, int Value)> Changes =>
        Facts.Where(fact => fact.Value != Beneath(fact.Kind, fact.Id)).OrderBy(fact => fact.Kind == NeedKind.Actor ? fact.Value : int.MaxValue);

    public bool Switch(int id) => Value(new Fact(NeedKind.Switch, id)) != 0;

    public int Variable(int id) => Value(new Fact(NeedKind.Variable, id));

    public bool Held(int item) => Value(new Fact(NeedKind.Item, item)) != 0;

    public bool InParty(int actor) => Value(new Fact(NeedKind.Actor, actor)) != 0;

    public int TimerSeconds(int timer) => Value(new Fact(NeedKind.Other, timer));

    public PageOverlay On(IPageState under) => new(under, _set);

    public int Value(NeedKind kind, int id) => Value(new Fact(kind, id));

    public int Beneath(NeedKind kind, int id) => Of(Under, new Fact(kind, id));

    public PageOverlay With(NeedKind kind, int id, int value) => With([(kind, id, value)]);

    public PageOverlay With(IEnumerable<(NeedKind Kind, int Id, int Value)> facts)
    {
        var set = new Dictionary<Fact, int>(_set);
        foreach (var (kind, id, value) in facts)
        {
            var fact = new Fact(kind, id);
            if (value == Of(Under, fact)) set.Remove(fact);
            else set[fact] = value;
        }
        return new PageOverlay(Under, set);
    }

    public (PageOverlay? Shown, EventPage? Instead, bool Always) Show(MapEvent ev, EventPage page, bool is2003) =>
        PageRules.Active(ev, this, is2003) == page ? (this, null, false) : new Showing(this, ev, page, is2003).Find();

    private int Value(Fact fact) => _set.TryGetValue(fact, out int value) ? value : Of(Under, fact);

    private static int Of(IPageState state, Fact fact) => fact.Kind switch
    {
        NeedKind.Switch => state.Switch(fact.Id) ? 1 : 0,
        NeedKind.Variable => state.Variable(fact.Id),
        NeedKind.Item => state.Held(fact.Id) ? 1 : 0,
        NeedKind.Actor => state.InParty(fact.Id) ? 1 : 0,
        _ => state.TimerSeconds(fact.Id),
    };
}
