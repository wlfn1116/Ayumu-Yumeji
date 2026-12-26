namespace Ayumu_Yumeji.Lcf;

public sealed class Guard(Need[] needs, Need[][] unless, Odds odds = default)
{
    public static readonly Guard None = new([], []);
    public static readonly Guard Hidden = new([], [[]]);
    public static readonly Guard Missed = new([], [[], []]);
    public static readonly Guard Called = new([], [[], [], []]);

    public Need[] Needs { get; } = needs;
    public Need[][] Unless { get; } = unless;
    public Odds Odds { get; } = odds;
    private ulong _asks;

    public bool Same(Guard other)
    {
        if (ReferenceEquals(this, other)) return true;
        if (Odds != other.Odds || !Needs.AsSpan().SequenceEqual(other.Needs) || Unless.Length != other.Unless.Length) return false;
        for (int i = 0; i < Unless.Length; i++)
            if (!Unless[i].AsSpan().SequenceEqual(other.Unless[i])) return false;
        return true;
    }

    public bool Any => Needs.Length > 0 || Unless.Length > 0;

    public bool Never => Array.Exists(Unless, static page => page.Length == 0);

    public bool OnlyCalled => Same(Called);

    public bool Covers(Guard other)
    {
        if ((Asks & ~other.Asks) != 0 || !Need.Granted(other.Needs, Needs) || !Odds.Covers(other.Odds)) return false;
        foreach (var page in Unless)
            if (!Need.Denied(other.Needs, page) && !Array.Exists(other.Unless, theirs => Need.Granted(page, theirs))) return false;
        return true;
    }

    private ulong Asks
    {
        get
        {
            if (_asks != 0) return _asks;
            ulong asks = 0;
            foreach (var need in Needs) asks |= 1UL << ((int)need.Kind * 11 + need.Id & 63);
            return _asks = asks;
        }
    }

    public bool Checkable =>
        !OnlyCalled && Array.TrueForAll(Needs, need => need.Checkable) && Array.TrueForAll(Unless, page => Array.TrueForAll(page, need => need.Checkable));

    public int Size
    {
        get
        {
            int size = Needs.Length + (Odds.Chance ? 1 : 0);
            foreach (var page in Unless) size += Math.Max(1, page.Length);
            return size;
        }
    }

    public bool? Status(IPageState state) =>
        OnlyCalled ? null : Together(Needs.Select(need => need.Status(state)).Concat(Unless.Select(page => !Together(page.Select(need => need.Status(state))))));

    public bool Holds(IPageState state) => Status(state) == true;

    public IEnumerable<(NeedKind Kind, int Id)> Reads() => Needs.Concat(Unless.SelectMany(page => page)).SelectMany(need => need.Reads());

    private static bool? Together(IEnumerable<bool?> parts)
    {
        bool? all = true;
        foreach (var holds in parts)
        {
            if (holds == false) return false;
            if (holds == null) all = null;
        }
        return all;
    }

    public static Guard Both(Guard a, Guard b)
    {
        if (a.Never || !b.Any && !b.Odds.Chance) return a;
        if (b.Never || !a.Any && !a.Odds.Chance) return b;
        var needs = new List<Need>(a.Needs);
        foreach (var need in b.Needs)
            if (!needs.Contains(need)) needs.Add(need);
        var unless = new List<Need[]>(a.Unless);
        foreach (var page in b.Unless)
            if (!unless.Exists(known => known.AsSpan().SequenceEqual(page))) unless.Add(page);
        return new Guard([.. needs], [.. unless], a.Odds.And(b.Odds));
    }

    public Guard? PerVisit(int variable, int low, int high)
    {
        bool Rolls(Need need) => need.Kind == NeedKind.Variable && need.Id == variable;
        Need[] own = Array.FindAll(Needs, Rolls);
        long hits = GameIndex.Hits(low, high, own), of = (long)high - low + 1;
        if (own.Length == 0 || hits <= 0 || hits >= of) return null;
        var unless = new List<Need[]>(Unless.Length);
        foreach (var page in Unless)
        {
            Need[] theirs = Array.FindAll(page, Rolls);
            long both = theirs.Length == 0 ? hits : GameIndex.Hits(low, high, [.. own, .. theirs]);
            if (theirs.Length == 0) unless.Add(page);
            else if (both == 0) continue;
            else if (both == hits && theirs.Length < page.Length) unless.Add([.. page.Where(need => !Rolls(need))]);
            else return null;
        }
        return new Guard([.. Needs.Where(need => !Rolls(need))], [.. unless], Odds.And(Odds.Visits(hits, of)));
    }

    private string Reason => Same(Missed) ? "the event never gets to it" : "a later page is always shown instead";

    public string Text(Database db, Translation? translation)
    {
        if (OnlyCalled) return "only when an event calls this page";
        if (Never) return $"never, because {Reason}";
        var (needs, unless, others) = (new List<string>(), new List<string>(), new List<string>());
        foreach (var need in Needs) (need.Checkable ? needs : others).Add(need.Text(db, translation));
        foreach (var page in Unless)
        {
            if (page.Length == 1) (page[0].Checkable ? needs : others).Add(page[0].Not().Text(db, translation));
            else (Array.TrueForAll(page, need => need.Checkable) ? unless : others).Add(string.Join(" and ", page.Select(need => need.Text(db, translation))));
        }
        var parts = new List<string>(3);
        if (needs.Count > 0) parts.Add("needs " + string.Join(", ", needs.Distinct()));
        if (unless.Count > 0) parts.Add("unless " + string.Join(", or ", unless.Distinct()));
        if (others.Count > 0) parts.Add("depends on " + string.Join(", ", others.Distinct()));
        if (Odds.Chance) parts.Add($"chance, {Odds.Text}");
        return string.Join("; ", parts);
    }

    public string Why(Database db, Translation? translation, IPageState state)
    {
        if (Never) return Reason;
        var parts = new List<string>();
        foreach (var need in Needs)
            if (need.Status(state) == false) parts.Add(need.Is(db, translation, state));
        foreach (var page in Unless)
            if (Together(page.Select(need => need.Status(state))) == true) parts.AddRange(page.Select(need => need.Is(db, translation, state)));
        return string.Join(", ", parts.Distinct());
    }

    public string Unsure(Database db, Translation? translation, IPageState state)
    {
        var parts = new List<string>();
        foreach (var need in Needs)
            if (need.Status(state) == null) parts.Add(need.Text(db, translation));
        foreach (var page in Unless)
            if (Together(page.Select(need => need.Status(state))) == null) parts.Add(string.Join(" and ", page.Select(need => need.Text(db, translation))));
        return string.Join(", ", parts.Distinct());
    }
}
