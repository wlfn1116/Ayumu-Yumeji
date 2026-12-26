namespace Ayumu_Yumeji.Lcf;

public static class FileLimits
{
    public const int DefaultMapSide = 500, DefaultNames = 1_000_000;
    public const long DefaultMapSquares = 4_000_000, DefaultPicturePixels = 16_384 * 16_384, DefaultMapPicturePixels = 80_000_000;

    public static int MapSide { get; set; } = DefaultMapSide;
    public static long MapSquares { get; set; } = DefaultMapSquares;
    public static int Names { get; set; } = DefaultNames;
    public static long PicturePixels { get; set; } = DefaultPicturePixels;
    public static long MapPicturePixels { get; set; } = DefaultMapPicturePixels;

    internal static int MostNames => Math.Max(Names, DefaultNames);
    internal static long MostSquares => Math.Max(MapSquares, DefaultMapSquares);

    internal static int Highest(IEnumerable<int> ids, int limit) => ids.Where(id => id <= limit).Prepend(0).Max();

    public static int Side(int size) => Math.Clamp(size, 1, Math.Max(1, MapSide));
}
