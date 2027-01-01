using System.Text;

namespace Ayumu_Yumeji.Lcf;

public sealed class MapTree
{
    private Encoding _encoding = Encoding.UTF8;
    private bool _is2003;
    private readonly List<int> _order = [];
    private int _active;
    private ChunkList _start = [];
    private byte[] _tail = [];
    private byte[]? _asSaved;

    public StoredFile File { get; internal set; } = null!;
    internal Func<int, bool>? Taken { get; set; }
    public bool ReadOnly { get; internal set; }
    public SortedDictionary<int, MapInfo> Maps { get; } = [];
    public IReadOnlyList<int> Order => _order;
    public bool Dirty
    {
        get;
        private set
        {
            field = value;
            if (value) Edits = Versions.Next();
            else (_asSaved, SavedEdits) = (null, Edits);
        }
    }
    public int Edits { get; private set; }
    public int SavedEdits { get; private set; } = Versions.Next();

    public int StartMap => _start.Int(1);
    public int StartX => _start.Int(2);
    public int StartY => _start.Int(3);

    public static readonly string[] VehicleNames = ["Boat", "Ship", "Airship"];

    public (int Map, int X, int Y) StartOf(int who)
    {
        int place = StartField(who);
        return (_start.Int(place), _start.Int(place + 1), _start.Int(place + 2));
    }

    private static int StartField(int who) => 1 + 10 * Math.Clamp(who, 0, 3);

    private void RequireWholeStarts()
    {
        for (int who = 0; who <= VehicleNames.Length; who++) StartOf(who);
    }

    public MapInfo? MusicOf(int map) => Deciding(map, static info => info.MusicType) is { MusicType: MapInfo.OwnMusic } info ? info : null;

    internal bool Allows(int map, Func<MapInfo, int> access) => Deciding(map, access) is not { } info || access(info) != MapInfo.Disabled;

    private MapInfo? Deciding(int map, Func<MapInfo, int> setting) => Maps.Upwards(map).TakeWhile(static info => info.IsMap).FirstOrDefault(info => setting(info) != MapInfo.AsParent);

    public string Name(int id) => Maps.TryGetValue(id, out var info) ? info.Name : "";

    public static MapTree Load(string path, Encoding encoding, bool is2003 = false)
    {
        byte[] data = ProjectFiles.Read(path, LcfPart.Tree, encoding, is2003, out var stamp);
        int pos = 0;
        string header = LcfIO.ReadHeader(data, ref pos);
        if (header != "LcfMapTree") throw new InvalidDataException($"{Path.GetFileName(path)} is not a map tree file.");

        var tree = new MapTree { File = new StoredFile(path, null, stamp), _encoding = encoding, _is2003 = is2003 };
        ReadOnlySpan<byte> span = data;
        foreach (var (id, c) in LcfIO.ReadArray(data, ref pos))
        {
            var info = new MapInfo { Id = id, Raw = c };
            tree.Read(info);
            tree.Maps[id] = info;
        }
        for (int left = Ber.Read(span, ref pos); left > 0; left--) tree._order.Add(Ber.Read(span, ref pos));
        tree._active = Ber.Read(span, ref pos);
        tree._start = LcfIO.ReadStruct(data, ref pos, out bool ended);
        tree._tail = span[pos..].ToArray();
        if (!ended || (tree._start.Count == 0 && tree._tail.Length > 0)) throw LcfFile.CutOff(path);
        tree.RequireWholeStarts();
        tree.Link();
        return tree;
    }

    internal void Reencode(Encoding to, ICollection<string> lost)
    {
        foreach (var info in Maps.Values)
        {
            var moved = Transcode.TreeFields(info.Raw, _encoding, to, lost);
            if (moved.Get(1) is { } name) moved.Set(1, Transcode.Text(name, _encoding, to, lost));
            info.Raw.Clear();
            info.Raw.AddRange(moved);
            Read(info, to);
        }
        _encoding = to;
    }

    public static MapTree Empty(string path, Encoding encoding, string title)
    {
        var tree = new MapTree { File = new StoredFile(path, null, FileStamp.None), _encoding = encoding, Dirty = true };
        var root = new ChunkList();
        root.Set(1, encoding.GetBytes(title));
        root.SetInt(4, 0);
        root.SetInt(7, 1);
        Defaults(root);
        var info = new MapInfo { Id = 0, Raw = root };
        tree.Read(info);
        tree.Maps[0] = info;
        tree._order.Add(0);
        return tree;
    }

    public static MapInfo Info(ChunkList fields, Encoding encoding)
    {
        var info = new MapInfo { Raw = fields };
        Read(info, encoding);
        return info;
    }

