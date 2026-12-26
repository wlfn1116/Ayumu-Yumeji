namespace Ayumu_Yumeji.Lcf;

internal static class CommandExpressions
{
    private readonly record struct Place(int At, int Length, bool Many, bool Counted = false, int Anchor = -1)
    {
        public bool Target => Anchor >= 0;
    }

    public static ExpressionUses[] Of(EventCommand c) => Locate(c) is { Length: > 0 } places ? Uses(c.Args, places) : [];

    private static ExpressionUses[] Uses(int[] args, Place[] places) =>
        Array.ConvertAll(places, place => ManiacExpression.Uses(args.AsSpan(place.At, place.Length), place.Many, place.Target));

    public static int[]? Renumbered(EventCommand c, Func<ExpressionKind, int, int> number)
    {
        var places = Locate(c);
        if (places.Length == 0) return null;
        var result = new List<int>();
        bool changed = false;
        int from = 0;
        foreach (var place in places.OrderBy(place => place.At))
        {
            if (place.At < from) return null;
            var moved = ManiacExpression.Renumber(c.Args.AsSpan(place.At, place.Length), place.Many, place.Target, number);
            changed |= moved != null;
            result.AddRange(c.Args.AsSpan(from, place.At - from));
            int start = result.Count;
            result.AddRange(moved ?? c.Args[place.At..(place.At + place.Length)]);
            from = place.At + place.Length;
            if (!place.Counted) continue;
            int count = start - 1;
            result[count] = result.Count - start;
            if (place.Target) result[place.Anchor] = count;
        }
        result.AddRange(c.Args.AsSpan(from));
        return changed ? [.. result] : null;
    }

    private static Place[] Locate(EventCommand c)
    {
        var args = c.Args;
        switch (c.Code)
        {
            case Cmd.Variable:
                Place[] operand = c.Arg(4) == 21 && Fits(args, 6, c.Arg(5)) ? [new(6, c.Arg(5), false, true)] : [];
                return c.Arg(0) == 4 && c.Arg(1) is >= 0 and var held && Fits(args, held + 1, c.Arg(held)) ? [.. operand, new(held + 1, c.Arg(held), false, true, 1)] : operand;
            case Cmd.Branch when c.Arg(0) == 16 && Fits(args, 6, args.Length - 6):
                return [new(6, args.Length - 6, false)];
            case Cmd.CallCommand when (c.Arg(0) >> 4 & 15) == 4 && Fits(args, 5, args.Length - 5):
                return [new(5, args.Length - 5, true)];
            default:
                return [];
        }
    }

    private static bool Fits(int[] args, int at, int length) => at >= 1 && length >= 0 && length <= args.Length - at;
}
