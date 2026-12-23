namespace Ayumu_Yumeji.Lcf;

public sealed partial class MapGraph
{
    public bool[] NoWayIn { get; private set; } = [];
    public List<CommandPlace> Unsure { get; private set; } = [];
    private IReadOnlyDictionary<int, Numbers> _holdings = new Dictionary<int, Numbers>();

    private void FindNoWayIn(GameSnapshot game, GameIndex index, AnalysisLimits limits, CancellationToken cancel)
    {
        var reaching = new Reaching(this, game, index, limits.PointerReads);
        reaching.Run(cancel);
        NoWayIn = [.. reaching.Reached.Select(reached => !reached)];
        Unsure = [.. reaching.Unsure.Distinct().Order()];
        _holdings = reaching.Holdings.Settled;
    }

    public List<CommandPlace> LeadsIn(GameIndex index, int node)
    {
        var places = new SortedSet<CommandPlace>();
        if (node < 0 || node >= Count) return [.. places];
        int map = Ids[node];
        bool Leads(Numbers? maps, int variable) =>
            (maps ?? _holdings.GetValueOrDefault(variable)) is { Anything: false } numbers && numbers.Contains(map);
        foreach (var link in index.Links)
            if (link.ToMap == map && link.At.Map != map) places.Add(link.At);
        foreach (var teleport in index.VariableTeleports)
            if (teleport.At.Map != map && Leads(teleport.Maps, teleport.Variable)) places.Add(teleport.At);
        foreach (var called in index.CalledTeleports)
            if (called.Call.Map != map && Leads(called.Maps, called.Variable)) places.Add(called.Call);
        foreach (int p in PairsOf(node))
            if (Pairs[p].To(node) is { Any: true } way)
                foreach (var teleport in way.Teleports) places.Add(teleport.At);
        return [.. places];
    }
}
