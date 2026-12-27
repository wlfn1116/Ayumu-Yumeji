namespace Ayumu_Yumeji.Lcf;

public sealed class CommandMerge : LineMerge<EventCommand>
{
    private readonly Lists _of;

    internal CommandMerge(string key, EventCommand[]? was, EventCommand[] here, EventCommand[] there, EventCommand[] made, EventCommand[] named) =>
        Merge(key, _of = new(was, here, there, made, named));

    public static CommandMerge Between(EventCommand[] before, EventCommand[] after) => new("", null, before, after, after, after);

    public EventCommand[] Here => _of.Here;
    public EventCommand[] There => _of.There;
    public EventCommand[] Made => _of.Named;

    internal EventCommand[] Result() => Result(Here, There);

    internal SideChange Change(MergePick by)
    {
        var (added, removed) = (new List<EventCommand>(), new List<EventCommand>());
        foreach (var place in Places.Where(place => place.Part.Brings(by)))
        {
            var (own, made, from, to) = by == MergePick.Here ? (Here, Here, place.Here, place.HereEnd) : (There, _of.Made, place.There, place.ThereEnd);
            EventCommand[] was = _of.Was![place.Was..place.WasEnd], now = made[from..to];
            added.AddRange(own[from..to].Zip(LineDiff.Holds(now, was)).Where(line => !line.Second).Select(line => line.First));
            removed.AddRange(was.Zip(LineDiff.Holds(was, now)).Where(line => !line.Second).Select(line => line.First));
        }
        return new SideChange(by, [.. added], [.. removed]);
    }

    private protected override bool Same(EventCommand a, EventCommand b) => a.Same(b);

    private protected override List<DiffRow> Diff(ReadOnlySpan<EventCommand> left, ReadOnlySpan<EventCommand> right) => LineDiff.Commands(left, right);

    private protected override string Name(Lists of, IReadOnlyList<Stretch> tied) => DeltaFolder.Hash(
        EventCommand.WriteList(tied.SelectMany(stretch => of.Here[stretch.Here..stretch.HereEnd].Concat(of.Named[stretch.There..stretch.ThereEnd]))));

    private protected override bool Stands(EventCommand[] list, int from, int to) => to > from && LineDiff.IsWhole(list, from, to);

    private protected override bool HasContent(EventCommand line) => line.Args.Length > 0 || line.RawText.Length > 0;

    private protected override int Owner(EventCommand[] list, int line) => CommandEdit.Head(list, line);
}
