using System.Text;

namespace Ayumu_Yumeji.Lcf;

public sealed class Database : DatabaseLists
{
    private LcfFile _lcf = null!;
    private Encoding _encoding = Encoding.UTF8;
    private readonly Dictionary<int, ChunkList> _singles = [];
    private readonly HashSet<int> _changed = [];
    private bool _stale;
    private readonly Dictionary<int, FilePart> _fromFile = [];
    private readonly Dictionary<int, (DbSection Section, ReadOnlyMemory<byte>? Bytes)> _before = [];
    private bool _recording;
    private bool _dirty;
    private int _dirtyAt;
    private readonly Dictionary<int, (int Version, int Count)> _counts = [];

    public StoredFile File { get; internal set; } = null!;
    public bool ReadOnly { get; internal set; }
    public ChunkList Raw => _lcf.Top;
    public Encoding Encoding => _encoding;

    public string[] BattleCommandNames { get; private set; } = [""];
    public IPageState NewGame { get; private set; } = null!;

    public static int[] InitialParty(ReadOnlyMemory<byte>? field) => field is { } party ? [.. LcfIO.Numbers<short>(party).Select(id => (int)id)] : [1];

    public string ActorName(int id) => Actors.TryGetValue(id, out var actor) ? actor.Name : "";
    public string SkillName(int id) => Skills.GetValueOrDefault(id, "");
    public string CommonEventName(int id) => CommonEvents.TryGetValue(id, out var ce) ? ce.Name : "";
    public int BattleCommandCount => BattleCommandNames.Length - 1;
    public string BattleCommandName(int id) => BattleCommandNames.At(id, "");

    public static Database Load(string path, Encoding encoding)
    {
        byte[] data = ProjectFiles.Read(path, LcfPart.Database, encoding, false, out var stamp);
        var db = new Database { File = new StoredFile(path, null, stamp), _encoding = encoding, _lcf = LcfFile.Read(data, "LcfDataBase", Path.GetFileName(path)) };
        db.Read();
        return db;
    }

    internal void Reencode(Encoding to, ICollection<string> lost)
    {
        Transcode.Database(Raw, _encoding, to, lost);
        _encoding = to;
        Read();
    }

    // Each list is built in full and then swapped in, so other threads never see one change under them.
    private void Read()
    {
        var enc = _encoding;
        SwitchNames = Names(Raw.Get(0x17), enc);
        VariableNames = Names(Raw.Get(0x18), enc);

        var items = new SortedDictionary<int, ItemInfo>();
        foreach (var (id, c) in LcfIO.ReadItems(Raw.Get(0x0D)))
            items[id] = new ItemInfo(id, c.Str(1, enc), c.Str(2, enc), c.Int(3));
        Items = items;
        var actors = new SortedDictionary<int, ActorInfo>();
        foreach (var (id, c) in LcfIO.ReadItems(Raw.Get(0x0B)))
            actors[id] = new ActorInfo(id, c.Str(1, enc), c.Int(7, 1), LcfIO.Numbers<short>(c.Get(0x33)));
        Actors = actors;
        var skills = new SortedDictionary<int, string>();
        foreach (var (id, c) in LcfIO.ReadItems(Raw.Get(0x0C)))
            skills[id] = c.Str(1, enc);
        Skills = skills;
        var events = new SortedDictionary<int, CommonEvent>();
        foreach (var (id, c) in LcfIO.ReadItems(Raw.Get(0x19)))
            events[id] = new CommonEvent
            {
                Id = id,
                Name = c.Str(1, enc),
                Trigger = c.Int(0x0B, 5),
                UsesSwitch = c.Flag(0x0C),
                SwitchId = c.Int(0x0D, 1),
                Commands = EventCommand.ReadList(c.Get(0x16)),
            };
        CommonEvents = events;
        var chipsets = new SortedDictionary<int, Chipset>();
        foreach (var (id, c) in LcfIO.ReadItems(Raw.Get(0x14)))
            chipsets[id] = new Chipset
            {
                Id = id,
                Name = c.Str(1, enc),
                File = c.Str(2, enc),
                Terrain = Padded(LcfIO.Numbers<short>(c.Get(3)), 162, (short)1),
                PassLower = Padded(c.Get(4)?.ToArray() ?? [], 162, (byte)0x0F),
                PassUpper = UpperPass(c.Get(5)),
                AnimationType = c.Int(0x0B),
                AnimationSpeed = c.Int(0x0C),
            };
        Chipsets = chipsets;

        var system = LcfIO.ReadStruct(Raw.Get(0x16));
        Is2003 = system.Int(0x0A) == 2003;
        NewGame = PageRules.NewGame(InitialParty(system.Get(0x16)), actors, items);
        BattleCommandNames = Names(LcfIO.ReadStruct(Raw.Get(DbSections.Battle.Chunk)).Get(0x0A), enc);
        Version = Versions.Next();
    }

