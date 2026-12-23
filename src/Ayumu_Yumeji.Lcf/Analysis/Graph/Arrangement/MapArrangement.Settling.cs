namespace Ayumu_Yumeji.Lcf;

public static partial class MapArrangement
{
    private const float Charge = -400f, Pull = 0.035f, Lean = 1.5f;
    private const float ClearWidth = 128f, ClearHeight = 108f;
    private const int Hub = 24, Clearing = 60;

    private static int Threads => Math.Min(Workers.Count, Math.Clamp(Environment.ProcessorCount / 2, 1, 6));

    private sealed class Settling
    {
        public readonly int[] Nodes;
        public readonly float[] X, Y, Vx, Vy;
        public bool[]? Held;
        private readonly int[] _a, _b;
        private readonly float[] _moveA, _moveB;
        private readonly Quadtree _tree;
        private float _alpha = 1f;
        private readonly float _decay;
        private int[] _cellStart = [], _cellOf = [], _sorted = [];
        public int Tick { get; private set; }
        public bool Done { get; private set; }
        public int Ticks { get; }

        public Settling(MapGraph graph, int[] nodes, int ticks)
        {
            Nodes = nodes;
            int n = nodes.Length;
            (X, Y, Vx, Vy) = (new float[n], new float[n], new float[n], new float[n]);
            var body = new Dictionary<int, int>(n);
            for (int i = 0; i < n; i++) body[nodes[i]] = i;
            var links = new List<(int A, int B)>();
            var degree = new int[n];
            for (int i = 0; i < n; i++)
                foreach (int p in graph.PairsOf(nodes[i]))
                {
                    var pair = graph.Pairs[p];
                    if (pair.A != nodes[i] || !body.TryGetValue(pair.B, out int other)) continue;
                    links.Add((i, other));
                    degree[i]++;
                    degree[other]++;
                }
            (_a, _b, _moveA, _moveB) = (new int[links.Count], new int[links.Count], new float[links.Count], new float[links.Count]);
            var plain = new bool[n];
            foreach (var (a, b) in links)
                if (Math.Max(degree[a], degree[b]) <= Hub) plain[a] = plain[b] = true;
            for (int l = 0; l < links.Count; l++)
            {
                (_a[l], _b[l]) = links[l];
                int da = degree[_a[l]], db = degree[_b[l]];
                float strength = MathF.Min(1f, 2f / Math.Min(da, db)), bias = da / (float)(da + db), damp = MathF.Min(1f, Hub / (float)Math.Max(da, db));
                _moveA[l] = strength * (1f - bias) * (plain[_a[l]] ? damp : 1f);
                _moveB[l] = strength * bias * (plain[_b[l]] ? damp : 1f);
            }
            _tree = new Quadtree(n);
            Ticks = ticks;
            _decay = 1f - MathF.Pow(0.001f, 1f / ticks);
            for (int i = 0; i < n; i++)
            {
                float radius = LinkLength * 0.35f * MathF.Sqrt(0.5f + i), angle = i * 2.3999631f;
                (X[i], Y[i]) = (radius * MathF.Cos(angle), radius * MathF.Sin(angle));
            }
        }

        public void Step()
        {
            if (++Tick > Ticks)
            {
                MakeRoom();
                return;
            }
            _alpha += -_alpha * _decay;
            FollowLinks(_alpha);
            PushApart(_alpha);
            if (Held == null) PullToMiddle(_alpha);
            KeepClear(MathF.Min(1f, 0.25f + (1f - _alpha)));
            for (int i = 0; i < X.Length; i++)
                if (Held != null && Held[i]) Vx[i] = Vy[i] = 0f;
                else
                {
                    X[i] += Vx[i] *= 0.6f;
                    Y[i] += Vy[i] *= 0.6f;
                }
        }

        public void Finish()
        {
            while (!Done) Step();
        }

        private void MakeRoom()
        {
            Array.Clear(Vx);
            Array.Clear(Vy);
            bool clear = KeepClear(1f) == 0;
            for (int i = 0; i < X.Length; i++)
            {
                if (Held != null && Held[i]) continue;
                X[i] += Vx[i];
                Y[i] += Vy[i];
            }
            Array.Clear(Vx);
            Array.Clear(Vy);
            Done = clear || Tick >= Ticks + Clearing;
        }

        private void FollowLinks(float alpha)
        {
            for (int l = 0; l < _a.Length; l++)
            {
                int a = _a[l], b = _b[l];
                float dx = X[b] + Vx[b] - X[a] - Vx[a], dy = Y[b] + Vy[b] - Y[a] - Vy[a];
                if (dx == 0f && dy == 0f) (dx, dy) = (1e-3f * ((l & 1) * 2 - 1), 1e-3f * ((l >> 1 & 1) * 2 - 1));
                float length = MathF.Sqrt(dx * dx + dy * dy), pull = (length - LinkLength) / length * alpha;
                dx *= pull;
                dy *= pull;
                Vx[b] -= dx * _moveB[l];
                Vy[b] -= dy * _moveB[l];
                Vx[a] += dx * _moveA[l];
                Vy[a] += dy * _moveA[l];
            }
        }

