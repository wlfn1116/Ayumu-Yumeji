namespace Ayumu_Yumeji.Core;

internal static class MemoryReclaim
{
    private const long Worthwhile = 128L << 20;
    private static int _asked, _working;
    private static long _seen;

    public static void Began() => Interlocked.Increment(ref _working);

    public static void Ended()
    {
        Interlocked.Decrement(ref _working);
        Ask();
    }

    public static void Ask() => Volatile.Write(ref _asked, 1);

    public static void WhenIdle(double rested)
    {
        if (rested < 1.5 || Volatile.Read(ref _working) > 0 || Interlocked.Exchange(ref _asked, 0) == 0) return;
        long allocated = GC.GetTotalAllocatedBytes();
        if (allocated - _seen < Worthwhile) return;
        _seen = allocated;
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
    }
}