    private static byte[] UpperPass(ReadOnlyMemory<byte>? data)
    {
        if (data is { } bytes) return Padded(bytes.ToArray(), 144, (byte)0x0F);
        var pass = new byte[144];
        Array.Fill(pass, (byte)0x0F);
        pass[0] = 0x1F;
        return pass;
    }

    private static T[] Padded<T>(T[] values, int length, T fill)
    {
        if (values.Length >= length) return values;
        var padded = new T[length];
        Array.Fill(padded, fill);
        values.CopyTo(padded, 0);
        return padded;
    }

    private static string[] Names(ReadOnlyMemory<byte>? data, Encoding enc)
    {
        var items = LcfIO.ReadArray(data);
        var names = new string[FileLimits.Highest(items.Keys, FileLimits.Names) + 1];
        Array.Fill(names, "");
        foreach (var (id, c) in items)
            if (id >= 0 && id < names.Length) names[id] = c.Str(1, enc);
        return names;
    }

    private sealed class FilePart(DbSection section, ReadOnlyMemory<byte>? bytes)
    {
        public readonly DbSection Section = section;
        public readonly ReadOnlyMemory<byte>? Bytes = bytes;
        private SortedDictionary<int, ChunkList>? _records;
        private ChunkList? _single;

        public SortedDictionary<int, ChunkList> Records => _records ??= LcfIO.ReadArray(Bytes);
        public ChunkList Single => _single ??= LcfIO.ReadStruct(Bytes);
    }

    public bool Dirty
    {
        get
        {
            if (_dirtyAt == Version) return _dirty;
            Commit();
            foreach (var (chunk, part) in _fromFile.ToList())
                if (part.Bytes is { } was && Raw.Get(chunk) is { } now && now.Span.SequenceEqual(was.Span)) _fromFile.Remove(chunk);
            (_dirtyAt, _dirty) = (Version, _fromFile.Count > 0);
            return _dirty;
        }
    }

    public int Version { get; private set; }

    public void SetRecording(bool on)
    {
        if (on && !_recording) Commit();
        _recording = on;
    }

    public bool Recorded => _before.Count > 0;

    public List<RecordEdit> TakeEdits()
    {
        Commit();
        List<RecordEdit> edits = [.. _before.Values.Select(was => RecordEdit.Between(was.Section, was.Bytes, Raw.Get(was.Section.Chunk))).OfType<RecordEdit>()];
        _before.Clear();
        return edits;
    }

    private protected override ReadOnlyMemory<byte>? Bytes(DbSection section) => Raw.Get(section.Chunk);

    public ChunkList Single(DbSection section)
    {
        if (!_singles.TryGetValue(section.Chunk, out var single)) _singles[section.Chunk] = single = Read(section, LcfIO.ReadStruct);
        return single;
    }

    public bool Damaged(DbSection section)
    {
        if (section.IsTable) Table(section);
        else Single(section);
        return Unreadable.Contains(section.Chunk);
    }

    internal void RequireWhole()
    {
        foreach (var section in DbSections.All)
            if (Is2003 || !section.Only2003) RequireWhole(section);
    }

    internal void RequireWhole(DbSection section)
    {
        if (Damaged(section)) throw new InvalidDataException($"The {section.Label} data in {Path.GetFileName(File.Path)} is damaged.");
    }

    public void Touch(DbSection section)
    {
        if (Damaged(section)) return;
        if (_recording) _before.TryAdd(section.Chunk, (section, Raw.Get(section.Chunk)));
        _changed.Add(section.Chunk);
        if (!_fromFile.ContainsKey(section.Chunk)) _fromFile[section.Chunk] = new FilePart(section, Raw.Get(section.Chunk));
        _stale = true;
        Version = Versions.Next();
    }

    public string Name(DbSection section, int id) => Table(section).TryGetValue(id, out var record) ? record.Str(1, _encoding) : "";

    internal string NameOf(string table, int id) => DbSections.Of(table) is { } section ? Name(section, id) : table == "BattleCommand" ? BattleCommandName(id) : "";

    internal int CountOf(string table) => DbSections.Of(table) is { } section ? Count(section) : table == "BattleCommand" ? BattleCommandCount : 0;

