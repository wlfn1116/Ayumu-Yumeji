using System.Text.RegularExpressions;

namespace Ayumu_Yumeji.Lcf;

public sealed class MapEvent
{
    private StoredFields _raw;

    public MapEvent() : this(new StoredFields([])) { }

    internal MapEvent(StoredFields raw) => _raw = raw;

    public const int MostId = 9999, Player = 10001, This = 10005;

    public static string DefaultName(int id) => $"EV{id:0000}";

    internal static bool IsDefaultName(string name) => name.Length == 6 && name.StartsWith("EV", StringComparison.Ordinal) && name[2..].All(char.IsAsciiDigit);

    internal string On(Map map) => $"{DefaultName(Id)} on {map.Id:0000}";

    public int Id { get; init; }
    public string Name { get; set; } = "";
    public int X { get; set; }
    public int Y { get; set; }
    public List<EventPage> Pages { get => field ??= []; init; }
    public ChunkList Raw => _raw.All;
    public bool Changed { get; internal set; }

    public string NameFor(int id) => NameFor(Name, Id, id);

    internal static string NameFor(string name, int from, int to) => Regex.Replace(name, $"(?<![A-Za-z0-9]){DefaultName(from)}(?![0-9])", DefaultName(to));

    public EventPage? Page(int number)
    {
        foreach (var page in Pages)
            if (page.Number == number) return page;
        return null;
    }

    public MapEvent Clone(int id = 0)
    {
        var copy = new MapEvent(_raw.Copy()) { Id = id > 0 ? id : Id, Name = Name, X = X, Y = Y, Changed = Changed };
        foreach (var page in Pages) copy.Pages.Add(page.Clone());
        return copy;
    }

    private static readonly int[] Fields = [1, 2, 3, 5];

    internal ChunkList Rest => Raw.Except(Fields);

    internal bool SameRest(MapEvent other) => Rest.Same(other.Rest);

    internal void TakeRest(MapEvent from) => Raw.Replace(Fields, from.Raw);

    public bool Same(MapEvent other)
    {
        if (ReferenceEquals(this, other) || (!Changed && !other.Changed && Raw.Same(other.Raw))) return true;
        if (Name != other.Name || (X, Y) != (other.X, other.Y) || Pages.Count != other.Pages.Count || !SameRest(other)) return false;
        for (int i = 0; i < Pages.Count; i++)
            if (!Pages[i].Same(other.Pages[i])) return false;
        return true;
    }
}
