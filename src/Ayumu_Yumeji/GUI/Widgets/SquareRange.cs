namespace Ayumu_Yumeji.GUI;

internal readonly record struct SquareRange(int X0, int X1, int Y0, int Y1)
{
    public static readonly SquareRange All = new(int.MinValue, int.MaxValue, int.MinValue, int.MaxValue);

    public static SquareRange Of(int across, int down) => new(0, across - 1, 0, down - 1);

    public SquareRange Wider => new(X0 - 1, X1 + 1, Y0 - 1, Y1 + 1);

    public bool Holds(int x, int y) => x >= X0 && x <= X1 && y >= Y0 && y <= Y1;

    public (int X, int Y) Nearest(int x, int y) => (Math.Clamp(x, X0, X1), Math.Clamp(y, Y0, Y1));
}
