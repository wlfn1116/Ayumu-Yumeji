namespace Ayumu_Yumeji.Lcf;

internal static class Versions
{
    private static int _given;

    public static int Next() => Interlocked.Increment(ref _given);
}
