namespace Ayumu_Yumeji.Lcf;

public static class RareSettings
{
    public static readonly Setting<Rare>
        Kind = new((to, from) => to.Kind = from.Kind),
        Runs = new((to, from) => to.Runs = from.Runs, rare => rare.Kind == RareKind.Responds),
        Chance = new((to, from) => to.Chance = from.Chance, rare => !rare.Weighs),
        Grows = new((to, from) => to.Grows = from.Grows, rare => !rare.Weighs),
        Better = new((to, from) => (to.Better, to.BetterChance) = (from.Better, from.BetterChance), rare => !rare.Weighs),
        Rolled = new((to, from) => (to.PerDream, to.Wakes) = (from.PerDream, from.Wakes), rare => rare.Kind != RareKind.Responds),
        End = new((to, from) => to.End = from.End, rare => !rare.Weighs),
        Variable = new((to, from) => to.Variable = from.Variable);

    public static readonly Setting<Rare>[] All = [Kind, Runs, Chance, Grows, Better, Rolled, End, Variable];
}
