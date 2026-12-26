namespace Ayumu_Yumeji.Yume2kki;

public sealed class Group
{
    public GroupKind Kind { get; init; }
    public int Got { get; internal set; }
    public int Total { get; internal set; }
    public int TracksGot { get; internal set; }
    public int Tracks { get; internal set; }
    public string Where { get; init; } = "";
    public int TextMap { get; init; }
    public bool Broken { get; internal set; }
    public List<Entry> Entries { get; } = [];

    internal void CountEntries() => (Got, Total) = (Entries.Count(e => e.Done), Entries.Count);
}

public sealed class Tally
{
    public List<Group> Groups { get; } = [];
    internal HashSet<int> Counted { get; } = [];
    internal HashSet<int> CountedSwitches { get; } = [];
    internal Dictionary<(int, int, int), int> Usage { get; set; } = [];
    public int Got => Groups.Where(g => g.Kind != GroupKind.Other && !g.Broken).Sum(g => g.Got);
    public int Total => Groups.Where(g => g.Kind != GroupKind.Other && !g.Broken).Sum(g => g.Total);
}
