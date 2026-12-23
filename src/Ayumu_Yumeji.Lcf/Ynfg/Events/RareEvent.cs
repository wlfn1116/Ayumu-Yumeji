namespace Ayumu_Yumeji.Lcf;

public enum RareKind { Appears, Responds, Variants }

public enum RareEnd { Never, Used, Appeared }

public sealed class RarePage(MapEvent ev, EventPage page)
{
    public MapEvent Event => ev;
    public EventPage Page => page;
    public bool On = true;
    public int Weight = 1;
}

public sealed partial class RareEvent(Map map, IReadOnlyList<MapEvent> events)
{
    public RareKind Kind;
    public RareEnd End;
    public bool PerDream;
    public int Chance = 20, BetterChance = 5, Grows, Variable, Wakes, Runs;
    public Func<NewRecords, Test?>? Better;

    public RarePage[] Pages { get; } = [.. events.SelectMany(ev => ev.Pages.Select(page => new RarePage(ev, page)))];

    public bool Several => events.Count > 1;

    private bool Weighs => Kind == RareKind.Variants;

    private bool EndsWhenUsed => Kind == RareKind.Appears && End == RareEnd.Used;

    private string Called(MapEvent ev) => $"{MapEvent.DefaultName(ev.Id)} on {map.Id:0000}";

    private string Label => Called(events[0]);

    private bool ByVariable(RarePage page) => page.Page.Condition.TakesVariable && !(Weighs && Several);

    public bool Takes(RarePage page) => Kind == RareKind.Responds || ByVariable(page) || page.Page.Condition.TakesSwitch;

    public string? SwitchFor(RarePage page) =>
        Kind == RareKind.Responds || ByVariable(page) ? null
        : Weighs ? Several ? $"{Called(page.Event)} appears" : $"{Label} shows page {page.Page.Number}" : $"{Label} appears";

    private IEnumerable<RarePage> Chosen => Pages.Where(page => page.On && Takes(page));

    private object VariantOf(RarePage page) => Several ? page.Event : page.Page;

    private IEnumerable<RarePage> Variants => Chosen.DistinctBy(VariantOf);

    public bool HoldsWeight(RarePage page) => Weighs && Variants.Contains(page);

    public int Highest => Weighs ? Variants.Sum(variant => variant.Weight) : Chance;

    public (int From, int To) Shows(RarePage page)
    {
        if (!Weighs) return (Chance, Chance);
        int from = 1;
        foreach (var variant in Variants)
        {
            if (VariantOf(variant) == VariantOf(page)) return (from, from + variant.Weight - 1);
            from += variant.Weight;
        }
        return (from, from);
    }

    public string? Problem =>
        !Chosen.Any() ? "Tick at least one page."
        : Kind == RareKind.Responds && Runs == 0 ? "Pick the common event it runs then."
        : PerDream && Kind != RareKind.Responds && Wakes == 0 ? "Pick the common event that wakes the player up."
        : Kind != RareKind.Responds && MapEdits.FreeSquare(map) == null ? "This map has no free square for the event that rolls the chance." : null;
}