    public int Count(DbSection section)
    {
        if (_counts.TryGetValue(section.Chunk, out var kept) && kept.Version == Version) return kept.Count;
        int count = FileLimits.Highest(Table(section).Keys, Math.Max(FileLimits.Names, FileLimits.DefaultNames));
        _counts[section.Chunk] = (Version, count);
        return count;
    }

    public void Resize(DbSection section, int count)
    {
        var table = Table(section);
        count = Math.Clamp(count, 1, Math.Max(Count(section), DbSections.Most(section)));
        foreach (int id in table.Keys.Where(id => id > count).ToList()) table.Remove(id);
        for (int id = 1; id <= count; id++) table.TryAdd(id, NewRecord(section));
        Touch(section);
    }

    private ChunkList NewRecord(DbSection section)
    {
        var record = new ChunkList();
        if (section != DbSections.Actors || !Is2003) return record;
        var actor = LcfSchema.Struct("Actor");
        record.Set(actor.Field("parameters")!.Id, LcfIO.NumberBytes<short>(new short[Experience.Levels(true) * 6]));
        record.Set(actor.Field("initial_equipment")!.Id, LcfIO.NumberBytes<short>(new short[5]));
        record.Set(actor.Field("skills")!.Id, LcfIO.ArrayBytes(new SortedDictionary<int, ChunkList>()));
        record.Set(actor.Field("state_ranks")!.Id, []);
        record.Set(actor.Field("attribute_ranks")!.Id, []);
        record.Set(actor.Field("battle_commands")!.Id, LcfIO.NumberBytes<int>(Enumerable.Repeat(-1, Game.BattleCommandSlots + 1).ToArray()));
        return record;
    }

    public ChunkList? Record(DbSection section, int id) => Table(section).TryGetValue(id, out var record) ? new ChunkList(record) : null;

    public void SetName(DbSection section, int id, string name)
    {
        var table = Table(section);
        for (int add = Count(section) + 1; add < id; add++) table[add] = NewRecord(section);
        if (!table.TryGetValue(id, out var record)) table[id] = record = NewRecord(section);
        record.Set(1, _encoding.GetBytes(name));
        Touch(section);
    }

    public void Clear(DbSection section, IEnumerable<int> ids)
    {
        var table = Table(section);
        foreach (int id in ids) table[id] = NewRecord(section);
        Touch(section);
    }

    public void Restore(DbSection section, IEnumerable<(int Id, ChunkList? State)> records)
    {
        if (section.IsTable)
        {
            var table = Table(section);
            foreach (var (id, state) in records)
            {
                if (state == null) table.Remove(id);
                else table[id] = new ChunkList(state);
            }
        }
        else
        {
            var single = Single(section);
            foreach (var (_, state) in records)
            {
                single.Clear();
                single.AddRange(state ?? []);
            }
        }
        Touch(section);
    }

    private void Commit()
    {
        foreach (int chunk in _changed)
        {
            LeaveOut(chunk);
            if (Tables.TryGetValue(chunk, out var table)) Raw.Set(chunk, LcfIO.ArrayBytes(table));
            else if (_singles.TryGetValue(chunk, out var single)) Raw.Set(chunk, LcfIO.StructBytes(single));
        }
        _changed.Clear();
    }

    private void LeaveOut(int chunk)
    {
        if (!_fromFile.TryGetValue(chunk, out var part) || part.Bytes == null) return;
        var fields = LcfSchema.Struct(part.Section.Struct);
        if (Tables.TryGetValue(chunk, out var table))
        {
            foreach (var (id, record) in table)
                if (part.Records.TryGetValue(id, out var was)) LeaveOut(record, was, fields);
        }
        else if (_singles.TryGetValue(chunk, out var single)) LeaveOut(single, part.Single, fields);
    }

    private void LeaveOut(ChunkList record, ChunkList was, StructDef fields)
    {
        for (int i = record.Count - 1; i >= 0; i--)
        {
            var (id, data) = record[i];
            if (!was.Has(id) && fields.Field(id) is { } field && LcfValue.IsDefault(field, data, _encoding, Is2003)) record.RemoveAt(i);
        }
    }

    public bool Refresh()
    {
        if (!_stale) return false;
        _stale = false;
        Commit();
        Read();
        return true;
    }

    public byte[] ToBytes()
    {
        Commit();
        return _lcf.ToBytes();
    }

    public string? Save(int keep, bool force = false)
    {
        if (ReadOnly) throw new ReadOnlyGameException();
        Refresh();
        string? backup = File.Write(ProjectFiles.ForFile(File.Path, ToBytes(), LcfPart.Database, _encoding, Is2003), keep, force);
        _fromFile.Clear();
        (_dirtyAt, _dirty) = (Version, false);
        return backup;
    }
}
