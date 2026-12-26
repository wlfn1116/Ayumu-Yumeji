namespace Ayumu_Yumeji.Lcf;

internal sealed partial class Renumbering
{
    private const int GivenValues = 5;

    private static bool GivesValues(EventCommand c) => (c.Arg(0) >> 4 & 15) == 3 && c.Args.Length >= GivenValues;

    private static int Given(EventCommand c) => Math.Clamp(c.Arg(3), 0, c.Args.Length - GivenValues);

    private static int Mode(EventCommand c, int value) => c.Arg(c.Arg(2) + value / 4) >> value % 4 * 4 & 15;

    private static bool IsKnownCall(EventCommand c) =>
        GivesValues(c) && (c.Arg(0) & 0xF00F) == 0 && c.Arg(1) != Cmd.CallCommand && !Enumerable.Range(0, Given(c)).Any(value => Mode(c, value) != 0);

    private EventCommand Calling(EventCommand c)
    {
        if (!GivesValues(c)) return c;
        int end = GivenValues + Given(c);
        int[] before = c.Args[..GivenValues], values = c.Args[GivenValues..end], after = c.Args[end..];
        if (!IsKnownCall(c)) return c.With([.. before, .. values.Select((value, at) => Mode(c, at) is 1 or 2 ? Get("variables", value) : value), .. after]);
        var called = Command(new EventCommand(c.Arg(1), c.Indent, c.RawText, values));
        int count = called.Args.Length;
        if (count != values.Length) (before[2], before[3], after) = (GivenValues + count, count, new int[(count + 3) / 4]);
        return new EventCommand(c.Code, c.Indent, called.RawText, [.. before, .. called.Args, .. after]);
    }
}
