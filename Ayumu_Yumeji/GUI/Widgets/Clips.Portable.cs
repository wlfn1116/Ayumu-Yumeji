namespace Ayumu_Yumeji.GUI;

internal static partial class Clips
{
    private static uint _changes;

    public static void Changed() => _changes++;

    private static partial uint Changes() => _changes;
}