    private void Read(MapInfo info) => Read(info, _encoding);

    private static void Read(MapInfo info, Encoding encoding)
    {
        var c = info.Raw;
        c.RequireNumbers(3);
        info.Name = c.Str(1, encoding);
        info.Parent = c.Int(2);
        info.Type = c.Int(4);
        info.MusicType = c.Int(0x0B);
        info.MusicSound = LcfIO.ReadStruct(LcfValue.Checked("Music", c.Get(0x0C)));
        info.Music = info.MusicSound.Str(1, encoding);
        info.Teleport = c.Int(0x1F);
        info.Escape = c.Int(0x20);
        info.Save = c.Int(0x21);
        info.BackgroundType = c.Int(0x15);
        info.Background = c.Str(0x16, encoding);
        info.Encounters = [.. LcfIO.ReadArray(c.Get(0x29)).Values.Select(e => e.Int(1, 1))];
        info.EncounterSteps = c.Int(0x2C, DefaultSteps);
        info.Area = LcfIO.Numbers<int>(c.Get(0x33)) is [int left, int top, int right, int bottom] ? (left, top, right, bottom) : default;
    }

    public const int MostId = 9999, DefaultSteps = 25;

    private void Link()
    {
        foreach (var info in Maps.Values) info.Children.Clear();
        var rank = new Dictionary<int, int>();
        for (int i = 0; i < _order.Count; i++) rank.TryAdd(_order[i], i);
        foreach (var info in Maps.Values.OrderBy(m => rank.GetValueOrDefault(m.Id, int.MaxValue)).ThenBy(m => m.Id))
            ParentOf(info.Id)?.Children.Add(info.Id);
    }

    public MapInfo? ParentOf(int id) =>
        id != 0 && Maps.TryGetValue(id, out var info) ? Above(info) ?? Maps.GetValueOrDefault(0) : null;

    private MapInfo? Above(MapInfo info) => Maps.Upwards(info.Parent).Contains(info) ? null : Maps.GetValueOrDefault(info.Parent);

    private static void PutUnder(ChunkList c, int parent)
    {
        if (parent != 0) c.SetInt(2, parent);
        else c.Drop(2);
    }

    private static void Defaults(ChunkList c)
    {
        c.SetInt(0x0B, 0);
        var music = new ChunkList();
        music.Set(1, Encoding.ASCII.GetBytes(Words.Silence));
        c.Set(0x0C, LcfIO.StructBytes(music));
        c.SetInt(0x15, 0);
        c.SetInt(0x1F, 0);
        c.SetInt(0x20, 0);
        c.SetInt(0x21, 0);
        c.Set(0x29, [0]);
        c.Set(0x33, new byte[16]);
    }

    public int MapOf(int id) => Maps.Upwards(id).FirstOrDefault(info => !info.IsArea)?.Id ?? id;

    public bool IsUnder(int id, int above) => Maps.Upwards(id).Skip(1).Any(info => info.Id == above);

    public List<int> Subtree(int id)
    {
        var all = new List<int>();
        var seen = new HashSet<int>();
        void Walk(int node)
        {
            if (!seen.Add(node)) return;
            all.Add(node);
            if (Maps.TryGetValue(node, out var info))
                foreach (int child in info.Children) Walk(child);
        }
        Walk(id);
        return all;
    }

    public int FreeId()
    {
        int id = 1;
        while (!IsFree(id)) id++;
        return id;
    }

    internal bool IsFree(int id) => !Maps.ContainsKey(id) && Taken?.Invoke(id) != true;

    public MapInfo Add(int parent, string name, ChunkList? fields = null)
    {
        if (!Maps.ContainsKey(parent)) parent = 0;
        var c = fields == null ? new ChunkList() : new ChunkList(fields);
        if (fields == null) Defaults(c);
        return AddNode(parent, name, 1, c);
    }

    public MapInfo? AddArea(int map, string name, int left, int top, int right, int bottom)
    {
        if (!Maps.TryGetValue(map, out var on) || !on.IsMap) return null;
        var c = new ChunkList();
        Defaults(c);
        c.Set(0x33, LcfIO.NumberBytes<int>([left, top, right, bottom]));
        return AddNode(map, name, 2, c);
    }

    internal void Put(int id, int parent, ChunkList c) => AddNode(parent, c.Str(1, _encoding), c.Int(4), c, id);

