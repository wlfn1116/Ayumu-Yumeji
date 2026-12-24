namespace Ayumu_Yumeji.Lcf;

public sealed record RarePlan(Rare To, (bool On, int Weight)[] Pages);

public sealed partial class RareEvent : IHasSettings<Rare>
{
    private readonly Map _map;
    private readonly RareRoll? _roll;
    private readonly (MapEvent Event, EventPage Page)? _rolling;
    private readonly RarePlan _start;

    internal RareEvent(Map map, Rare settings, IEnumerable<RarePage> pages, RareRoll? roll = null, (MapEvent Event, EventPage Page)? rolling = null)
    {
        (_map, _roll, _rolling, Settings, To, Pages) = (map, roll, rolling, settings, settings.Copy(), [.. pages]);
        _start = Plan;
    }

    internal RareEvent With(IEnumerable<RarePage> more) => new(_map, Settings, [.. Pages, .. more], _roll, _rolling);

    public Rare Settings { get; }
    public Rare To { get; set; }
    public RarePage[] Pages { get; }

    public RarePlan Plan
    {
        get => new(To.Copy(), [.. Pages.Select(page => (page.On, page.Weight))]);
        set
        {
            To = value.To.Copy();
            foreach (var (page, (on, weight)) in Pages.Zip(value.Pages)) (page.On, page.Weight) = (on, weight);
        }
    }

    public bool Made => _roll != null;

    public bool Changed => !Made || !To.Equals(_start.To) || !Plan.Pages.AsSpan().SequenceEqual(_start.Pages);

    public bool Several => Pages[0].Event != Pages[^1].Event;

    public int Highest => To.Weighs ? Variants.Sum(variant => variant.Weight) : To.Chance;

    internal string Label => Pages[0].Event.On(_map);

    internal bool Holds(MapEvent ev) => _rolling?.Event == ev || Array.Exists(Pages, page => page.Event == ev);

    private bool AsBefore => To.Kind == Settings.Kind && (!To.Weighs || Several == Pages.Where(page => page.Roll != null).DistinctBy(page => page.Event).Count() > 1);

    private bool ByVariable(RarePage page) => page.Condition.TakesVariable && !(To.Weighs && Several) && !(page.Switch > 0 && AsBefore);

    public bool Takes(RarePage page) => To.Kind == RareKind.Responds || ByVariable(page) || page.Condition.TakesSwitch;

    public (int Id, string Name)? SwitchFor(RarePage page) =>
        To.Kind == RareKind.Responds || ByVariable(page) ? null
        : (Known(page), To.Weighs ? Several ? $"{page.Event.On(_map)} appears" : $"{Label} shows page {page.Page.Number}" : $"{Label} appears");

    private int Known(RarePage page) =>
        AsBefore ? Array.Find(Pages, other => other.Switch > 0 && (!To.Weighs || VariantOf(other) == VariantOf(page)))?.Switch ?? 0 : 0;

    private IEnumerable<RarePage> Chosen => Pages.Where(page => page.On && Takes(page));

    private object VariantOf(RarePage page) => Several ? page.Event : page.Page;

    private IEnumerable<RarePage> Variants => Chosen.DistinctBy(VariantOf);

    public bool HoldsWeight(RarePage page) => To.Weighs && Variants.Contains(page);

    public (int From, int To) Shows(RarePage page)
    {
        if (!To.Weighs) return (To.Chance, To.Chance);
        int from = 1;
        foreach (var variant in Variants)
        {
            if (VariantOf(variant) == VariantOf(page)) return (from, from + variant.Weight - 1);
            from += variant.Weight;
        }
        return (from, from);
    }

    public bool Holds(Setting<Rare> setting) => Made || setting == RareSettings.Variable;

    public Rare Wanted(Rare shown, Predicate<Setting<Rare>> touched)
    {
        var wanted = Settings.Copy();
        foreach (var setting in RareSettings.All)
            if (touched(setting) || !Holds(setting)) setting.Take(wanted, shown);
        if (Settings.Weighs && !wanted.Weighs)
            foreach (var setting in (Setting<Rare>[])[RareSettings.Chance, RareSettings.Grows, RareSettings.Better, RareSettings.End]) setting.Take(wanted, shown);
        if (wanted.Kind == RareKind.Responds && Settings.Kind != RareKind.Responds) RareSettings.Runs.Take(wanted, shown);
        return wanted;
    }

    public string? Problem =>
        !Chosen.Any() ? Made ? null : "Tick at least one page."
        : To.Weighs && Variants.Take(2).Count() < 2 ? Several ? "Tick pages of at least two events." : "Tick at least two pages."
        : To.Kind == RareKind.Responds ? To.Runs > 0 || Made && (Settings.Kind, Settings.Runs) == (RareKind.Responds, 0) ? null : "Pick the common event it runs then."
        : To.PerDream && To.Wakes == 0 && !(Made && Settings is { PerDream: true, Wakes: 0 }) ? DreamEvents.NoWakingUp
        : _rolling == null && MapEdits.FreeSquare(_map) == null ? "This map has no free square for the event that rolls the chance." : null;
}
