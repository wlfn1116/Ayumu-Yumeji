namespace Ayumu_Yumeji.Lcf;

public static partial class MapArrangement
{
    private const float LinkLength = 190f;
    private const int ShownSettling = 400;

    private static int TicksFor(int nodes) => nodes < 40 ? 200 : nodes < ShownSettling ? 300 : nodes < 1500 ? 400 : 520;

    private static int[] Outward(MapGraph graph, List<int> nodes)
    {
        int seed = nodes[0];
        foreach (int node in nodes)
            if (graph.Degree(node) > graph.Degree(seed)) seed = node;
        var order = new List<int>(nodes.Count) { seed };
        var seen = new HashSet<int> { seed };
        for (int at = 0; at < order.Count; at++)
            foreach (int p in graph.PairsOf(order[at]))
            {
                int other = graph.Pairs[p].Other(order[at]);
                if (seen.Add(other)) order.Add(other);
            }
        return [.. order];
    }

    public static void ByLinks(MapGraph graph, Action<float[], float[], float> shown, CancellationToken cancel = default)
    {
        Settling[] groups = [.. Members(graph).Select(nodes => new Settling(graph, Outward(graph, nodes), TicksFor(nodes.Count)))];
        Settling[] large = [.. groups.Where(group => group.Nodes.Length >= ShownSettling)], small = [.. groups.Where(group => group.Nodes.Length < ShownSettling)];
        foreach (var group in small) group.Finish();
        var column = new Column(small, Unlinked(graph), large.Length == 0 ? 0f : 0.8f * LinkLength * MathF.Sqrt(large[0].Nodes.Length));

        void Show(float progress)
        {
            var (x, y) = (new float[graph.Count], new float[graph.Count]);
            float left = 0f;
            foreach (var group in large)
            {
                var box = group.Bounds();
                group.Place(left, 0f, box.MinX, (box.MinY + box.MaxY) * 0.5f, x, y);
                left += box.Width + Gap;
            }
            column.Place(left, x, y);
            shown(x, y, progress);
        }

        long work = large.Sum(group => (long)group.Ticks * group.Nodes.Length), done = 0, last = 0;
        while (Array.Exists(large, group => !group.Done))
        {
            foreach (var group in large)
            {
                if (group.Done) continue;
                cancel.ThrowIfCancellationRequested();
                group.Step();
                done += group.Nodes.Length;
            }
            long now = Environment.TickCount64;
            if (now - last < 15) continue;
            last = now;
            Show(MathF.Min(0.99f, done / (float)work));
        }
        Show(1f);
    }

    private sealed class Column
    {
        private readonly Settling[] _groups;
        private readonly (float X, float Y)[] _at;
        private readonly int[] _unlinked;
        private readonly int _across;
        private readonly float _below, _height;

        public Column(Settling[] groups, int[] unlinked, float expected)
        {
            (_groups, _at, _unlinked) = (groups, new (float X, float Y)[groups.Length], unlinked);
            Box[] boxes = [.. groups.Select(group => group.Bounds())];
            float area = 0f, widest = 0f;
            foreach (var box in boxes) (area, widest) = (area + (box.Width + Gap) * (box.Height + Gap), MathF.Max(widest, box.Width));
            area = area * 1.2f + unlinked.Length * CellWidth * CellHeight;
            float width = MathF.Max(MathF.Max(widest, CellWidth), area / MathF.Max(MathF.Max(expected, MathF.Sqrt(area / Wide)), 1f));
            float x = 0f, y = 0f, tallest = 0f;
            for (int i = 0; i < boxes.Length; i++)
            {
                var box = boxes[i];
                if (x > 0f && x + box.MaxX - box.MinX > width) (x, y, tallest) = (0f, y + tallest + Gap, 0f);
                _at[i] = (x - box.MinX, y - box.MinY);
                x += box.Width + Gap;
                tallest = MathF.Max(tallest, box.Height);
            }
            _across = Math.Max(1, (int)(width / CellWidth));
            _below = groups.Length == 0 ? 0f : y + tallest + Gap;
            _height = _below + (unlinked.Length + _across - 1) / _across * CellHeight - (unlinked.Length > 0 ? CellHeight - NodeHeight : groups.Length > 0 ? Gap : 0f);
        }

