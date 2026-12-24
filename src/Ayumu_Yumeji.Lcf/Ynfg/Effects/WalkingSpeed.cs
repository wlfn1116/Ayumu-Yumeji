using System.Text;

namespace Ayumu_Yumeji.Lcf;

internal static class WalkingSpeed
{
    private const int Slowest = 1;
    public const int Fastest = 6;

    public static int[] Steps(int speed) => [.. Enumerable.Repeat(MoveStep.Slower, Fastest - Slowest), .. Enumerable.Repeat(MoveStep.Faster, speed - Slowest)];

    private static List<MoveStep> Steps(EventCommand c) =>
        c.Code == Cmd.MoveEvent && c.Arg(0) == MapEvent.Player ? MoveRoute.StepsFromArgs(c.Args, Encoding.Latin1) : [];

    public static bool IsAll(EventCommand c) => Steps(c) is { Count: > 0 } steps && steps.TrueForAll(step => step.Code is MoveStep.Faster or MoveStep.Slower);

    public static bool Sets(EventCommand c) => After([c]) > 0;

    public static int After(IEnumerable<EventCommand> commands, int from = 0)
    {
        var (slow, fast) = from > 0 ? (from, from) : (Slowest, Fastest);
        foreach (var step in commands.SelectMany(Steps))
        {
            int by = step.Code switch { MoveStep.Faster => 1, MoveStep.Slower => -1, _ => 0 };
            (slow, fast) = (Math.Clamp(slow + by, Slowest, Fastest), Math.Clamp(fast + by, Slowest, Fastest));
        }
        return slow == fast ? slow : 0;
    }
}
