using System.Numerics;

namespace Ayumu_Yumeji.Lcf;

public readonly record struct Odds(long Hits, long Of)
{
    public long VisitHits { get; init; }
    public long VisitOf { get; init; }

    public bool Chance => Hits != Of || VisitHits != VisitOf;

    public string Text =>
        VisitHits == VisitOf ? $"{Hits} in {Of}"
        : Hits == Of ? $"{VisitHits} in {VisitOf} per visit"
        : $"{VisitHits} in {VisitOf} per visit, then {Hits} in {Of} each time";

    public Odds And(Odds other)
    {
        var use = Both((Hits, Of), (other.Hits, other.Of));
        var visit = Both((VisitHits, VisitOf), (other.VisitHits, other.VisitOf));
        return new Odds(use.Hits, use.Of) { VisitHits = visit.Hits, VisitOf = visit.Of };
    }

    public bool Covers(Odds other) => Covers(Hits, Of, other.Hits, other.Of) && Covers(VisitHits, VisitOf, other.VisitHits, other.VisitOf);

    private static bool Covers(long hits, long of, long otherHits, long otherOf) =>
        hits == of || otherHits != otherOf && (Int128)hits * otherOf >= (Int128)otherHits * of;

    public static Odds Reduced(long hits, long of)
    {
        var use = Lowest(hits, of);
        return new Odds(use.Hits, use.Of);
    }

    public static Odds Visits(long hits, long of)
    {
        var visit = Lowest(hits, of);
        return new Odds { VisitHits = visit.Hits, VisitOf = visit.Of };
    }

    private static (long Hits, long Of) Both((long Hits, long Of) one, (long Hits, long Of) other) =>
        one.Hits == one.Of ? other : other.Hits == other.Of ? one : Lowest(Times(one.Hits, other.Hits), Times(one.Of, other.Of));

    private static (long Hits, long Of) Lowest(long hits, long of)
    {
        long shared = (long)BigInteger.GreatestCommonDivisor(hits, of);
        return (hits / shared, of / shared);
    }

    private static long Times(long a, long b) => a > long.MaxValue / b ? long.MaxValue : a * b;
}
