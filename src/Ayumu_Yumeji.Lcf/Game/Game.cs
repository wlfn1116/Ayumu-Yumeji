using System.Text;

namespace Ayumu_Yumeji.Lcf;

public sealed partial class Game
{
    public string Folder { get; private init; } = "";
    public Encoding Encoding { get; private set; } = Encoding.UTF8;
    public Encoding IniEncoding { get; private init; } = Encoding.UTF8;
    public bool IsEasyRpg { get; private init; }
    public int CodePage => Encoding is ProjectEncoding project ? project.NamesCodePage : IsEasyRpg ? 0 : Encoding.CodePage;
    public Database Database { get; private set; } = null!;
    public MapTree Tree { get; private set; } = null!;
    public string Title { get; private set; } = "";
    public bool FullPackage { get; private init; }

    private RuntimeLimits? _runtime;
    private int[] _runtimeSettings = [];
    private int _runtimeVersion;
    private Players? _players;
    private bool _readOnly;
    private Encoding? _stored;
    private bool _encodingKnown;
    private readonly HashSet<string> _lost = [];
    private readonly MapPaths _mapFiles = new();

    public bool ReadOnly
    {
        get => _readOnly;
        set => _readOnly = Database.ReadOnly = Tree.ReadOnly = value;
    }

    public IReadOnlyList<string> Deltas { get; private init; } = [];
    public IReadOnlyList<string> Layers { get; private init; } = [];
    public string? Delta => Deltas.Count > 0 ? Deltas[^1] : null;
    public string WriteFolder => Delta ?? Folder;

    public RuntimeLimits Runtime
    {
        get
        {
            if (_runtime is { } known && _runtimeVersion == Database.Version) return known;
            int[] settings = RuntimeLimits.Settings(Database);
            if (_runtime is not { } runtime || !settings.AsSpan().SequenceEqual(_runtimeSettings)) (_runtime, _runtimeSettings) = (runtime = RuntimeLimits.Detect(this), settings);
            _runtimeVersion = Database.Version;
            return runtime;
        }
    }

    public Players? Players
    {
        get => _players;
        set
        {
            _players = value;
            RefreshFiles();
        }
    }

    internal bool Converted => _stored != null;
    internal IReadOnlySet<string> Lost => _lost;

    public IReadOnlyDictionary<int, string> MapFiles => _mapFiles;
    public Action<int>? MapMade { get; set; }

    public string NameOf(string table, int id) => table == "Map" ? Tree.Name(id) : Database.NameOf(table, id);

    public int CountOf(string table) => table == "Map" ? FileLimits.Highest(Tree.Maps.Keys, FileLimits.DefaultNames) : Database.CountOf(table);

    static Game() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public static bool LooksLikeGame(string folder) =>
        IsRpgMakerGame(folder) || (Directory.Exists(folder) && Find(folder, "EASY_RT.edb") != null && Find(folder, "EASY_RT.emt") != null);

    public static bool IsRpgMakerGame(string folder) =>
        Directory.Exists(folder) && Find(folder, "RPG_RT.ldb") != null && Find(folder, "RPG_RT.lmt") != null;

