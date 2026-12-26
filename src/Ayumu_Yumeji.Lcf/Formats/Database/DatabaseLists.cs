namespace Ayumu_Yumeji.Lcf;

public sealed record ItemInfo(int Id, string Name, string Description, int Type);

public sealed record ActorInfo(int Id, string Name, int InitialLevel, short[] Equipment);

public static class NumberedList
{
    public static T At<T>(this T[] all, int id, T none) => id > 0 && id < all.Length ? all[id] : none;
}

public abstract class DatabaseLists
{
    private protected DatabaseLists() { }

    private protected DatabaseLists(DatabaseLists of) =>
        (SwitchNames, VariableNames, Items, Actors, Skills, CommonEvents, Chipsets, Is2003) =
        (of.SwitchNames, of.VariableNames, of.Items, of.Actors, of.Skills, of.CommonEvents, of.Chipsets, of.Is2003);

    public string[] SwitchNames { get; protected set; } = [""];
    public string[] VariableNames { get; protected set; } = [""];
    public SortedDictionary<int, ItemInfo> Items { get; protected set; } = [];
    public SortedDictionary<int, ActorInfo> Actors { get; protected set; } = [];
    public SortedDictionary<int, string> Skills { get; protected set; } = [];
    public SortedDictionary<int, CommonEvent> CommonEvents { get; protected set; } = [];
    public SortedDictionary<int, Chipset> Chipsets { get; protected set; } = [];
    public bool Is2003 { get; protected set; }

    private protected readonly Dictionary<int, SortedDictionary<int, ChunkList>> Tables = [];
    private protected readonly HashSet<int> Unreadable = [];

    private protected abstract ReadOnlyMemory<byte>? Bytes(DbSection section);

    public SortedDictionary<int, ChunkList> Table(DbSection section)
    {
        lock (Tables)
        {
            if (!Tables.TryGetValue(section.Chunk, out var table)) Tables[section.Chunk] = table = Read(section, LcfIO.ReadArray);
            return table;
        }
    }

    public bool Damaged(DbSection section)
    {
        lock (Tables)
        {
            if (section.IsTable) Table(section);
            else Single(section);
            return Unreadable.Contains(section.Chunk);
        }
    }

    public IEnumerable<DbSection> DamagedSections => DbSections.All.Where(section => (Is2003 || !section.Only2003) && Damaged(section));

    public bool ReadInPart => DamagedSections.Any();

    public virtual ChunkList Single(DbSection section)
    {
        lock (Tables) return Read(section, LcfIO.ReadStruct);
    }

    private protected T Read<T>(DbSection section, Func<ReadOnlyMemory<byte>?, T> read) where T : class, new()
    {
        if (LcfIO.Readable(() => read(LcfValue.Checked(section.Struct, Bytes(section), section.IsTable))) is { } whole) return whole;
        Unreadable.Add(section.Chunk);
        return new T();
    }

    public int SwitchCount => SwitchNames.Length - 1;
    public int VariableCount => VariableNames.Length - 1;

    public string SwitchName(int id) => SwitchNames.At(id, "");
    public string VariableName(int id) => VariableNames.At(id, "");
    public string ItemName(int id) => Items.TryGetValue(id, out var item) ? item.Name : "";
    public string ChipsetName(int id) => Chipsets.TryGetValue(id, out var chipset) ? chipset.Name : "";
}
