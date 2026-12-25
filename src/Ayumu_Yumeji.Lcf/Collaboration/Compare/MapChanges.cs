namespace Ayumu_Yumeji.Lcf;

public enum EventDeed { Added, Removed, Moved, Changed, MovedAndChanged }

public enum MapField { Size, Tileset, ScrollType, Parallax, ParallaxAcross, ParallaxDown, Dungeon, Other }

public sealed class MapSettingChange(MapField field, MergeSide side, bool conflict, string why) : MergeChange(side, conflict, why)
{
    public MapField Field { get; } = field;
    internal override string Key => Field.ToString();
}

public sealed class MapTileChange(IReadOnlyList<(int X, int Y)> squares, MergeSide side, bool conflict, string why) : MergeChange(side, conflict, why)
{
    public IReadOnlyList<(int X, int Y)> Squares { get; } = squares;
    public override (int X, int Y)? Square => Squares[0];
    internal override string Key => $"tiles {Squares[0].X} {Squares[0].Y}";

    internal override IEnumerable<string> Marks
    {
        get
        {
            foreach (var row in Squares.GroupBy(square => square.Y, square => square.X))
            {
                int[] across = [.. row.Order()];
                for (int from = 0, to; from < across.Length; from = to)
                {
                    for (to = from + 1; to < across.Length && across[to] == across[to - 1] + 1;) to++;
                    yield return $"tiles {row.Key} {across[from]} {across[to - 1]}";
                }
            }
        }
    }

    internal override bool Like(MergeChange other) => base.Like(other) && other is MapTileChange same && same.Squares.SequenceEqual(Squares);
}

internal sealed record EventSides(EventPrint? Was, MapEvent? Original, MapEvent? Made, MapEvent? Named);

public sealed class MapEventChange : MergeChange
{
    public const string Place = "place", Name = "name", Rest = "rest";

    private readonly EventSides _sides;
    private PageMerge? _pages;

    internal MapEventChange(MapEvent? here, MapEvent? there, EventSides sides, MergeSide side, bool conflict, string why) : base(side, conflict, why) =>
        (Here, There, _sides) = (here, there, sides);

    public MapEvent? Here { get; }
    public MapEvent? There { get; }
    public int Id { get; init; }
    public int DeltaId { get; init; }
    public int CopyId { get; internal set; }
    public EventDeed? ByHere { get; init; }
    public EventDeed? ByDelta { get; init; }
    public (int X, int Y)? Was => _sides.Was is { } was ? (was.X, was.Y) : null;
    public MapEvent? Original => _sides.Original;
    internal int ThereId { get; init; }
    internal override string Key => $"event {Id}";
    internal override string Trace => There == null ? Key : $"delta's event {DeltaId}";
    internal override IEnumerable<string> Marks => [Here == null && ByDelta == EventDeed.Added ? $"added {Id}" : Key];
    internal override bool Verbatim => Id == ThereId;

    public override (int X, int Y)? Square => (There ?? Here) is { } ev ? (ev.X, ev.Y) : null;

    public EventDeed Deed => (Side == MergeSide.Here ? ByHere : ByDelta) ?? EventDeed.Changed;

    public MergePart? Part(string key) => Parts.FirstOrDefault(part => part.Key == key);

    public override bool Offers(MergePick pick) => pick == MergePick.Both ? Conflict && CopyId > 0 && !Combines : base.Offers(pick);

    public PageMerge Pages => _pages ??= Here != null && There != null
        ? new PageMerge(_sides.Original?.Pages.ConvertAll(PageSide.Of) ?? _sides.Was?.Pages.ConvertAll(PageSide.Known), Here.Pages.ConvertAll(PageSide.Of), There.Pages.ConvertAll(PageSide.Of),
                        [.. (_sides.Made ?? There).Pages.Zip(_sides.Named!.Pages, (made, named) => PageSide.Of(made) with { Named = EventCommand.Ended(named.Commands) })])
        : new PageMerge(null, Here?.Pages.ConvertAll(PageSide.Of) ?? [], There?.Pages.ConvertAll(PageSide.Of) ?? [], []);

    private protected override IEnumerable<MergePart> Cut()
    {
        if (Here == null || There == null) return [];
        var (was, here, there, made) = (_sides.Was, EventPrint.Of(Here), EventPrint.Of(There), EventPrint.Of(_sides.Made ?? There));
        var facts = new (string Key, Func<EventPrint, object?> Of)[] { (Place, print => (print.X, print.Y)), (Name, print => print.Name), (Rest, print => print.Rest) }
            .Where(fact => !Equals(fact.Of(here), fact.Of(there)))
            .Select(fact => (fact.Key, Side: was == null ? MergeSide.Unknown : MergePart.SideOf(!Equals(fact.Of(was), fact.Of(here)), !Equals(fact.Of(was), fact.Of(made)))));
        return [.. facts.Where(fact => fact.Side != null).Select(fact => new MergePart(fact.Key, fact.Side!.Value)), .. Pages.Slots.SelectMany(slot => slot.Parts)];
    }

    internal override bool Like(MergeChange other) => base.Like(other) && other is MapEventChange same && (same.ByHere, same.ByDelta) == (ByHere, ByDelta);

    public static string Did(EventDeed deed) => deed switch
    {
        EventDeed.Added => "added",
        EventDeed.Removed => "removed",
        EventDeed.Moved => "moved",
        EventDeed.MovedAndChanged => "moved and changed",
        _ => "changed",
    };
}