    public static Game Open(string folder, int codePage = 0, bool readOnly = false, IReadOnlyList<string>? deltas = null)
    {
        Rtp.Forget();
        deltas ??= [];
        string[] layers = [.. deltas.Reverse(), folder];
        string? Layered(string name) => layers.Select(layer => Find(layer, name)).FirstOrDefault(found => found != null);
        string? ldb = Layered("RPG_RT.ldb"), lmt = Layered("RPG_RT.lmt");
        bool easy = ldb == null || lmt == null;
        if (easy)
        {
            ldb = Layered("EASY_RT.edb") ?? throw new FileNotFoundException("The folder has no RPG_RT.ldb.");
            lmt = Layered("EASY_RT.emt") ?? throw new FileNotFoundException("The folder has no RPG_RT.lmt.");
        }
        var ini = ReadIni(Layered("RPG_RT.ini"), out bool utf8, out bool utf16);
        if (!ini.TryGetValue("encoding", out string? named) || !int.TryParse(named, out int stated) || Transcode.Known(stated) == null) stated = 0;
        if (codePage == 0) codePage = stated;
        if (Transcode.Known(codePage) == null) codePage = 0;
        byte[] sample = codePage != 0 || easy ? [] : Sample(lmt!, ldb!);
        Encoding iniEncoding = codePage != 0 ? Encoding.GetEncoding(codePage) : Guess(sample);
        Encoding encoding = easy ? ProjectEncoding.Of(stated != 0 ? stated : codePage) : iniEncoding;

        bool known = codePage != 0 || !Ascii.IsValid(sample);
        string title = Path.GetFileName(folder.TrimEnd('\\', '/'));
        if (ini.TryGetValue("gametitle", out string? raw) && raw.Length > 0)
        {
            byte[] bytes = Encoding.Latin1.GetBytes(raw);
            title = (utf8 || utf16 ? Encoding.UTF8 : known ? iniEncoding : Guess(bytes)).GetString(bytes);
        }
        var database = Database.Load(ldb!, encoding);
        var game = new Game
        {
            Folder = folder,
            Deltas = deltas,
            Layers = layers,
            Encoding = encoding,
            IniEncoding = utf8 ? Encoding.UTF8 : iniEncoding,
            IsEasyRpg = easy,
            Database = database,
            Tree = MapTree.Load(lmt!, encoding, database.Is2003),
            Title = title,
            FullPackage = ini.TryGetValue("fullpackageflag", out string? full) && full == "1",
        };
        game.ReadOnly = readOnly;
        game._encodingKnown = known;
        game._mapFiles.Layers = layers;
        game.FindMapFiles();
        if (deltas.Count > 0)
        {
            game.Database.File = game.InWriteFolder(game.Database.File);
            game.Tree.File = game.InWriteFolder(game.Tree.File);
        }
        game.Tree.Taken = id => game.FileOf(game.FileNameOf(id)) != null;
        return game;
    }

    public static Game OpenCopy(string folder, GameSnapshot of, int codePage = 0)
    {
        var copy = Open(folder, codePage, readOnly: true);
        return Transcode.Same(copy.Encoding, of.Encoding) || copy._encodingKnown && !SharesNames(copy, of) ? copy : Open(folder, of.CodePage, readOnly: true);
    }

    private static bool SharesNames(Game copy, GameSnapshot of)
    {
        int same = 0, other = 0;
        void Compare(ReadOnlyMemory<byte>? a, ReadOnlyMemory<byte>? b)
        {
            if (a is not { } x || b is not { } y || !x.Span.ContainsAnyInRange((byte)0x80, (byte)0xFF) || !y.Span.ContainsAnyInRange((byte)0x80, (byte)0xFF)) return;
            if (x.Span.SequenceEqual(y.Span)) same++;
            else other++;
        }
        foreach (var section in Named)
            foreach (var (id, record) in copy.Database.Table(section)) Compare(record.Get(1), of.Database.Table(section).GetValueOrDefault(id)?.Get(1));
        foreach (var (id, map) in copy.Tree.Maps) Compare(map.Raw.Get(1), of.Tree.Maps.GetValueOrDefault(id)?.NameBytes);
        return same > 0 && same >= other;
    }

    internal void Reencode(Encoding to)
    {
        if (Transcode.Same(Encoding, to)) return;
        _stored = Encoding;
        Database.Reencode(to, _lost);
        Tree.Reencode(to, _lost);
        Encoding = to;
    }

    public string? FileOf(string relative) => Resolve(relative, 0);

    internal string FileTarget(string relative) => OnDisk.Place(WriteFolder, OnDisk.Named(Layers, relative));

    private string Under(string relative) => Resolve(relative, 1) ?? OnDisk.Place(Folder, relative);

    private StoredFile InWriteFolder(StoredFile read) => new(Path.Combine(WriteFolder, read.Name), Under(read.Name), read.Stamp);

