using System.Text;

namespace Ayumu_Yumeji.Lcf;

public sealed class Database : DatabaseLists
{
    private LcfFile _lcf = null!;
    private Encoding _encoding = Encoding.UTF8;
    private readonly Dictionary<int, ChunkList> _singles = [];
    private readonly HashSet<int> _changed = [], _unread = [];
    private readonly Dictionary<int, FilePart> _fromFile = [];
    private readonly Dictionary<int, (DbSection Section, ReadOnlyMemory<byte>? Bytes)> _before = [];
    private bool _recording;
    private bool _dirty;
    private int _dirtyAt, _saves;
    private readonly Dictionary<int, (int Version, int Count)> _counts = [];

    private Database() { }

    private Database(Database of) : base(of)
    {
        (File, _encoding, _lcf, _recording) = (of.File, of._encoding, of._lcf.Copy(), true);
        (BattleCommandNames, NewGame, Leader, Version) = (of.BattleCommandNames, of.NewGame, of.Leader, of.Version);
        _unread.UnionWith(of._unread);
        foreach (var (chunk, part) in of._fromFile) _fromFile[chunk] = part;
    }

    internal Database Copy()
    {
        Commit();
        var copy = new Database(this);
        copy.Refresh();
        return copy;
    }

    public StoredFile File { get; internal set; } = null!;
    public bool ReadOnly { get; internal set; }
    public ChunkList Raw => _lcf.Top;
    public Encoding Encoding => _encoding;

