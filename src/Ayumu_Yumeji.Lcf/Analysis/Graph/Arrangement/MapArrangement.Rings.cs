namespace Ayumu_Yumeji.Lcf;

public static partial class MapArrangement
{
    private const float RowGap = 100f, RingGap = 170f;

    public readonly record struct Ring(int Distance, float Outer);

    public static (float[] X, float[] Y, Ring[] Rings) ByDistance(MapGraph graph)
    {
        var (x, y) = (new float[graph.Count], new float[graph.Count]);
        var levels = Levels(graph);
        var (from, share) = Wedges(graph, levels);
        var rings = new List<Ring>();
        float outer = 0f;
        for (int d = 1; d < levels.Length; d++)
        {
            var nodes = levels[d];
            nodes.Sort((a, b) => (from[a] + share[a] * 0.5f, a).CompareTo((from[b] + share[b] * 0.5f, b)));
            float inner = d == 1 ? CellWidth * 2.2f : outer + RingGap;
            int rows = Math.Max(1, (int)MathF.Ceiling(nodes.Count * CellWidth / (MathF.Tau * inner)));
            while ((nodes.Count + rows - 1) / rows * CellWidth > MathF.Tau * inner) rows++;
            float[] wanted = new float[(nodes.Count + rows - 1) / rows];
            for (int slot = 0; slot < wanted.Length; slot++)
            {
                float sum = 0f;
                int held = Math.Min(rows, nodes.Count - slot * rows);
                for (int i = slot * rows; i < slot * rows + held; i++) sum += from[nodes[i]] + share[nodes[i]] * 0.5f;
                wanted[slot] = sum / held;
            }
            float[] at = Spread(wanted, CellWidth / inner);
            for (int i = 0; i < nodes.Count; i++)
            {
                float angle = at[i / rows], radius = inner + i % rows * RowGap;
                (x[nodes[i]], y[nodes[i]]) = (radius * MathF.Sin(angle), -radius * MathF.Cos(angle));
            }
            outer = inner + (rows - 1) * RowGap;
            rings.Add(new Ring(d, outer));
        }
        PlaceUnreached(graph, outer, x, y);
        return (x, y, [.. rings]);
    }

    private static (float[] From, float[] Share) Wedges(MapGraph graph, List<int>[] levels)
    {
        int[] through = new int[graph.Count];
        for (int d = levels.Length - 1; d >= 0; d--)
            foreach (int node in levels[d])
            {
                through[node]++;
                if (d > 0) through[graph.Before[node]] += through[node];
            }
        var (from, share, given) = (new float[graph.Count], new float[graph.Count], new float[graph.Count]);
        if (graph.Center >= 0) share[graph.Center] = MathF.Tau;
        for (int d = 1; d < levels.Length; d++)
            foreach (int node in levels[d])
            {
                int before = graph.Before[node];
                share[node] = share[before] * through[node] / (through[before] - 1);
                from[node] = from[before] + given[before];
                given[before] += share[node];
            }
        return (from, share);
    }

    private static void PlaceUnreached(MapGraph graph, float outer, float[] x, float[] y)
    {
        int[] unreached = [.. Enumerable.Range(0, graph.Count).Where(node => graph.Distances[node] < 0)];
        int[] cut = [.. unreached.Where(node => graph.Groups[node] >= 0).OrderBy(node => graph.Groups[node])];
        int[] unlinked = [.. unreached.Where(node => graph.Groups[node] < 0)];
        bool none = graph.Reached == 0;
        float reach = outer + NodeWidth * 0.5f, tall = reach * 2f, side = MathF.Sqrt(unreached.Length * CellWidth * CellHeight), beside = tall * (Wide - 1f);
        int across = none ? Across(unreached.Length, 0f)
            : side <= MathF.Max(beside, CellWidth * 3f) ? Math.Max(1, (int)MathF.Ceiling(side / CellWidth))
            : Math.Max((int)(beside / CellWidth), Across(unreached.Length, tall));
        float left = none ? 0f : reach + Gap;
        int cutRows = (cut.Length + across - 1) / across, rowsInAll = cutRows + (unlinked.Length + across - 1) / across;
        float between = cut.Length > 0 && unlinked.Length > 0 ? Gap : 0f, top = -(rowsInAll * CellHeight + between) * 0.5f;
        Block(cut, across, left, top, x, y);
        Block(unlinked, across, left, top + cutRows * CellHeight + between, x, y);
    }

    private static float[] Spread(float[] wanted, float least)
    {
        int count = wanted.Length;
        var at = new float[count];
        if (count == 0) return at;
        if (count * least < MathF.Tau * 0.98f)
        {
            int start = 0;
            float widest = wanted[0] + MathF.Tau - wanted[count - 1];
            for (int i = 1; i < count; i++)
                if (wanted[i] - wanted[i - 1] > widest) (widest, start) = (wanted[i] - wanted[i - 1], i);
            var sums = new double[count];
            var sizes = new int[count];
            int runs = 0;
            for (int k = 0; k < count; k++)
            {
                int i = (start + k) % count;
                (sums[runs], sizes[runs]) = (wanted[i] + (i < start ? MathF.Tau : 0f) - k * least, 1);
                runs++;
                while (runs > 1 && sums[runs - 2] / sizes[runs - 2] > sums[runs - 1] / sizes[runs - 1])
                {
                    sums[runs - 2] += sums[runs - 1];
                    sizes[runs - 2] += sizes[runs - 1];
                    runs--;
                }
            }
            for (int run = 0, k = 0; run < runs; run++)
                for (int i = 0; i < sizes[run]; i++, k++) at[(start + k) % count] = (float)(sums[run] / sizes[run]) + k * least;
            float first = at[start], last = at[(start + count - 1) % count];
            if (first + MathF.Tau - last >= least) return at;
        }
        double sine = 0, cosine = 0;
        for (int i = 0; i < count; i++)
        {
            sine += Math.Sin(wanted[i] - MathF.Tau * i / count);
            cosine += Math.Cos(wanted[i] - MathF.Tau * i / count);
        }
        float turn = (float)Math.Atan2(sine, cosine);
        for (int i = 0; i < count; i++) at[i] = turn + MathF.Tau * i / count;
        return at;
    }
}