    private string? Resolve(string relative, int skip)
    {
        string named = OnDisk.Named(Layers, relative);
        foreach (string layer in Layers.Skip(skip))
            if (OnDisk.Place(layer, named) is var path && File.Exists(path)) return path;
        return null;
    }

    public void Put(string relative, byte[] bytes, int keep)
    {
        string target = FileTarget(relative);
        if (Delta == null)
        {
            SafeWrite.CheckThere(Folder);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        }
        SafeWrite.Over(target, Delta == null ? null : Under(relative), bytes, keep, null, game: WriteFolder);
    }

    public bool IsBaseFile(string path) =>
        Delta != null && !path.StartsWith(Path.TrimEndingDirectorySeparator(Delta) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    internal string? Discard(string path, bool keepDeleted)
    {
        if (keepDeleted && Delta == null) return SafeWrite.SetAside(path);
        if (IsBaseFile(path)) throw new IOException($"{Path.GetFileName(path)} is part of the base game, which collaboration mode leaves as it is.");
        SafeWrite.Move(() => File.Delete(path));
        return null;
    }

    // Read as Latin-1 to keep the raw bytes. The game's code page isn't known yet, so the title is decoded later.
    internal static Dictionary<string, string> ReadIni(string? path, out bool utf8, out bool utf16)
    {
        var keys = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        utf8 = utf16 = false;
        if (path == null) return keys;
        byte[] bytes;
        try { bytes = File.ReadAllBytes(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            CouldNotRead(Path.GetFileName(path), ex.Message);
            return keys;
        }
        (utf8, utf16) = (LooksUtf8(bytes), IniText.IsUtf16(bytes));
        foreach (string line in Encoding.Latin1.GetString(IniText.FromUtf16(bytes, Encoding.UTF8)).Split('\n'))
        {
            int eq = line.IndexOf('=');
            if (eq > 0) keys.TryAdd(line[..eq].Trim().ToLowerInvariant(), line[(eq + 1)..].Trim(IniBlanks));
        }
        return keys;
    }

    private static readonly char[] IniBlanks = [' ', '\t', '\r'];

    public IniText Ini(string name) => IniOf(name, FileOf(name) is { } path ? FileStamp.Read(path, out _) : []);

    private static IniText IniOf(string name, byte[] bytes) =>
        IniText.Of(bytes, commentsAfterValues: name.Equals(RuntimeLimits.PlayerFile, StringComparison.OrdinalIgnoreCase));

    public void EditIni(string name, Action<IniText> edit, int keep)
    {
        if (ReadOnly) throw new ReadOnlyGameException();
        name = Find(Folder, name) is { } found ? Path.GetFileName(found) : name;
        string path = FileOf(name) ?? Path.Combine(Folder, name), target = Path.Combine(WriteFolder, name);
        var stamp = FileStamp.None;
        var ini = IniOf(name, File.Exists(path) ? IniText.FromUtf16(FileStamp.Read(path, out stamp), IniEncoding) : []);
        edit(ini);
        SafeWrite.Over(target, Delta == null ? null : Under(name), ini.ToBytes(), keep, stamp);
        _runtime = null;
    }

    public void SetTitle(string title, int keep)
    {
        EditIni("RPG_RT.ini", ini => ini.Set("RPG_RT", "GameTitle", IniEncoding.GetBytes(title)), keep);
        Tree.Rename(0, title);
        Title = title;
    }

    public void ReloadDatabase()
    {
        var file = Database.File;
        var database = Database.Load(file.ReadPath, Encoding);
        database.File = new StoredFile(file.Path, file.Under, database.File.Stamp);
        database.ReadOnly = ReadOnly;
        Database = database;
    }

    public void ReloadTree()
    {
        var file = Tree.File;
        var tree = MapTree.Load(file.ReadPath, Encoding, Database.Is2003);
        tree.File = new StoredFile(file.Path, file.Under, tree.File.Stamp);
        tree.ReadOnly = ReadOnly;
        tree.Taken = Tree.Taken;
        Tree = tree;
        FindMapFiles();
    }
}
