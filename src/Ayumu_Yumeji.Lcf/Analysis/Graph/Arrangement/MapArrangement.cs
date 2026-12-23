namespace Ayumu_Yumeji.Lcf;

public static partial class MapArrangement
{
    public const float NodeWidth = 80f, NodeHeight = 60f;
    public const float CellWidth = 104f, CellHeight = 96f;

    private const float Gap = 260f, Wide = 1.45f;
    private const float BlockColumn = 110f, BlockRow = 100f, BlockGap = 260f;
    private const float TreeIndent = 36f;
    private const int DeepestIndent = 8;

    private static List<int>[] Members(MapGraph graph)
    {
        var members = new List<int>[graph.GroupSizes.Length];
        for (int g = 0; g < members.Length; g++) members[g] = new List<int>(graph.GroupSizes[g]);
        for (int node = 0; node < graph.Count; node++)
            if (graph.Groups[node] >= 0) members[graph.Groups[node]].Add(node);
        return members;
    }

    private static int Across(int maps, float height)
    {
        if (maps == 0) return 1;
        float area = maps * CellWidth * CellHeight;
        if (height <= 0f) height = MathF.Sqrt(area / Wide);
        return Math.Clamp((int)MathF.Ceiling(area / height / CellWidth), 1, Math.Max(1, maps));
    }

    private static void Block(IReadOnlyList<int> nodes, int across, float left, float top, float[] x, float[] y)
    {
        for (int i = 0; i < nodes.Count; i++)
            (x[nodes[i]], y[nodes[i]]) = (left + i % across * CellWidth + NodeWidth * 0.5f, top + i / across * CellHeight + NodeHeight * 0.5f);
    }

    private readonly record struct Box(float MinX, float MinY, float MaxX, float MaxY)
    {
        public static Box Empty { get; } = new(float.MaxValue, float.MaxValue, float.MinValue, float.MinValue);

        public bool IsEmpty => MinX > MaxX;
        public float Width => MaxX - MinX;
        public float Height => MaxY - MinY;

        public Box With(float x, float y) => new(MathF.Min(MinX, x), MathF.Min(MinY, y), MathF.Max(MaxX, x), MathF.Max(MaxY, y));
    }

    private static int[] Unlinked(MapGraph graph) => [.. Enumerable.Range(0, graph.Count).Where(node => graph.Groups[node] < 0)];

    private static List<int>[] Levels(MapGraph graph)
    {
        var levels = new List<int>[graph.Farthest + 1];
        for (int d = 0; d < levels.Length; d++) levels[d] = [];
        for (int node = 0; node < graph.Count; node++)
            if (graph.Distances[node] >= 0) levels[graph.Distances[node]].Add(node);
        return levels;
    }

    public static (float[] X, float[] Y) ByLevels(MapGraph graph)
    {
        int count = graph.Count;
        var (x, y) = (new float[count], new float[count]);
        var levels = Levels(graph);
        var apart = Enumerable.Range(0, count).Where(node => graph.Distances[node] < 0).ToList();
        int rows = Math.Max(8, (int)MathF.Ceiling(MathF.Sqrt(count)));
        var rank = new float[count];
        float left = 0f;
        foreach (var level in levels)
        {
            level.Sort((a, b) => graph.Before[a] < 0 || graph.Before[b] < 0 ? a.CompareTo(b)
                : rank[graph.Before[a]] != rank[graph.Before[b]] ? rank[graph.Before[a]].CompareTo(rank[graph.Before[b]]) : a.CompareTo(b));
            int down = Math.Min(rows, level.Count);
            for (int i = 0; i < level.Count; i++)
            {
                rank[level[i]] = i;
                (x[level[i]], y[level[i]]) = (left + i / rows * BlockColumn, ((i % rows) - (down - 1) * 0.5f) * BlockRow);
            }
            left += ((level.Count - 1) / rows + 1) * BlockColumn + BlockGap;
        }
        Grid(apart, left, -(Math.Min(rows, apart.Count) - 1) * 0.5f * BlockRow, rows, x, y);
        return (x, y);
    }

    public static (float[] X, float[] Y) ByGroups(MapGraph graph, Func<int, int> keyOf, Func<int, int>? within = null)
    {
        int count = graph.Count;
        var (x, y) = (new float[count], new float[count]);
        var groups = Enumerable.Range(0, count).GroupBy(keyOf).OrderBy(g => g.Key).Select(g => g.OrderBy(within ?? (node => 0)).ToList()).ToList();
        float width = MathF.Sqrt(count) * BlockColumn * 2.6f, left = 0f, top = 0f, tallest = 0f;
        foreach (var group in groups)
        {
            int across = Math.Max(1, (int)MathF.Ceiling(MathF.Sqrt(group.Count * 1.4f)));
            float wide = across * BlockColumn, tall = ((group.Count - 1) / across + 1) * BlockRow;
            if (left > 0f && left + wide > width) (left, top, tallest) = (0f, top + tallest + BlockGap, 0f);
            for (int i = 0; i < group.Count; i++) (x[group[i]], y[group[i]]) = (left + i % across * BlockColumn, top + i / across * BlockRow);
            (left, tallest) = (left + wide + BlockGap, MathF.Max(tallest, tall));
        }
        return (x, y);
    }

    public static (float[] X, float[] Y) ByTree(MapGraph graph)
    {
        int count = graph.Count;
        var (x, y) = (new float[count], new float[count]);
        var order = Enumerable.Range(0, count).OrderBy(node => graph.TreeOrder[node]).ThenBy(node => graph.Ids[node]).ToList();
        int deepest = count == 0 ? 0 : Math.Min(DeepestIndent, order.Max(node => graph.TreeDepth[node]));
        float column = BlockColumn + deepest * TreeIndent + BlockGap * 0.5f;
        int rows = Math.Max(8, (int)MathF.Ceiling(MathF.Sqrt(count * column / BlockRow)));
        for (int i = 0; i < count; i++)
            (x[order[i]], y[order[i]]) = (i / rows * column + Math.Min(DeepestIndent, graph.TreeDepth[order[i]]) * TreeIndent, i % rows * BlockRow);
        return (x, y);
    }

    public static (float[] X, float[] Y) ByBranches(MapGraph graph)
    {
        int count = graph.Count, center = graph.Center;
        var branch = new int[count];
        for (int node = 0; node < count; node++)
        {
            int at = node;
            for (int guard = 0; guard < count && graph.Before[at] >= 0 && graph.Before[at] != center; guard++) at = graph.Before[at];
            branch[node] = node == center ? -1 : graph.Distances[node] < 0 ? -2 : at;
        }
        var rank = branch.Where(b => b >= 0).GroupBy(b => b).OrderByDescending(g => g.Count()).ThenBy(g => g.Key)
            .Select((g, i) => (g.Key, i)).ToDictionary(g => g.Key, g => g.i);
        return ByGroups(graph, node => branch[node] switch { -1 => -1, -2 => int.MaxValue, int b => rank[b] }, node => graph.Distances[node]);
    }

    private static void Grid(List<int> nodes, float left, float top, int rows, float[] x, float[] y)
    {
        for (int i = 0; i < nodes.Count; i++) (x[nodes[i]], y[nodes[i]]) = (left + i / rows * BlockColumn, top + i % rows * BlockRow);
    }
}
