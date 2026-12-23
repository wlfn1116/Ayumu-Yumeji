namespace Ayumu_Yumeji.Lcf;

public sealed partial class MapGraph
{
    public static MapGraph Build(GameSnapshot game, GameIndex index, CancellationToken cancel = default)
    {
        var tree = game.Tree;
        int[] ids = [.. game.MapFiles.Keys.Order()];
        var nodes = new Dictionary<int, int>(ids.Length);
        for (int i = 0; i < ids.Length; i++) nodes[ids[i]] = i;

        var links = new Links(game, index, nodes);
        var guards = links.Guards;
        var pairs = links.Pairs(guards);
        var (first, near) = Neighbours(pairs, ids.Length);
        string[] names = [.. ids.Select(tree.Name)];
        int start = nodes.GetValueOrDefault(tree.StartMap, -1);
        var graph = new MapGraph
        {
            Ids = ids, Names = names, _labels = [.. ids.Zip(names, Words.Numbered)],
            Sizes = [.. ids.Select(id => index.MapSizes.GetValueOrDefault(id))], Chipsets = [.. ids.Select(id => index.MapChipsets.GetValueOrDefault(id))],
            Folders = FoldersOf(tree, ids), TreeOrder = OrderOf(tree, ids), TreeDepth = [.. ids.Select(id => Math.Max(0, tree.Maps.Depth(id) - 1))],
            Arrivals = links.Arrivals(tree, start), VariableTeleports = links.Undrawn(), Pairs = pairs, Start = start, Guards = guards, Groups = new int[ids.Length],
            _leadsFrom = Sorted(links.From), _leadsInto = Sorted(links.Into), _nodes = nodes, _first = first, _near = near, _debugRooms = new bool[ids.Length],
        };
        cancel.ThrowIfCancellationRequested();
        graph.SetCenter(start);
        graph.Group();
        graph.FindNoWayIn(game, index, AnalysisLimits.Current, cancel);
        return graph;
    }

    private static Lead[][] Sorted(List<Lead>?[] lists) => [.. lists.Select(list => MapLeads.Sorted(list ?? []))];

    private static (int[] First, int[] Near) Neighbours(MapPair[] pairs, int count)
    {
        int[] first = new int[count + 1], near = new int[pairs.Length * 2];
        foreach (var pair in pairs)
        {
            first[pair.A + 1]++;
            first[pair.B + 1]++;
        }
        for (int i = 0; i < count; i++) first[i + 1] += first[i];
        int[] fill = first[..count];
        for (int i = 0; i < pairs.Length; i++)
        {
            near[fill[pairs[i].A]++] = i;
            near[fill[pairs[i].B]++] = i;
        }
        return (first, near);
    }

    private static int[] OrderOf(TreeView tree, int[] ids)
    {
        var listed = new Dictionary<int, int>();
        for (int i = 0; i < tree.Order.Count; i++) listed.TryAdd(tree.Order[i], i);
        return [.. ids.Select(id => listed.GetValueOrDefault(id, int.MaxValue))];
    }

    private static int[] FoldersOf(TreeView tree, int[] ids)
    {
        var under = new Dictionary<int, int>();
        foreach (int id in ids)
            foreach (var info in tree.Maps.Upwards(id)) under[info.Id] = under.GetValueOrDefault(info.Id) + 1;
        var trunk = new HashSet<int> { 0 };
        for (int at = 0; tree.Maps.TryGetValue(at, out var info); )
        {
            int next = info.Children.FirstOrDefault(child => under.GetValueOrDefault(child) * 5 >= ids.Length * 4 && tree.Maps[child].Children.Count > 0, -1);
            if (next < 0 || !trunk.Add(next)) break;
            at = next;
        }
        return [.. ids.Select(id => tree.Maps.ContainsKey(id) ? tree.Maps.Upwards(id).TakeWhile(info => !trunk.Contains(info.Id)).LastOrDefault()?.Id ?? id : 0)];
    }
}
