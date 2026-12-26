using System.Globalization;
using System.Text;

namespace Ayumu_Yumeji.Lcf;

public readonly record struct MapSettings(int ChipsetId, int ScrollType, bool HasParallax, string ParallaxName, bool ParallaxLoopX,
                                          bool ParallaxLoopY, bool ParallaxAutoX, int ParallaxSpeedX, bool ParallaxAutoY, int ParallaxSpeedY);

public sealed partial class Map
{
    public int Id { get; init; }
    public StoredFile File { get; internal set; } = null!;
    private LcfFile _lcf = null!;
    private Encoding _encoding = Encoding.UTF8;
    public ChunkList Raw => _lcf.Top;
    public int ChipsetId { get; private set; } = 1;
    public int Width { get; private set; } = 20;
    public int Height { get; private set; } = 15;
    public int ScrollType { get; private set; }
    public bool HasParallax { get; private set; }
    public string ParallaxName { get; private set; } = "";
    public bool ParallaxLoopX { get; private set; }
    public bool ParallaxLoopY { get; private set; }
    public bool ParallaxAutoX { get; private set; }
    public bool ParallaxAutoY { get; private set; }
    public int ParallaxSpeedX { get; private set; }
    public int ParallaxSpeedY { get; private set; }
    private ushort[]? _lower, _upper;
    private bool _settingsChanged;
    private bool _is2003;
    private bool _counted;
    private int _steamSaveCount;

    public ushort[] Lower
    {
        get => _lower ?? Interlocked.CompareExchange(ref _lower, Layer(Raw.Get(0x47), Width * Height, 0), null) ?? _lower!;
        private set => _lower = value;
    }

    public ushort[] Upper
    {
        get => _upper ?? Interlocked.CompareExchange(ref _upper, Layer(Raw.Get(0x48), Width * Height, TileId.Upper), null) ?? _upper!;
        private set => _upper = value;
    }

    public SortedDictionary<int, MapEvent> Events { get; private set; } = [];
    public int SaveCount { get; private set; }
    public int Version { get; private set; }

    public bool Dirty
    {
        get;
        private set
        {
            field = value;
            if (value) Version++;
        }
    }

    public bool LoopsVertically => (ScrollType & 1) != 0;
    public bool LoopsHorizontally => (ScrollType & 2) != 0;

    public static Map Load(string path, int id, Encoding encoding, bool is2003 = false)
    {
        byte[] own = [];
        return Load(path, id, encoding, is2003, ref own);
    }

    internal static Map Load(string path, int id, Encoding encoding, bool is2003, ref byte[] buffer)
    {
        var lcf = LcfFile.Read(ProjectFiles.Read(path, LcfPart.Map, encoding, is2003, ref buffer, out var stamp), "LcfMapUnit", Path.GetFileName(path));
        var map = new Map { Id = id, File = new StoredFile(path, null, stamp), _lcf = lcf, _encoding = encoding, _is2003 = is2003 };
        map.Read(encoding);
        return map;
    }

    public void Reencode(Encoding to, ICollection<string>? lost)
    {
        var from = _encoding;
        if (!Transcode.Same(from, to))
        {
            foreach (var ev in Events.Values) Reencode(ev, from, to, lost);
            ParallaxName = Transcode.Text(ParallaxName, to, lost);
            _encoding = to;
            Dirty = _settingsChanged = true;
        }
        foreach (var ev in Events.Values) Touch(ev);
    }

    public static void Reencode(MapEvent ev, Encoding from, Encoding to, ICollection<string>? lost)
    {
        if (Transcode.Same(from, to)) return;
        ev.Name = Transcode.Text(ev.Name, to, lost);
        foreach (var page in ev.Pages)
        {
            page.Commands = Transcode.Commands(page.Commands, from, to, lost);
            page.CharSet = Transcode.Text(page.CharSet, to, lost);
            var route = page.Route(from);
            if (!route.Steps.Exists(step => step.Text.Length > 0)) continue;
            foreach (var step in route.Steps) Transcode.Step(step, to, lost);
            page.SetRoute(route, to);
        }
    }

    public static Map FromBytes(byte[] lcf, string path, int id, Encoding encoding, bool is2003 = false)
    {
        var map = new Map
        {
            Id = id, File = new StoredFile(path, null, FileStamp.None), _lcf = LcfFile.Read(lcf, "LcfMapUnit", Path.GetFileName(path)), _encoding = encoding, _is2003 = is2003,
        };
        map.Read(encoding);
        return map;
    }

    public string? Save(int keep, bool force = false)
    {
        string? backup = File.Write(FileBytes(), keep, force, BackAs);
        MarkSaved();
        return backup;
    }

