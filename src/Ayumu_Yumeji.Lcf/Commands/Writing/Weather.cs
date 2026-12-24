namespace Ayumu_Yumeji.Lcf;

public readonly record struct Weather(int Type, int Power)
{
    public static readonly Weather None = new(0, 1), StrongRain = new(1, 2);

    public static IEnumerable<int> Types(bool is2003)
    {
        var type = CommandForms.Of(Cmd.Weather)!.Params[0];
        return type.Listed.Where(choice => type.Offers(choice, is2003));
    }

    internal static bool Clears(EventCommand c) => c.Code == Cmd.Weather && c.Arg(0) == None.Type;
}
