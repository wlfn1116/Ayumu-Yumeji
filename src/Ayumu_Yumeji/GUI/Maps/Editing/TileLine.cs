namespace Ayumu_Yumeji.GUI;

internal static class TileLine
{
    private const double TiesDown = 0.999999999;

    public static List<(int X, int Y)> Straight((int X, int Y) from, (int X, int Y) to)
    {
        int across = to.X - from.X, down = to.Y - from.Y, steps = Math.Max(Math.Abs(across), Math.Abs(down));
        var squares = new List<(int X, int Y)>(steps + 1) { from };
        for (int i = 1; i <= steps; i++) squares.Add((from.X + Part(across, i, steps), from.Y + Part(down, i, steps)));
        return squares;

        static int Part(int way, int step, int steps) => (int)Math.Floor((double)way * step / steps + 0.5);
    }

    public static List<(int X, int Y)> Curve((int X, int Y) from, (int X, int Y) to, (int X, int Y) peak)
    {
        if (peak == from || peak == to) return Straight(from, to);
        List<(int X, int Y)> squares = Side(from, to, peak), rest = Side(to, from, peak);
        for (int i = rest.Count - 2; i >= 0; i--) squares.Add(rest[i]);
        return squares;
    }

    private static List<(int X, int Y)> Side((int X, int Y) end, (int X, int Y) other, (int X, int Y) peak)
    {
        double slopeX = 4 * peak.X - 3 * end.X - other.X, slopeY = 4 * peak.Y - 3 * end.Y - other.Y;
        double bendX = 2 * (end.X + other.X) - 4 * peak.X, bendY = 2 * (end.Y + other.Y) - 4 * peak.Y;
        var squares = new List<(int X, int Y)> { end };
        for (double at = 0; (at += Math.Min(ToNext(slopeX + 2 * bendX * at, bendX), ToNext(slopeY + 2 * bendY * at, bendY))) < 0.5;)
            Add((end.X + Nearest(at * (slopeX + bendX * at)), end.Y + Nearest(at * (slopeY + bendY * at))));
        Add(peak);
        return squares;

        static int Nearest(double way) => (int)Math.Round(way * TiesDown);

        void Add((int X, int Y) square)
        {
            if (square == squares[^1]) return;
            if (squares.Count > 1 && Math.Abs(square.X - squares[^2].X) == 1 && Math.Abs(square.Y - squares[^2].Y) == 1) squares[^1] = square;
            else squares.Add(square);
        }
    }

    private static double ToNext(double slope, double bend)
    {
        double least = double.PositiveInfinity;
        foreach (int way in (ReadOnlySpan<int>)[-1, 1])
        {
            double inside = slope * slope + 4 * bend * way;
            if (inside < 0) continue;
            double root = Math.Sqrt(inside);
            foreach (double under in (ReadOnlySpan<double>)[slope + root, slope - root])
                if (2 * way / under is > 0 and var step && step < least) least = step;
        }
        return least;
    }
}