    internal void Replace(int id, ChunkList c)
    {
        var info = Maps[id];
        var moving = Subtree(id);
        int parent = Maps.ContainsKey(c.Int(2)) && !moving.Contains(c.Int(2)) ? c.Int(2) : 0;
        bool moved = parent != info.Parent;
        PutUnder(c, parent);
        info.Raw.Clear();
        info.Raw.AddRange(c);
        Read(info);
        if (moved)
        {
            _order.RemoveAll(moving.Contains);
            Link();
            int after = _order.IndexOf(Subtree(parent).Where(node => !moving.Contains(node)).Last());
            _order.InsertRange(after < 0 ? _order.Count : after + 1, moving);
        }
        Link();
        foreach (int node in moving) Maps[node].Raw.SetInt(3, Maps.Depth(node));
        Dirty = true;
    }

    private MapInfo AddNode(int parent, string name, int type, ChunkList c, int id = 0)
    {
        if (id == 0) id = FreeId();
        c.Set(1, _encoding.GetBytes(name));
        PutUnder(c, parent);
        c.SetInt(3, Maps.Depth(parent) + 1);
        c.SetInt(4, type);
        var info = new MapInfo { Id = id, Raw = c };
        Read(info);
        Maps[id] = info;
        int after = _order.IndexOf(Subtree(parent)[^1]);
        _order.Insert(after < 0 ? _order.Count : after + 1, id);
        Link();
        Dirty = true;
        return info;
    }

    public List<int> Remove(int id)
    {
        if (id == 0 || !Maps.ContainsKey(id)) return [];
        var gone = Subtree(id);
        int parent = Maps[id].Parent;
        foreach (int node in gone) Maps.Remove(node);
        _order.RemoveAll(gone.Contains);
        if (gone.Contains(_active)) _active = parent;
        for (int who = 0; who <= VehicleNames.Length; who++)
            if (gone.Contains(StartOf(who).Map)) SetStartOf(who, 0, 0, 0);
        Link();
        Dirty = true;
        return gone;
    }

    public void Rename(int id, string name)
    {
        if (!Maps.TryGetValue(id, out var info) || info.Name == name) return;
        info.Raw.Set(1, _encoding.GetBytes(name));
        info.Name = name;
        Dirty = true;
    }

    public void SetMusic(int id, int type, string file)
    {
        if (!Maps.TryGetValue(id, out var info) || (info.MusicType == type && info.Music == file)) return;
        info.Raw.SetInt(0x0B, type);
        info.MusicSound.Set(1, _encoding.GetBytes(file.Length == 0 ? Words.Silence : file));
        StoreMusic(info);
    }

    public void SetMusicValue(int id, FieldDef field, int value)
    {
        if (!Maps.TryGetValue(id, out var info) || LcfValue.Int(info.MusicSound, field, is2003: false) == value) return;
        LcfValue.SetInt(info.MusicSound, field, value);
        StoreMusic(info);
    }

    private void StoreMusic(MapInfo info)
    {
        info.Raw.Set(0x0C, LcfIO.StructBytes(info.MusicSound));
        Read(info);
        Dirty = true;
    }

    public void SetAccess(int id, int teleport, int escape, int save)
    {
        if (!Maps.TryGetValue(id, out var info) || (info.Teleport, info.Escape, info.Save) == (teleport, escape, save)) return;
        info.Raw.SetInt(0x1F, teleport);
        info.Raw.SetInt(0x20, escape);
        info.Raw.SetInt(0x21, save);
        Read(info);
        Dirty = true;
    }

    public void SetBackground(int id, int type, string file)
    {
        if (!Maps.TryGetValue(id, out var info) || (info.BackgroundType == type && info.Background == file)) return;
        info.Raw.SetInt(0x15, type);
        if (file.Length > 0) info.Raw.Set(0x16, _encoding.GetBytes(file));
        else info.Raw.Drop(0x16);
        Read(info);
        Dirty = true;
    }

    public void SetEncounters(int id, IReadOnlyList<int> troops)
    {
        if (!Maps.TryGetValue(id, out var info) || info.Encounters.SequenceEqual(troops)) return;
        var met = new SortedDictionary<int, ChunkList>();
        for (int i = 0; i < troops.Count; i++)
        {
            var one = new ChunkList();
            one.SetInt(1, troops[i]);
            met[i + 1] = one;
        }
        info.Raw.Set(0x29, LcfIO.ArrayBytes(met));
        Read(info);
        Dirty = true;
    }

    public void SetEncounterSteps(int id, int steps)
    {
        if (!Maps.TryGetValue(id, out var info) || info.EncounterSteps == steps) return;
        if (steps == DefaultSteps) info.Raw.Drop(0x2C);
        else info.Raw.SetInt(0x2C, steps);
        Read(info);
        Dirty = true;
    }

    public void SetArea(int id, int left, int top, int right, int bottom)
    {
        if (!Maps.TryGetValue(id, out var info) || !info.IsArea || info.Area == (left, top, right, bottom)) return;
        info.Raw.Set(0x33, LcfIO.NumberBytes<int>([left, top, right, bottom]));
        Read(info);
        Dirty = true;
    }

