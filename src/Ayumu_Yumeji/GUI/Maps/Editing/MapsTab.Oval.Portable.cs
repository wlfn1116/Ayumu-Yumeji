namespace Ayumu_Yumeji.GUI;

internal sealed partial class MapsTab
{
    private const double Bend = 0.5522847498307936;
    private const int Fine = 16;

    // RPG Maker draws ovals with Windows' own ellipse: four curves cut into straight lines, in sixteenths of a square.
    private static partial (int First, int Last)[] OvalRows(int width, int height)
    {
        var rows = new (int First, int Last)[height];
        Array.Fill(rows, (width, -1));
        int right = (width - 1) * Fine, bottom = (height - 1) * Fine, middleX = right / 2, middleY = bottom / 2;
        int nearX = (int)Math.Floor(right / 2.0 * (1 - Bend)), nearY = (int)Math.Ceiling(bottom / 2.0 * (1 - Bend));
        ReadOnlySpan<(int X, int Y)> around =
        [
            (right, middleY), (right, nearY), (right - nearX, 0), (middleX, 0), (nearX, 0), (0, nearY), (0, middleY),
            (0, bottom - nearY), (nearX, bottom), (middleX, bottom), (right - nearX, bottom), (right, bottom - nearY), (right, middleY),
        ];
        var from = around[0];
        for (int i = 0; i + 3 < around.Length; i += 3)
            foreach (var to in Flattened(around[i], around[i + 1], around[i + 2], around[i + 3]))
            {
                Trace(rows, from, to);
                from = to;
            }
        return rows;
    }

    private static List<(int X, int Y)> Flattened((int X, int Y) a, (int X, int Y) b, (int X, int Y) c, (int X, int Y) d)
    {
        const long first = 6 * 0x2AA0, later = first << 3;
        var x = new CurveStep(a.X, b.X, c.X, d.X);
        var y = new CurveStep(a.Y, b.Y, c.Y, d.Y);
        int shift = 0, steps = 1;
        while (Math.Max(x.Error, y.Error) > first << shift)
        {
            shift += 2;
            steps <<= 1;
            x.Split(shift);
            y.Split(shift);
        }
        x.Settle(shift);
        y.Settle(shift);
        var points = new List<(int X, int Y)>();
        while (true)
        {
            x.Advance();
            y.Advance();
            if (--steps == 0) break;
            points.Add((x.Value, y.Value));
            if (Math.Max(x.Error, y.Error) > later)
            {
                x.Halve();
                y.Halve();
                steps <<= 1;
            }
            while ((steps & 1) == 0 && Math.Max(x.WiderError, y.WiderError) <= later >> 2)
            {
                x.Double();
                y.Double();
                steps >>= 1;
            }
        }
        points.Add(d);
        return points;
    }

    private static void Trace((int First, int Last)[] rows, (int X, int Y) from, (int X, int Y) to)
    {
        double x = (double)from.X / Fine, y = (double)from.Y / Fine, endX = (double)to.X / Fine, endY = (double)to.Y / Fine, across = endX - x, down = endY - y;
        static int Nearest(double value) => (int)Math.Ceiling(value - 0.5);
        bool steep = Math.Abs(down) > Math.Abs(across);
        int way = Math.Sign(steep ? down : across), end = Reached(endX, endY);
        for (int at = Reached(x, y); (end - at) * way > 0; at += way)
        {
            var (column, row) = steep ? (Nearest(x + (at - y) * across / down), at) : (at, Nearest(y + (at - x) * down / across));
            rows[row] = (Math.Min(rows[row].First, column), Math.Max(rows[row].Last, column));
        }
        for (int row = (int)Math.Ceiling(Math.Min(y, endY)); row < Math.Max(y, endY); row++)
        {
            int edge = (int)Math.Ceiling(x + (row - y) * across / down);
            if (down > 0) rows[row].First = Math.Min(rows[row].First, edge);
            else rows[row].Last = Math.Max(rows[row].Last, edge - 1);
        }

        int Reached(double pointX, double pointY)
        {
            int column = across == down ? (int)Math.Floor(pointX + 0.5) : Nearest(pointX), row = Nearest(pointY);
            double off = Math.Abs(pointX - column) + Math.Abs(pointY - row), along = steep ? pointY : pointX;
            bool inDiamond = off < 0.5 || off == 0.5 && (pointX == column || pointY == row || pointY > row && -down == Math.Abs(across));
            return inDiamond ? steep ? row : column : (int)(way > 0 ? Math.Ceiling(along) : Math.Floor(along));
        }
    }

    private struct CurveStep(int a, int b, int c, int d)
    {
        private long _at = (long)a << 10, _slope = (long)(d - a) << 10, _bend = 3L * (b - 2 * c + d) << 11, _next = 3L * (a - 2 * b + c) << 11;

        public readonly int Value => (int)(_at + 4096 >> 13);
        public readonly long Error => Math.Max(Math.Abs(_bend), Math.Abs(_next));
        public readonly long WiderError => Math.Max(Math.Abs(_next), Math.Abs(2 * _bend - _next));

        public void Split(int shift)
        {
            _bend = _bend + _next >> 1;
            _slope = _slope - (_bend >> shift) >> 1;
        }

        public void Settle(int shift) => (_at, _slope, _bend, _next) = (_at << 3, _slope << 3, _bend << 3 >> shift, _next << 3 >> shift);

        public void Halve()
        {
            _bend = _bend + _next >> 3;
            _slope = _slope - _bend >> 1;
            _next >>= 2;
        }

        public void Double()
        {
            _slope += _slope + _bend;
            _next <<= 2;
            _bend = (_bend << 3) - _next;
        }

        public void Advance()
        {
            _at += _slope;
            long bend = _bend;
            _slope += bend;
            _bend += bend - _next;
            _next = bend;
        }
    }
}
