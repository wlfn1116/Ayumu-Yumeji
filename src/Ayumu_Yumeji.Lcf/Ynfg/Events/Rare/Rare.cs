namespace Ayumu_Yumeji.Lcf;

public enum RareKind { Appears, Responds, Variants }

public enum RareEnd { Never, Used, Appeared }

public sealed record Rare : ISettings<Rare>
{
    public RareKind Kind;
    public RareEnd End;
    public bool PerDream;
    public int Chance = 20, BetterChance = 5, Grows, Variable, Wakes, Runs;
    public EventCondition Better;

    public Rare Copy() => this with { };

    public Rare Turned() => new()
    {
        Kind = Kind == RareKind.Appears ? RareKind.Responds : RareKind.Appears, End = End == RareEnd.Never ? RareEnd.Appeared : RareEnd.Never, PerDream = !PerDream, Chance = Chance + 1, BetterChance = BetterChance + 1,
        Grows = Grows + 1, Variable = Variable + 1, Wakes = Wakes, Runs = Runs + 1, Better = Better.Turned(),
    };

    public bool Weighs => Kind == RareKind.Variants;

    internal bool EndsWhenUsed => Kind == RareKind.Appears && End == RareEnd.Used;
}