        private void PushApart(float alpha)
        {
            int n = X.Length;
            _tree.Build(X, Y);
            float charge = Charge * alpha * Math.Clamp(MathF.Sqrt(1500f / n), 1f, 3f);
            if (n < 256) _tree.Push(0, n, X, Y, Vx, Vy, charge);
            else
                Parallel.For(0, (n + 127) / 128, new ParallelOptions { MaxDegreeOfParallelism = Threads },
                             block => _tree.Push(block * 128, Math.Min(n, block * 128 + 128), X, Y, Vx, Vy, charge));
        }

        private void PullToMiddle(float alpha)
        {
            float pullX = Pull * alpha, pullY = pullX * Lean;
            for (int i = 0; i < X.Length; i++)
            {
                Vx[i] -= X[i] * pullX;
                Vy[i] -= Y[i] * pullY;
            }
        }

        private int KeepClear(float strength)
        {
            int n = X.Length, overlapping = 0;
            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
            for (int i = 0; i < n; i++)
            {
                float x = X[i] + Vx[i], y = Y[i] + Vy[i];
                (minX, maxX, minY, maxY) = (MathF.Min(minX, x), MathF.Max(maxX, x), MathF.Min(minY, y), MathF.Max(maxY, y));
            }
            int across = Math.Min(1024, (int)((maxX - minX) / ClearWidth) + 1), down = Math.Min(1024, (int)((maxY - minY) / ClearHeight) + 1);
            float cellW = MathF.Max(ClearWidth, (maxX - minX) / across * 1.0001f), cellH = MathF.Max(ClearHeight, (maxY - minY) / down * 1.0001f);
            int cells = across * down;
            if (_cellStart.Length < cells + 2) _cellStart = new int[cells + 2];
            if (_cellOf.Length < n) (_cellOf, _sorted) = (new int[n], new int[n]);
            Array.Clear(_cellStart, 0, cells + 2);
            for (int i = 0; i < n; i++)
            {
                int cx = Math.Min(across - 1, (int)((X[i] + Vx[i] - minX) / cellW)), cy = Math.Min(down - 1, (int)((Y[i] + Vy[i] - minY) / cellH));
                _cellStart[(_cellOf[i] = cx + cy * across) + 2]++;
            }
            for (int c = 0; c < cells; c++) _cellStart[c + 2] += _cellStart[c + 1];
            for (int i = 0; i < n; i++) _sorted[_cellStart[_cellOf[i] + 1]++] = i;
            for (int i = 0; i < n; i++)
            {
                int cx = _cellOf[i] % across, cy = _cellOf[i] / across;
                for (int oy = cy; oy <= Math.Min(down - 1, cy + 1); oy++)
                    for (int ox = Math.Max(0, cx - 1); ox <= Math.Min(across - 1, cx + 1); ox++)
                    {
                        if (oy == cy && ox < cx) continue;
                        int cell = ox + oy * across;
                        for (int s = _cellStart[cell]; s < _cellStart[cell + 1]; s++)
                        {
                            int j = _sorted[s];
                            if (cell == _cellOf[i] && j <= i) continue;
                            float dx = X[j] + Vx[j] - X[i] - Vx[i], dy = Y[j] + Vy[j] - Y[i] - Vy[i];
                            float overX = ClearWidth - MathF.Abs(dx), overY = ClearHeight - MathF.Abs(dy);
                            if (overX <= 0f || overY <= 0f) continue;
                            if (overX > 0.5f && overY > 0.5f) overlapping++;
                            bool heldI = Held != null && Held[i], heldJ = Held != null && Held[j];
                            float shareI = heldI ? 0f : heldJ ? 1f : 0.5f, shareJ = heldJ ? 0f : heldI ? 1f : 0.5f;
                            if (overX / ClearWidth < overY / ClearHeight)
                            {
                                float push = overX * strength * (dx < 0f || (dx == 0f && j < i) ? -1f : 1f);
                                Vx[i] -= push * shareI;
                                Vx[j] += push * shareJ;
                            }
                            else
                            {
                                float push = overY * strength * (dy < 0f || (dy == 0f && j < i) ? -1f : 1f);
                                Vy[i] -= push * shareI;
                                Vy[j] += push * shareJ;
                            }
                        }
                    }
            }
            return overlapping;
        }

        public Box Bounds()
        {
            var box = Box.Empty;
            for (int i = 0; i < X.Length; i++) box = box.With(X[i], Y[i]);
            return new(box.MinX - NodeWidth * 0.5f, box.MinY - NodeHeight * 0.5f, box.MaxX + NodeWidth * 0.5f, box.MaxY + NodeHeight * 0.5f);
        }

        public void Place(float left, float top, float minX, float minY, float[] x, float[] y)
        {
            for (int i = 0; i < Nodes.Length; i++) (x[Nodes[i]], y[Nodes[i]]) = (left + X[i] - minX, top + Y[i] - minY);
        }
    }
}
