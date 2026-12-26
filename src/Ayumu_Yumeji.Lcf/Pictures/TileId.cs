namespace Ayumu_Yumeji.Lcf;

public static class TileId
{
    public const int Animated = 3000, Terrain = 4000, Lower = 5000, Upper = 10000;
    public const int UpperCount = 144, LowerKinds = 162;

    public static bool IsWater(int id) => id < Animated;
    public static bool IsAnimated(int id) => id is >= Animated and < Terrain;

    public static int InLower(int id) => id < Lower + LowerKinds - 18 ? id : Lower;

    public static int InUpper(int id) => id is >= Upper and < Upper + UpperCount ? id : Upper;

    public static int LowerKind(int id) => id switch
    {
        >= Lower => 18 + InLower(id) - Lower,
        >= Terrain => 6 + Math.Min((id - Terrain) / 50, 11),
        >= Animated => 3 + Math.Min((id - Animated) / 50, 2),
        _ => Math.Min(id / 1000, 2),
    };

    public static int OfLowerKind(int kind) => kind switch
    {
        >= 18 => Lower + kind - 18,
        >= 6 => Terrain + (kind - 6) * 50,
        >= 3 => Animated + (kind - 3) * 50,
        _ => kind * 1000,
    };

    public static int UpperIndex(int id) => InUpper(id) - Upper;

    public static bool IsWallTop(int id) => id is >= Terrain and < Lower && (id - Terrain) % 50 is (>= 20 and <= 23) or (>= 33 and <= 37) or 42 or 43 or 45 or 46;
}

public static class Pass
{
    public const int Down = 1, Left = 2, Right = 4, Up = 8, Above = 16, Wall = 32, Counter = 64;
    public const int Any = Down | Left | Right | Up;

    public static string Symbol(int pass, bool upper) =>
        !upper && (pass & (Wall | Any)) == Wall ? "□" : (pass & Above) != 0 ? "★" : (pass & Any) != 0 ? "○" : "×";
}