        public void Place(float left, float[] x, float[] y)
        {
            float top = -_height * 0.5f;
            for (int i = 0; i < _groups.Length; i++) _groups[i].Place(left + _at[i].X, top + _at[i].Y, 0f, 0f, x, y);
            Block(_unlinked, _across, left, top + _below, x, y);
        }
    }

    public static (float[] X, float[] Y)? Kept(MapGraph graph, Func<int, (float X, float Y, bool Linked)?> saved)
    {
        int count = graph.Count;
        var (x, y, kept) = (new float[count], new float[count], new bool[count]);
        var (all, block) = (Box.Empty, Box.Empty);
        var columns = new HashSet<float>();
        var taken = new Taken();
        for (int node = 0; node < count; node++)
        {
            if (saved(graph.Ids[node]) is not { } was) continue;
            all = all.With(was.X, was.Y);
            bool linked = graph.Groups[node] >= 0;
            if (linked && was.Linked)
            {
                (x[node], y[node], kept[node]) = (was.X, was.Y, true);
                taken.Add(was.X, was.Y);
            }
            else if (!linked && !was.Linked)
            {
                block = block.With(was.X, was.Y);
                columns.Add(was.X);
            }
        }
        if (all.IsEmpty) return null;

        int[] unlinked = Unlinked(graph);
        int across = columns.Count > 0 ? columns.Count : Across(unlinked.Length, 0f);
        Block(unlinked, across, block.MinX - NodeWidth * 0.5f, block.MinY - NodeHeight * 0.5f, x, y);
        bool stays = columns.Count > 0 && Array.TrueForAll(unlinked, node => taken.Free(x[node], y[node]));
        if (stays) Array.ForEach(unlinked, node => taken.Add(x[node], y[node]));

        float floor = all.MaxY + NodeHeight * 0.5f, next = all.MinX - NodeWidth * 0.5f;
        var groups = Members(graph);
        foreach (var group in groups)
        {
            int[] added = [.. group.Where(node => !kept[node])];
            if (added.Length == 0 || added.Length == group.Count) continue;
            PlaceAround(graph, [.. added, .. group.Where(node => kept[node])], added.Length, x, y);
            foreach (int node in added)
            {
                (x[node], y[node]) = taken.Nearest(x[node], y[node]);
                taken.Add(x[node], y[node]);
                floor = MathF.Max(floor, y[node] + NodeHeight * 0.5f);
            }
        }

        if (!stays) Block(unlinked, across, next, floor + Gap, x, y);
        if (unlinked.Length > 0) floor = MathF.Max(floor, y[unlinked[^1]] - NodeHeight * 0.5f + CellHeight);
        foreach (var group in groups)
        {
            if (group.Exists(node => kept[node])) continue;
            var alone = new Settling(graph, Outward(graph, group), TicksFor(group.Count));
            alone.Finish();
            var box = alone.Bounds();
            alone.Place(next, floor + Gap, box.MinX, box.MinY, x, y);
            next += box.Width + Gap;
        }
        return (x, y);
    }

    private static void PlaceAround(MapGraph graph, int[] nodes, int added, float[] x, float[] y)
    {
        var body = new Dictionary<int, int>(nodes.Length);
        for (int i = 0; i < nodes.Length; i++) body[nodes[i]] = i;
        var settling = new Settling(graph, nodes, 140) { Moving = added };
        var placed = new Queue<int>();
        var has = new bool[nodes.Length];
        for (int i = added; i < nodes.Length; i++)
        {
            (settling.X[i], settling.Y[i], has[i]) = (x[nodes[i]], y[nodes[i]], true);
            placed.Enqueue(i);
        }
        while (placed.TryDequeue(out int from))
            foreach (int p in graph.PairsOf(nodes[from]))
            {
                int other = body[graph.Pairs[p].Other(nodes[from])];
                if (has[other]) continue;
                has[other] = true;
                float angle = graph.Ids[nodes[other]] * 2.3999631f;
                (settling.X[other], settling.Y[other]) = (settling.X[from] + LinkLength * MathF.Cos(angle), settling.Y[from] + LinkLength * MathF.Sin(angle));
                placed.Enqueue(other);
            }
        settling.Finish();
        settling.Place(0f, 0f, 0f, 0f, x, y);
    }
}
