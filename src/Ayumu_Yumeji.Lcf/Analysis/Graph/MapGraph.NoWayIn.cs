namespace Ayumu_Yumeji.Lcf;

public sealed partial class MapGraph
{
    public bool[] NoWayIn { get; private set; } = [];
    public List<CommandPlace> Unsure { get; private set; } = [];
    internal int[] RunsAnywhere { get; private set; } = [];
    internal List<(int Common, Numbers Maps)> FromAnywhere { get; private set; } = [];
    private IReadOnlyDictionary<int, Numbers> _holdings = new Dictionary<int, Numbers>();

    private void FindNoWayIn(GameSnapshot game, GameIndex index, AnalysisLimits limits, CancellationToken cancel)
    {
        var reaching = new Reaching(this, game, index, limits.PointerReads);
        reaching.Run(cancel);
        NoWayIn = [.. reaching.Reached.Select(reached => !reached)];
        Unsure = [.. reaching.Unsure.Distinct().Order()];
        (RunsAnywhere, FromAnywhere, _holdings) = (reaching.RunsAnywhere, reaching.FromAnywhere(), reaching.Holdings.Settled);
    }

    internal IEnumerable<int> MapsIn(Numbers maps)
    {
        foreach (var (from, to) in maps.Runs)
            if ((long)to - from < Count)
                for (long map = Math.Max(from, 1); map <= to; map++) yield return (int)map;
            else
                foreach (int map in Ids)
                    if (from <= map && map <= to) yield return map;
    }

    public List<CommandPlace> LeadsIn(GameIndex index, int node)
    {
        var places = new SortedSet<CommandPlace>();
        if (node < 0 || node >= Count) return [.. places];
        int map = Ids[node];
        bool Happens(int guard) => !index.Guards[guard].Never;
        bool Leads(Numbers? maps, int variable, int guard) =>
            (maps ?? _holdings.GetValueOrDefault(variable)) is { Anything: false } numbers && numbers.Contains(map) && Happens(guard);
        foreach (var link in index.Links)
            if (link.ToMap == map && link.At.Map != map && Happens(link.Guard)) places.Add(link.At);
        foreach (var teleport in index.VariableTeleports)
            if (teleport.At.Map != map && Leads(teleport.Maps, teleport.Variable, teleport.Guard)) places.Add(teleport.At);
        foreach (var called in index.CalledTeleports)
            if (called.Call.Map != map && Leads(called.Maps, called.Variable, called.Guard)) places.Add(called.Call);
        foreach (int p in PairsOf(node))
            if (Pairs[p].To(node) is { Any: true } way)
                foreach (var teleport in way.Teleports) places.Add(teleport.At);
        return [.. places];
    }
}
