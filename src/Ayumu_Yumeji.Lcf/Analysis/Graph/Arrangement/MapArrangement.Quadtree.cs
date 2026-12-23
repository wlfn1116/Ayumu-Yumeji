namespace Ayumu_Yumeji.Lcf;

public static partial class MapArrangement
{
    private const float Smallest = 1f, Opening = 0.9f;

    private sealed class Quadtree(int bodies)
    {
        private float[] _x = new float[bodies * 3 + 16], _y = new float[bodies * 3 + 16], _weight = new float[bodies * 3 + 16], _side = new float[bodies * 3 + 16];
        private int[] _quarters = new int[bodies * 3 + 16], _body = new int[bodies * 3 + 16];
        private readonly int[] _next = new int[bodies];
        private int _count;

        private int Add(float side)
        {
            if (_count == _x.Length)
            {
                int size = _count * 2;
                Array.Resize(ref _x, size);
                Array.Resize(ref _y, size);
                Array.Resize(ref _weight, size);
                Array.Resize(ref _side, size);
                Array.Resize(ref _quarters, size);
                Array.Resize(ref _body, size);
            }
            (_quarters[_count], _body[_count], _side[_count], _weight[_count]) = (-1, -1, side, 0f);
            return _count++;
        }

        public void Build(float[] x, float[] y)
        {
            int n = x.Length;
            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
            for (int i = 0; i < n; i++)
                (minX, maxX, minY, maxY) = (MathF.Min(minX, x[i]), MathF.Max(maxX, x[i]), MathF.Min(minY, y[i]), MathF.Max(maxY, y[i]));
            float side = MathF.Max(MathF.Max(maxX - minX, maxY - minY), Smallest) * 1.0001f;
            _count = 0;
            Add(side);
            for (int i = 0; i < n; i++)
            {
                int cell = 0;
                float left = minX, top = minY, size = side;
                while (true)
                {
                    if (_quarters[cell] >= 0)
                    {
                        size *= 0.5f;
                        int quarter = 0;
                        if (x[i] >= left + size) (quarter, left) = (1, left + size);
                        if (y[i] >= top + size) (quarter, top) = (quarter + 2, top + size);
                        cell = _quarters[cell] + quarter;
                        continue;
                    }
                    int held = _body[cell];
                    if (held < 0 || size <= Smallest || (x[held] == x[i] && y[held] == y[i]))
                    {
                        _next[i] = held;
                        _body[cell] = i;
                        break;
                    }
                    int first = Add(size * 0.5f);
                    for (int q = 1; q < 4; q++) Add(size * 0.5f);
                    _quarters[cell] = first;
                    _body[cell] = -1;
                    _body[first + (x[held] >= left + size * 0.5f ? 1 : 0) + (y[held] >= top + size * 0.5f ? 2 : 0)] = held;
                }
            }
            for (int cell = _count - 1; cell >= 0; cell--)
            {
                float sumX = 0f, sumY = 0f, weight = 0f;
                if (_quarters[cell] >= 0)
                    for (int q = _quarters[cell]; q < _quarters[cell] + 4; q++)
                    {
                        sumX += _x[q] * _weight[q];
                        sumY += _y[q] * _weight[q];
                        weight += _weight[q];
                    }
                else
                    for (int body = _body[cell]; body >= 0; body = _next[body])
                    {
                        sumX += x[body];
                        sumY += y[body];
                        weight += 1f;
                    }
                (_x[cell], _y[cell], _weight[cell]) = weight > 0f ? (sumX / weight, sumY / weight, weight) : (0f, 0f, 0f);
            }
        }

        public void Push(int from, int to, float[] x, float[] y, float[] vx, float[] vy, float charge)
        {
            Span<int> stack = stackalloc int[256];
            for (int i = from; i < to; i++) Push(i, x, y, vx, vy, charge, stack);
        }

        private void Push(int i, float[] x, float[] y, float[] vx, float[] vy, float charge, Span<int> stack)
        {
            float px = x[i], py = y[i], ax = 0f, ay = 0f;
            int depth = 0;
            stack[depth++] = 0;
            while (depth > 0)
            {
                int cell = stack[--depth];
                if (_weight[cell] == 0f) continue;
                float dx = _x[cell] - px, dy = _y[cell] - py, distance = dx * dx + dy * dy;
                if (_quarters[cell] >= 0)
                {
                    if (_side[cell] * _side[cell] < distance * (Opening * Opening))
                    {
                        float pull = charge * _weight[cell] / distance;
                        ax += dx * pull;
                        ay += dy * pull;
                    }
                    else if (depth + 4 <= stack.Length)
                    {
                        int first = _quarters[cell];
                        stack[depth++] = first;
                        stack[depth++] = first + 1;
                        stack[depth++] = first + 2;
                        stack[depth++] = first + 3;
                    }
                    continue;
                }
                for (int body = _body[cell]; body >= 0; body = _next[body])
                {
                    if (body == i) continue;
                    dx = x[body] - px;
                    dy = y[body] - py;
                    if (dx == 0f && dy == 0f) (dx, dy) = (body < i ? -0.01f : 0.01f, ((body ^ i) & 1) == 0 ? 0.01f : -0.01f);
                    float pull = charge / MathF.Max(dx * dx + dy * dy, 400f);
                    ax += dx * pull;
                    ay += dy * pull;
                }
            }
            vx[i] += ax;
            vy[i] += ay;
        }
    }
}
