namespace Ayumu_Yumeji.Lcf;

public static class GameKeys
{
    public const int Shift = 7, Nine = 19;
    internal const int Decision = 5;
    private const int Cancel = 6, FirstNumber = 10, FirstSymbol = 20, In2000 = 3, Length2000 = 10;

    private static readonly string[] Names = ["Shift", "Decision", "Cancel", "0", "1", "2", "3", "4", "5", "6", "7", "8", "9", "+", "-", "*", "/", ".", "Down", "Left", "Right", "Up"];
    private static readonly int[] Buttons = [Shift, Decision, Cancel, .. Enumerable.Range(FirstNumber, 10), .. Enumerable.Range(FirstSymbol, 5)], Values = [.. Buttons, 1, 2, 3, 4];

    public static ReadOnlySpan<int> Of(bool is2003) => is2003 ? Buttons : Buttons.AsSpan(..In2000);

    public static string Name(int key) => Array.IndexOf(Values, key) is >= 0 and var at ? Names[at] : key.ToString();

    internal static int[] Reading(int variable, int key, bool is2003, bool waits) => WithKey([variable, waits ? 1 : 0], key, is2003);

    internal static int[] WithKey(int[] args, int key, bool is2003)
    {
        int[] changed = Whole(args, is2003);
        changed[key switch { Decision => 3, Cancel => 4, >= FirstSymbol => 6, >= FirstNumber => 5, _ => is2003 ? 9 : 5 }] = 1;
        return changed;
    }

    private static int[] Whole(int[] args, bool is2003)
    {
        bool as2003 = is2003 && args.Length != Length2000;
        int shift = as2003 ? 9 : 5;
        int[] whole = [.. args, .. new int[Math.Max(0, shift + 1 - args.Length)]];
        if (whole.Length == shift + 1) whole = [.. whole, .. Enumerable.Repeat(whole[2], 4)];
        return is2003 && !as2003 ? [.. whole[..shift], 0, 0, 0, 0, .. whole[shift..]] : whole;
    }
}