    public bool CanMove(int id, int parent) =>
        Maps.ContainsKey(0) && ParentOf(id) is { } from && Maps.TryGetValue(parent, out var to) && !to.IsArea &&
        (Maps[id].IsArea ? from.Id == parent : id != parent && !IsUnder(parent, id));

    public bool Move(int id, int parent, int before)
    {
        if (!CanMove(id, parent)) return false;
        var (from, to) = (ParentOf(id)!.Children, Maps[parent].Children);
        int was = from.IndexOf(id), at = to.Contains(before) ? to.IndexOf(before) : to.Count;
        if (ReferenceEquals(from, to))
        {
            if (at == was || at == was + 1) return false;
            if (at > was) at--;
        }
        if (!Dirty) _asSaved = ToBytes();
        from.RemoveAt(was);
        to.Insert(at, id);
        PutUnder(Maps[id].Raw, parent);
        Maps[id].Parent = parent;
        OrderAsListed();
        Link();
        OrderAsListed();
        foreach (int node in Subtree(id)) Maps[node].Raw.SetInt(3, Maps.Depth(node));
        Dirty = true;
        if (_asSaved.AsSpan().SequenceEqual(ToBytes())) Dirty = false;
        return true;
    }

    private void OrderAsListed()
    {
        int[] listed = [.. Subtree(0).Union(Maps.Keys)];
        _order.Clear();
        _order.AddRange(listed);
    }

    public void SetStartOf(int who, int map, int x, int y)
    {
        if (StartOf(who) == (map, x, y)) return;
        int place = StartField(who);
        _start.SetInt(place, map);
        _start.SetInt(place + 1, x);
        _start.SetInt(place + 2, y);
        Dirty = true;
    }

    public void ShiftStarts(int map, int dx, int dy, int width, int height)
    {
        foreach (int place in (ReadOnlySpan<int>)[0x01, 0x0B, 0x15, 0x1F])
        {
            int x = _start.Int(place + 1), y = _start.Int(place + 2);
            if (_start.Int(place) != map || x < 0 || y < 0 || x >= width || y >= height) continue;
            int toX = Map.Wrapped(x + dx, width), toY = Map.Wrapped(y + dy, height);
            if ((toX, toY) == (x, y)) continue;
            _start.SetInt(place + 1, toX);
            _start.SetInt(place + 2, toY);
            Dirty = true;
        }
    }

    public byte[] ToBytes()
    {
        using var ms = new MemoryStream();
        LcfIO.WriteHeader(ms, "LcfMapTree");
        var nodes = new SortedDictionary<int, ChunkList>();
        foreach (var (id, info) in Maps) nodes[id] = info.Raw;
        ms.Write(LcfIO.ArrayBytes(nodes));
        Ber.Write(ms, _order.Count);
        foreach (int id in _order) Ber.Write(ms, id);
        Ber.Write(ms, _active);
        LcfIO.WriteStruct(ms, _start);
        ms.Write(_tail);
        return ms.ToArray();
    }

    public string? Save(int keep, bool force = false)
    {
        if (ReadOnly) throw new ReadOnlyGameException();
        string? backup = File.Write(ProjectFiles.ForFile(File.Path, ToBytes(), LcfPart.Tree, _encoding, _is2003), keep, force);
        Dirty = false;
        return backup;
    }

    public sealed class Snapshot
    {
        internal readonly (MapInfo Info, ChunkList Raw)[] Nodes;
        internal readonly int[] Order;
        internal readonly int Active, Edits;
        internal readonly ChunkList Start;
        internal readonly bool Dirty;

        internal Snapshot(MapTree tree)
        {
            Nodes = [.. tree.Maps.Values.Select(info => (info, new ChunkList(info.Raw)))];
            Order = [.. tree._order];
            (Active, Edits, Start, Dirty) = (tree._active, tree.Edits, new ChunkList(tree._start), tree.Dirty);
        }
    }

    public Snapshot Take() => new(this);

    internal void MarkChanged() => Dirty = true;

    public void Restore(Snapshot snapshot)
    {
        Maps.Clear();
        foreach (var (info, raw) in snapshot.Nodes)
        {
            info.Raw.Clear();
            info.Raw.AddRange(raw);
            Read(info);
            Maps[info.Id] = info;
        }
        _order.Clear();
        _order.AddRange(snapshot.Order);
        (_active, _start, Dirty) = (snapshot.Active, new ChunkList(snapshot.Start), snapshot.Dirty);
        Edits = snapshot.Edits;
        Link();
    }
}
