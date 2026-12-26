namespace Ayumu_Yumeji.Lcf;

public static partial class MapArrangement
{
    private sealed class Taken
    {
        private readonly Dictionary<(int Column, int Row), List<(float X, float Y)>> _cells = [];
        private int _count;

        private static (int Column, int Row) CellOf(float x, float y) => ((int)MathF.Floor(x / CellWidth), (int)MathF.Floor(y / CellHeight));

        public void Add(float x, float y)
        {
            if (!_cells.TryGetValue(CellOf(x, y), out var here)) _cells[CellOf(x, y)] = here = [];
            here.Add((x, y));
            _count++;
        }

        public bool Free(float x, float y, float width = NodeWidth, float height = NodeHeight)
        {
            var (column, row) = CellOf(x, y);
            for (int cx = column - 1; cx <= column + 1; cx++)
                for (int cy = row - 1; cy <= row + 1; cy++)
                    if (_cells.TryGetValue((cx, cy), out var near) && near.Exists(at => MathF.Abs(at.X - x) < width && MathF.Abs(at.Y - y) < height)) return false;
            return true;
        }

        public (float X, float Y) Nearest(float x, float y)
        {
            if (Free(x, y)) return (x, y);
            for (int ring = 1; ring * ring <= 4 * (_count + 1); ring++)
            {
                var (best, closest) = ((X: x, Y: y), float.MaxValue);
                for (int across = -ring; across <= ring; across++)
                    for (int down = -ring; down <= ring; down += Math.Abs(across) == ring ? 1 : 2 * ring)
                    {
                        var (dx, dy) = (across * CellWidth * 0.5f, down * CellHeight * 0.5f);
                        if (dx * dx + dy * dy < closest && Free(x + dx, y + dy, CellWidth, CellHeight)) (best, closest) = ((x + dx, y + dy), dx * dx + dy * dy);
                    }
                if (closest < float.MaxValue) return best;
            }
            return (x, y);
        }
    }
}