    public static byte[] NewFile(int chipset, int width, int height, int ground = 0)
    {
        var top = new ChunkList();
        if (chipset != 1) top.SetInt(1, chipset);
        if (width != 20) top.SetInt(2, width);
        if (height != 15) top.SetInt(3, height);
        top.SetInt(0x0B, 0);
        var tiles = new ushort[width * height];
        Array.Fill(tiles, (ushort)ground);
        top.Set(0x47, LcfIO.NumberBytes<ushort>(tiles));
        Array.Fill(tiles, (ushort)TileId.Upper);
        top.Set(0x48, LcfIO.NumberBytes<ushort>(tiles));
        top.Set(0x51, [0]);
        top.SetInt(0x5B, 1);
        return FileOf(top);
    }

    internal static byte[] FileOf(ChunkList top)
    {
        using var ms = new MemoryStream();
        LcfIO.WriteHeader(ms, "LcfMapUnit");
        LcfIO.WriteStruct(ms, top);
        return ms.ToArray();
    }

    private void Read(Encoding enc)
    {
        _lcf.RequireUpTo(0x5B, File.Path);
        ChipsetId = Raw.Int(1, 1);
        Width = Raw.Int(2, 20);
        Height = Raw.Int(3, 15);
        if (Width < 1 || Height < 1) throw new InvalidDataException($"The map's size, {Width} x {Height}, is not one a map can have.");
        if ((long)Width * Height > FileLimits.MapSquares)
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"The map has {Width} x {Height} squares, more than the {FileLimits.MapSquares:N0} allowed in Settings under Performance."));
        foreach (int layer in (ReadOnlySpan<int>)[0x47, 0x48])
            if (Raw.Get(layer) is { Length: > 0 } tiles && tiles.Length != Width * Height * sizeof(ushort))
                throw new InvalidDataException($"The map's tiles don't fit its size, {Width} x {Height}.");
        ScrollType = Raw.Int(0x0B);
        HasParallax = Raw.Flag(0x1F);
        ParallaxName = Raw.Str(0x20, enc);
        ParallaxLoopX = Raw.Flag(0x21);
        ParallaxLoopY = Raw.Flag(0x22);
        ParallaxAutoX = Raw.Flag(0x23);
        ParallaxSpeedX = Raw.Int(0x24);
        ParallaxAutoY = Raw.Flag(0x25);
        ParallaxSpeedY = Raw.Int(0x26);
        SaveCount = Raw.Int(0x5B);
        _steamSaveCount = Raw.Int(0x5A);
        RequireWholeDungeon();

        foreach (var ev in new EventReader(enc).Read(Raw.Get(0x51))) Events.Add(ev.Id, ev);
    }

    private static ushort[] Layer(ReadOnlyMemory<byte>? data, int cells, ushort blank)
    {
        if (data is { Length: > 0 }) return LcfIO.Numbers<ushort>(data);
        var layer = new ushort[cells];
        Array.Fill(layer, blank);
        return layer;
    }

    public bool Holds(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height;

    public static int Wrapped(int at, int side)
    {
        if ((uint)at < (uint)side) return at;
        int rest = at % side;
        return rest < 0 ? rest + side : rest;
    }

    public (int X, int Y) Square(int x, int y, bool around = true) =>
        (around && LoopsHorizontally ? Wrapped(x, Width) : x, around && LoopsVertically ? Wrapped(y, Height) : y);

    public (int X, int Y, int Width, int Height)? Part((int X, int Y, int Width, int Height) area, bool around)
    {
        static (int From, int Length) Along(int from, int length, int side, bool loops) =>
            loops ? (from, Math.Min(length, side)) : (Math.Max(0, from), Math.Min(side, from + length) - Math.Max(0, from));

        var (x, width) = Along(area.X, area.Width, Width, around && LoopsHorizontally);
        var (y, height) = Along(area.Y, area.Height, Height, around && LoopsVertically);
        return width > 0 && height > 0 ? (x, y, width, height) : null;
    }

    public ushort LowerAt(int x, int y) => Lower[x + y * Width];
    public ushort UpperAt(int x, int y) => Upper[x + y * Width];

    public void SetLower(int x, int y, ushort tile)
    {
        if (Lower[x + y * Width] == tile) return;
        Lower[x + y * Width] = tile;
        Dirty = true;
    }

    public void SetUpper(int x, int y, ushort tile)
    {
        if (Upper[x + y * Width] == tile) return;
        Upper[x + y * Width] = tile;
        Dirty = true;
    }

    public void Touch(MapEvent ev)
    {
        ev.Changed = true;
        Dirty = true;
    }

    public MapSettings Settings => new(ChipsetId, ScrollType, HasParallax, ParallaxName, ParallaxLoopX, ParallaxLoopY,
                                       ParallaxAutoX, ParallaxSpeedX, ParallaxAutoY, ParallaxSpeedY);

    public void Set(MapSettings to)
    {
        if (to == Settings) return;
        (ChipsetId, ScrollType, HasParallax, ParallaxName, ParallaxLoopX, ParallaxLoopY) =
            (to.ChipsetId, to.ScrollType, to.HasParallax, to.ParallaxName, to.ParallaxLoopX, to.ParallaxLoopY);
        (ParallaxAutoX, ParallaxSpeedX, ParallaxAutoY, ParallaxSpeedY) = (to.ParallaxAutoX, to.ParallaxSpeedX, to.ParallaxAutoY, to.ParallaxSpeedY);
        Dirty = _settingsChanged = true;
    }

    public static (int Width, int Height) Allowed(int width, int height, int ownWidth = 0, int ownHeight = 0)
    {
        static int Side(int size, int own) => Math.Max(FileLimits.Side(size), Math.Min(size, own));
        long squares = Math.Max(FileLimits.MapSquares, (long)ownWidth * ownHeight);
        width = (int)Math.Min(Side(width, ownWidth), squares);
        return (width, (int)Math.Min(Side(height, ownHeight), squares / width));
    }

    public void Resize(int width, int height, ushort lowerFill)
    {
        (width, height) = Allowed(width, height, Width, Height);
        if (width == Width && height == Height) return;
        ushort[] lower = new ushort[width * height], upper = new ushort[width * height];
        Array.Fill(lower, lowerFill);
        Array.Fill(upper, (ushort)TileId.Upper);
        for (int y = 0; y < Math.Min(height, Height); y++)
        {
            int span = Math.Min(width, Width);
            Lower.AsSpan(y * Width, span).CopyTo(lower.AsSpan(y * width));
            Upper.AsSpan(y * Width, span).CopyTo(upper.AsSpan(y * width));
        }
        (Lower, Upper, Width, Height) = (lower, upper, width, height);
        Dirty = _settingsChanged = true;
    }

    public void SetLayers(int width, int height, ushort[] lower, ushort[] upper)
    {
        (Width, Height, Lower, Upper) = (width, height, lower, upper);
        Dirty = _settingsChanged = true;
    }

    public DungeonSettings Dungeon => Lcf.Dungeon.Read(Raw, out _);

    private void RequireWholeDungeon() => _ = Dungeon;

    public (int Id, ReadOnlyMemory<byte>? Data)[] DungeonFields() => [.. Lcf.Dungeon.Fields.Select(id => (id, Raw.Get(id)))];

    public void SetDungeonFields((int Id, ReadOnlyMemory<byte>? Data)[] fields)
    {
        foreach (var (id, data) in fields)
        {
            if (data is not { } bytes) Raw.Drop(id);
            else Raw.Set(id, bytes);
        }
        Dirty = true;
    }

    internal void SetRaw(int[] except, ChunkList from)
    {
        Raw.Replace(except, from);
        Dirty = true;
    }

    public void SetDungeon(DungeonSettings settings)
    {
        Lcf.Dungeon.Write(Raw, settings);
        Dirty = true;
    }

    public bool Shift(int dx, int dy)
    {
        int right = Wrapped(dx, Width), down = Wrapped(dy, Height);
        bool changed = false;
        if (right != 0 || down != 0)
        {
            ushort[] lower = new ushort[Lower.Length], upper = new ushort[Upper.Length];
            for (int y = 0; y < Height; y++)
            {
                int row = (y + down) % Height * Width;
                for (int x = 0; x < Width; x++)
                {
                    int to = row + (x + right) % Width;
                    lower[to] = Lower[x + y * Width];
                    upper[to] = Upper[x + y * Width];
                }
            }
            changed = !lower.AsSpan().SequenceEqual(Lower) || !upper.AsSpan().SequenceEqual(Upper);
            if (changed) (Lower, Upper, Dirty) = (lower, upper, true);
        }
        foreach (var ev in Events.Values)
        {
            int x = Wrapped(ev.X + dx, Width), y = Wrapped(ev.Y + dy, Height);
            if ((x, y) == (ev.X, ev.Y)) continue;
            MoveEvent(ev, x, y);
            changed = true;
        }
        return changed;
    }

    private static void Put(ChunkList raw, int id, int value, int fallback, bool always = false)
    {
        if (raw.Int(id, fallback) == value) return;
        if (value == fallback && !always) raw.Drop(id);
        else raw.SetInt(id, value);
    }

    private void Put(ChunkList raw, int id, string value)
    {
        if (raw.Str(id, _encoding) == value) return;
        if (value.Length == 0) raw.Drop(id);
        else raw.Set(id, _encoding.GetBytes(value));
    }

    private ChunkList PageFields(EventPage page)
    {
        var raw = page.Raw;
        var cond = LcfIO.ReadStruct(raw.Get(2));
        var c = page.Condition;
        Put(cond, 1, c.Flags, 0, always: true);
        Put(cond, 2, c.SwitchA, 1);
        Put(cond, 3, c.SwitchB, 1);
        Put(cond, 4, c.Variable, 1);
        Put(cond, 5, c.Value, 0);
        Put(cond, 6, c.Item, 1);
        Put(cond, 7, c.Actor, 1, always: true);
        Put(cond, 8, c.Timer, 0);
        Put(cond, 9, c.Timer2, 0);
        Put(cond, 10, c.Operator, 1);
        raw.Set(2, LcfIO.StructBytes(cond));
        Put(raw, 0x15, page.CharSet);
        Put(raw, 0x16, page.CharIndex, 0);
        Put(raw, 0x17, page.Direction, 2, always: true);
        Put(raw, 0x18, page.Pattern, 1);
        Put(raw, 0x19, page.Translucent ? 1 : 0, 0, always: true);
        raw.SetInt(0x1F, page.MoveType);
        Put(raw, 0x20, page.MoveFrequency, 3);
        Put(raw, 0x21, page.Trigger, 0, always: true);
        Put(raw, 0x22, page.Layer, 0, always: true);
        Put(raw, 0x23, page.NoOverlap ? 1 : 0, 0, always: true);
        Put(raw, 0x24, page.AnimationType, 0, always: true);
        Put(raw, 0x25, page.MoveSpeed, 3);
        if (!raw.Has(EventPage.RouteField)) raw.Set(EventPage.RouteField, [0x0C, 0x00, 0x00]);
        page.Commands = EventCommand.Ended(page.Commands);
        byte[] list = EventCommand.WriteList(page.Commands);
        raw.SetInt(0x33, list.Length);
        raw.Set(0x34, list);
        return raw;
    }

    private void Commit(MapEvent ev)
    {
        Put(ev.Raw, 1, ev.Name);
        Put(ev.Raw, 2, ev.X, 0);
        Put(ev.Raw, 3, ev.Y, 0);
        var pages = new SortedDictionary<int, ChunkList>();
        for (int i = 0; i < ev.Pages.Count; i++)
        {
            ev.Pages[i].Number = i + 1;
            pages[i + 1] = PageFields(ev.Pages[i]);
        }
        ev.Raw.Set(5, LcfIO.ArrayBytes(pages));
        ev.Changed = false;
    }

    public byte[] ToBytes()
    {
        if (Dirty)
        {
            if (_settingsChanged)
            {
                Put(Raw, 1, ChipsetId, 1);
                Put(Raw, 2, Width, 20);
                Put(Raw, 3, Height, 15);
                Put(Raw, 0x0B, ScrollType, 0, always: true);
                Put(Raw, 0x1F, HasParallax ? 1 : 0, 0);
                Put(Raw, 0x20, ParallaxName);
                Put(Raw, 0x21, ParallaxLoopX ? 1 : 0, 0);
                Put(Raw, 0x22, ParallaxLoopY ? 1 : 0, 0);
                Put(Raw, 0x23, ParallaxAutoX ? 1 : 0, 0);
                Put(Raw, 0x24, ParallaxSpeedX, 0);
                Put(Raw, 0x25, ParallaxAutoY ? 1 : 0, 0);
                Put(Raw, 0x26, ParallaxSpeedY, 0);
                _settingsChanged = false;
            }
            Raw.Set(0x47, LcfIO.NumberBytes<ushort>(Lower));
            Raw.Set(0x48, LcfIO.NumberBytes<ushort>(Upper));
            var events = new SortedDictionary<int, ChunkList>();
            foreach (var (id, ev) in Events)
            {
                if (ev.Changed) Commit(ev);
                events[id] = ev.Raw;
            }
            Raw.Set(0x51, LcfIO.ArrayBytes(events));
            if (!_counted)
            {
                SaveCount++;
                Raw.SetInt(0x5B, SaveCount);
                if (Raw.Has(0x5A)) Raw.SetInt(0x5A, ++_steamSaveCount);
                _counted = true;
            }
        }
        return _lcf.ToBytes();
    }

    public byte[] FileBytes() => ProjectFiles.ForFile(File.Path, ToBytes(), LcfPart.Map, _encoding, _is2003);

    private bool BackAs(string under) =>
        LcfIO.Readable(() => LcfFile.Read(ProjectFiles.Read(under, LcfPart.Map, _encoding, _is2003), "LcfMapUnit", Path.GetFileName(under)).Top) is { } below &&
        below.Except(SaveCounts).Same(Raw.Except(SaveCounts));

    private static readonly int[] SaveCounts = [0x5A, 0x5B];

    public void MarkSaved()
    {
        Dirty = false;
        _counted = false;
    }

    public void MarkUnchanged() => Dirty = false;
}
