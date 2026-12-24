namespace Ayumu_Yumeji.Lcf;

public readonly record struct Operand(int Kind, int X, int Y = 0)
{
    internal const int OfEvent = 6;
    public const int MapId = 0, MapX = 1, MapY = 2, ScreenX = 4, ScreenY = 5;

    public static implicit operator Operand(int number) => new(0, number);

    public static Operand Variable(int id) => new(1, id);

    public static Operand Random(int low, int high) => new(3, low, high);

    public static Operand Of(int ev, int what) => new(OfEvent, ev, what);
}