    public string[] BattleCommandNames { get; private set; } = [""];
    public IPageState NewGame { get; private set; } = null!;
    internal int Leader { get; private set; } = 1;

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
        foreach (var section in NeededToOpen)
        {
            try { LcfValue.Checked(section.Struct, db.Raw.Get(section.Chunk), section.IsTable); }
            catch (Exception ex) when (LcfIO.Failed(ex)) { throw db.DamagedData(section); }
        }
        db.ReadAll();
        db._lcf.RequireUpTo(db.LastPart.Chunk, path);
        return db;
    }

    private static readonly byte[] NoRecords = [0];
    private static readonly DbSection[] NeededToOpen =
        [DbSections.Switches, DbSections.Variables, DbSections.Items, DbSections.Actors, DbSections.Skills, DbSections.CommonEvents, DbSections.Tilesets, DbSections.System, DbSections.Battle];

    private DbSection LastPart => Is2003 ? DbSections.BattlerAnimations : DbSections.CommonEvents;

    private InvalidDataException DamagedData(DbSection section) => new($"The {section.Label} data in {Path.GetFileName(File.Path)} is damaged.");

    internal void Reencode(Encoding to, ICollection<string> lost)
    {
        RequireWhole();
        Transcode.Database(Raw, _encoding, to, lost);
        _encoding = to;
        lock (Tables) Tables.Clear();
        _singles.Clear();
        ReadAll();
    }

    private void ReadAll()
    {
        foreach (var section in DbSections.All) _unread.Add(section.Chunk);
        Read();
    }

    // Each list is built in full and then swapped in, so other threads never see one change under them.
    private void Read()
    {
        var enc = _encoding;
        if (Unread(DbSections.Switches)) SwitchNames = Names(Raw.Get(DbSections.Switches.Chunk), enc);
        if (Unread(DbSections.Variables)) VariableNames = Names(Raw.Get(DbSections.Variables.Chunk), enc);
        if (Unread(DbSections.Items)) Items = List(DbSections.Items, (id, c) => new ItemInfo(id, c.Str(1, enc), c.Str(2, enc), c.Int(3)));
        if (Unread(DbSections.Actors)) Actors = List(DbSections.Actors, (id, c) => new ActorInfo(id, c.Str(1, enc), c.Int(7, 1), LcfIO.Numbers<short>(c.Get(0x33))));
        if (Unread(DbSections.Skills)) Skills = List(DbSections.Skills, (_, c) => c.Str(1, enc));
        if (Unread(DbSections.CommonEvents)) CommonEvents = List(DbSections.CommonEvents, ReadCommonEvent);
        if (Unread(DbSections.Tilesets))
            Chipsets = List(DbSections.Tilesets, (id, c) => new Chipset
            {
                Id = id,
                Name = c.Str(1, enc),
                File = c.Str(2, enc),
                Terrain = Padded(LcfIO.Numbers<short>(c.Get(3)), 162, (short)1),
                PassLower = Padded(c.Get(4)?.ToArray() ?? [], 162, (byte)0x0F),
                PassUpper = UpperPass(c.Get(5)),
                AnimationType = c.Int(0x0B),
                AnimationSpeed = c.Int(0x0C),
            });

        if (Unread(DbSections.System) || Unread(DbSections.Actors) || Unread(DbSections.Items))
        {
            var system = LcfIO.ReadStruct(Raw.Get(DbSections.System.Chunk));
            Is2003 = system.Int(0x0A) == 2003;
            int[] party = InitialParty(system.Get(0x16));
            NewGame = PageRules.NewGame(party, Actors, Items);
            Leader = party.FirstOrDefault(Actors.ContainsKey, 1);
        }
        if (Unread(DbSections.Battle)) BattleCommandNames = Names(LcfIO.ReadStruct(Raw.Get(DbSections.Battle.Chunk)).Get(0x0A), enc);
        _unread.Clear();
        Version = Versions.Next();
    }

    private bool Unread(DbSection section) => _unread.Contains(section.Chunk);

    private SortedDictionary<int, T> List<T>(DbSection section, Func<int, ChunkList, T> read)
    {
        var list = new SortedDictionary<int, T>();
        foreach (var (id, record) in LcfIO.ReadItems(Raw.Get(section.Chunk))) list[id] = read(id, record);
        return list;
    }

    private CommonEvent ReadCommonEvent(int id, ChunkList record)
    {
        var source = record.Get(CommonCommands.Id) ?? default;
        return new CommonEvent
        {
            Id = id,
            Name = record.Str(1, _encoding),
            Trigger = record.Int(0x0B, 5),
            UsesSwitch = record.Flag(0x0C),
            SwitchId = record.Int(0x0D, 1),
            Source = source,
            Commands = CommonEvents.TryGetValue(id, out var was) && was.Source.Span.SequenceEqual(source.Span) ? was.Commands : EventCommand.ReadList(source),
        };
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
        var items = LcfIO.ReadItems(data);
        var names = new string[FileLimits.Highest(items.Select(item => item.Key), FileLimits.Names) + 1];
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
                if (RecordFields.Same(part.Bytes, Raw.Get(chunk))) _fromFile.Remove(chunk);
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
        if (Damaged(section)) throw DamagedData(section);
    }

    public void Touch(DbSection section)
    {
        if (Damaged(section)) return;
        if (_recording) _before.TryAdd(section.Chunk, (section, Raw.Get(section.Chunk)));
        _changed.Add(section.Chunk);
        _unread.Add(section.Chunk);
        if (!_fromFile.ContainsKey(section.Chunk)) _fromFile[section.Chunk] = new FilePart(section, Raw.Get(section.Chunk));
        Version = Versions.Next();
    }

    public string Name(DbSection section, int id) => Table(section).TryGetValue(id, out var record) ? record.Str(1, _encoding) : "";

    internal string NameOf(string table, int id) => DbSections.Of(table) is { } section ? Name(section, id) : table == "BattleCommand" ? BattleCommandName(id) : "";

    internal int CountOf(string table) => DbSections.Of(table) is { } section ? Count(section) : table == "BattleCommand" ? BattleCommandCount : 0;

    public int Count(DbSection section)
    {
        if (_counts.TryGetValue(section.Chunk, out var kept) && kept.Version == Version) return kept.Count;
        int count = FileLimits.Highest(Table(section).Keys, FileLimits.MostNames);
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

    public void Set(DbSection section, int id, string key, int value)
    {
        LcfValue.SetInt(Table(section)[id], LcfSchema.Struct(section.Struct).Field(key)!, value);
        Touch(section);
    }

    public int Find(DbSection section, string name)
    {
        foreach (int id in Table(section).Keys)
            if (Name(section, id) == name) return id;
        return 0;
    }

    private static readonly FieldDef CommonCommands = LcfSchema.Struct("CommonEvent").Field("event_commands")!;

    public EventCommand[] Commands(int commonEvent)
    {
        if (!Unread(DbSections.CommonEvents)) return CommonEvents.TryGetValue(commonEvent, out var read) ? read.Commands : [];
        return Table(DbSections.CommonEvents).TryGetValue(commonEvent, out var record) ? EventCommand.ReadList(record.Get(CommonCommands.Id)) : [];
    }

    public void SetCommands(int commonEvent, params ReadOnlySpan<EventCommand> commands)
    {
        LcfValue.SetCommands(Table(DbSections.CommonEvents)[commonEvent], CommonCommands, commands.ToArray());
        Touch(DbSections.CommonEvents);
    }

    internal void SetCommand(int commonEvent, int line, EventCommand command)
    {
        var list = Commands(commonEvent);
        SetCommands(commonEvent, [.. list[..line], command, .. list[(line + 1)..]]);
    }

    internal void AddCommands(int commonEvent, EventCommand[] commands) => SetCommands(commonEvent, EventCommand.Ended([.. EventCommand.Body(Commands(commonEvent)), .. commands]));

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
            var (table, single) = (Tables.GetValueOrDefault(chunk), _singles.GetValueOrDefault(chunk));
            if (table is not { Count: > 0 } && single is not { Count: > 0 } && _fromFile.GetValueOrDefault(chunk) is { Bytes: null }) Raw.Drop(chunk);
            else if (table != null) Raw.Set(chunk, LcfIO.ArrayBytes(table));
            else if (single != null) Raw.Set(chunk, LcfIO.StructBytes(single));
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

    public void Refresh()
    {
        if (_unread.Count == 0) return;
        Commit();
        Read();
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
        int saves = Dirty ? _saves + 1 : _saves;
        byte[] bytes = Whole(saves == 0 ? _lcf : Counted(_lcf, Single(DbSections.System).Int(RecordFields.SaveCount) + saves)).ToBytes();
        string? backup = File.Write(ProjectFiles.ForFile(File.Path, bytes, LcfPart.Database, _encoding, Is2003), keep, force, BackAs);
        _saves = saves;
        _fromFile.Clear();
        (_dirtyAt, _dirty) = (Version, false);
        return backup;
    }

    private LcfFile Whole(LcfFile file)
    {
        if (!Is2003 || file.Reaches(LastPart.Chunk)) return file;
        var whole = file.Copy();
        foreach (var section in DbSections.All.Where(section => section.Only2003 && !file.Top.Has(section.Chunk))) whole.Top.Set(section.Chunk, NoRecords);
        return whole;
    }

    private static LcfFile Counted(LcfFile file, int saves)
    {
        var counted = file.Copy();
        var system = LcfIO.ReadStruct(file.Top.Get(DbSections.System.Chunk));
        system.SetInt(RecordFields.SaveCount, saves);
        counted.Top.Set(DbSections.System.Chunk, LcfIO.StructBytes(system));
        return counted;
    }

    private bool BackAs(string under) =>
        LcfIO.Readable(() => LcfFile.Read(ProjectFiles.Read(under, LcfPart.Database, _encoding, Is2003), "LcfDataBase", Path.GetFileName(under))) is { } below &&
        Counted(below, 0).Top.Same(Counted(_lcf, 0).Top);
}
