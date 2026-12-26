namespace Ayumu_Yumeji.Lcf;

public readonly record struct CharSetGrid(int BlockWidth, int BlockHeight)
{
    private const int Across = 4, Down = 2, Steps = 3, Directions = 4;

    public const int Columns = Across * Steps, Rows = Down * Directions;

    private static readonly CharSetGrid Usual = new(72, 128);

    public static bool AnySize(string name) => name.StartsWith('$');

    public static CharSetGrid Of(string name, int width, int height) =>
        AnySize(name) ? new(Math.Max(Steps, width / Across), Math.Max(Directions, height / Down)) : Usual;

    public static Picture Whole(string name, Picture sheet) => AnySize(name) ? sheet : sheet.InCells(Usual.Width, Usual.Height);

    public bool IsUsual => this == Usual;

    public int Width => BlockWidth / Steps;

    public int Height => BlockHeight / Directions;

    public (int X, int Y) Frame(int index, int step, int direction) =>
        (index % Across * BlockWidth + step * Width, index / Across * BlockHeight + direction * Height);

    public (int Index, int Step, int Direction) At(int x, int y)
    {
        int column = Math.Clamp(x / BlockWidth, 0, Across - 1), row = Math.Clamp(y / BlockHeight, 0, Down - 1);
        return (column + row * Across, Math.Clamp((x - column * BlockWidth) / Width, 0, Steps - 1), Math.Clamp((y - row * BlockHeight) / Height, 0, Directions - 1));
    }

    public static (int Column, int Row) CellOf(int index, int step, int direction) => (index % Across * Steps + step, index / Across * Directions + direction);

    public static (int Index, int Step, int Direction) OfCell(int column, int row) => (column / Steps + row / Directions * Across, column % Steps, row % Directions);
}
