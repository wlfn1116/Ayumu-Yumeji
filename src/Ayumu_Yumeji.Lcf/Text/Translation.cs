using System.Collections.Concurrent;
using System.Text;

namespace Ayumu_Yumeji.Lcf;

public sealed record LanguageMeta(string Name, string Description, string Code);

public sealed record TranslationUpdate(IReadOnlyList<string> Files, int Added, int Changed, int Stale);

public sealed class Translation
{
    public const string DatabaseFile = "RPG_RT.ldb.po", CommonFile = "RPG_RT.ldb.common.po", BattleFile = "RPG_RT.ldb.battle.po", TreeFile = "RPG_RT.lmt.po";
    public static readonly string[] FontCodes = ["ja_JP", "ko_KR", "zh_CN", "zh_TW", "ru_RU"];

    public string Folder => _sources[0];
    public string Code { get; }
    public string Name => Meta.Name.Length > 0 ? Meta.Name : Code;
    public LanguageMeta Meta { get; private set; }
    private readonly ConcurrentDictionary<string, Lazy<PoFile?>> _files = new(StringComparer.OrdinalIgnoreCase);
    private readonly bool _plainNeedsNone;
    private readonly string[] _sources;

    public static Translation Of(Game game, string folder)
    {
        string code = Path.GetFileName(folder.TrimEnd('\\', '/')), parent = Path.GetFileName(Path.GetDirectoryName(folder.TrimEnd('\\', '/'))!);
        return new([.. game.Layers.Select(layer => OnDisk.Place(layer, Path.Combine(parent, code)))],
                   !game.Encoding.IsSingleByte && code.StartsWith("en", StringComparison.OrdinalIgnoreCase));
    }

    private Translation(string[] sources, bool plainNeedsNone)
    {
        (_sources, _plainNeedsNone) = (sources, plainNeedsNone);
        Code = Path.GetFileName(sources[0]);
        Meta = LcfIO.Readable(ReadMeta) ?? new("", "", "");
    }

    public LanguageMeta ReadMeta()
    {
        var ini = MetaFile(PathOf("meta.ini"));
        string Value(string key) => ini.Get("Language", key, Encoding.UTF8) ?? "";
        return Meta = new(Value("Name"), Value("Description"), Value("Code"));
    }

    private static IniText MetaFile(string path) => IniText.Of(File.Exists(path) ? File.ReadAllBytes(path) : []);

    private static void WriteMeta(string folder, string from, LanguageMeta meta)
    {
        var ini = MetaFile(from);
        foreach (var (key, value) in (ReadOnlySpan<(string, string)>)[("Name", meta.Name), ("Description", meta.Description), ("Code", meta.Code)])
            if (value.Length > 0 || ini.Get("Language", key, Encoding.UTF8) != null) ini.Set("Language", key, Encoding.UTF8.GetBytes(value));
        Directory.CreateDirectory(folder);
        SafeWrite.Write(Path.Combine(folder, "meta.ini"), ini.ToBytes(), keep: 0);
    }

    public void SaveMeta(LanguageMeta meta)
    {
        WriteMeta(Folder, PathOf("meta.ini"), meta);
        Meta = meta;
    }

    private static readonly string[] LanguageFolders = ["language", "Language", "languages"];

    public static List<string> Folders(Game game)
    {
        string? name = LanguageFolders.SelectMany(dir => game.Layers.Reverse().Where(Directory.Exists).SelectMany(Directory.EnumerateDirectories)
                .Select(path => Path.GetFileName(path)).Where(found => string.Equals(found, dir, StringComparison.OrdinalIgnoreCase)))
            .FirstOrDefault();
        if (name == null) return [];
        return [.. game.Layers.Select(layer => OnDisk.Place(layer, name)).Where(Directory.Exists)
            .SelectMany(Directory.EnumerateDirectories).Where(HoldsFiles)
            .Select(sub => Path.GetFileName(sub)).Distinct(StringComparer.OrdinalIgnoreCase).Order()
            .Select(code => Path.Combine(game.WriteFolder, name, code))];
    }

    private static bool HoldsFiles(string folder)
    {
        try { return Directory.EnumerateFiles(folder, "*.po", OnDisk.AnyCase).Any(); }
        catch (UnauthorizedAccessException) { return true; }
    }

    public static string? FolderProblem(IEnumerable<string> folders, string name)
    {
        if (name.Length == 0 || name.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('_' or '-' or '.')) || name.All(c => c == '.')) return "Letters, digits, underscores, hyphens and dots only.";
        if (name.Equals("default", StringComparison.OrdinalIgnoreCase)) return "default is the game's own language.";
        if (folders.Any(folder => Path.GetFileName(folder).Equals(name, StringComparison.OrdinalIgnoreCase))) return "A translation with that folder exists.";
        return null;
    }

    private static string LanguageRoot(Game game) =>
        Directory.EnumerateDirectories(game.WriteFolder).FirstOrDefault(dir => Path.GetFileName(dir).Equals("language", StringComparison.OrdinalIgnoreCase))
        ?? Path.Combine(game.WriteFolder, "language");

    public static Translation Create(Game game, string name, LanguageMeta meta, IEnumerable<PoFile> files)
    {
        string root = LanguageRoot(game);
        string folder = Directory.Exists(root) ? Directory.EnumerateDirectories(root).FirstOrDefault(dir => Path.GetFileName(dir).Equals(name, StringComparison.OrdinalIgnoreCase))
            ?? Path.Combine(root, name) : Path.Combine(root, name);
        if (Directory.Exists(folder)) Fill();
        else OnDisk.FillFolder(folder, Fill);
        return Of(game, folder);

        void Fill()
        {
            WriteMeta(folder, "", meta);
            foreach (var file in files)
            {
                file.File = Placed(Path.Combine(folder, file.File.Name), null);
                file.Save();
            }
        }
    }

    public TranslationUpdate Update(IReadOnlyList<PoFile> fresh)
    {
        var touched = new List<string>();
        int added = 0, changed = 0, stale = 0;
        foreach (var merged in fresh.Select(file => PoMerge.Run(file, Read(file.File.Name), Read(PoFile.StaleName(file.File.Name)))).ToList())
        {
            string fileName = merged.File.File.Name;
            (added, changed, stale) = (added + merged.Added, changed + merged.Changed, stale + merged.Stale);
            foreach (var (name, result) in (ReadOnlySpan<(string, PoFile?)>)[(PoFile.StaleName(fileName), merged.StaleFile), (fileName, merged.File)])
                if (result != null && Saved(name, result)) touched.Add(name);
        }
        return new(touched, added, changed, stale);
    }

    private PoFile? Read(string name) => Find(name, 0) is { } path ? PoFile.Load(path, _plainNeedsNone) : null;

    private PoFile? Load(string name)
    {
        var file = Read(name) ?? (name == DatabaseFile ? PoFile.Fresh(name, []) : null);
        if (file != null) file.File = new StoredFile(Path.Combine(Folder, name), Under(name), file.File.Stamp);
        return file;
    }

    private PoFile? Readable(string name)
    {
        try { return Load(name); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    private bool Saved(string name, PoFile file)
    {
        string path = PathOf(name);
        if (File.Exists(path) && File.ReadAllBytes(path).AsSpan().SequenceEqual(file.ToBytes())) return false;
        file.File = Placed(Path.Combine(Folder, name), Under(name));
        file.Save();
        Reread(name);
        return true;
    }

    private string? Under(string name) => _sources.Length > 1 ? Find(name, 1) ?? Path.Combine(_sources[^1], name) : null;

    private static StoredFile Placed(string path, string? under) => new(path, under, FileStamp.Of(path, under));

    public string PathOf(string name) => Find(name, 0) ?? Path.Combine(Folder, name);

    private string? Find(string name, int skip) => _sources.Skip(skip).Select(source => OnDisk.Place(source, name)).FirstOrDefault(File.Exists);

    private IEnumerable<string> Present => _sources.Where(Directory.Exists).DefaultIfEmpty(Folder);

    public IEnumerable<string> FileNames() =>
        Present.SelectMany(source => Directory.EnumerateFiles(source, "*.po", OnDisk.AnyCase)).Select(f => Path.GetFileName(f))
            .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase);

    public static string MapFile(int mapId) => $"Map{mapId:0000}.po";

    public PoFile? Po(string name) => _files.GetOrAdd(name, static (name, language) => new(() => language.Readable(name)), this).Value;

    public List<(string Name, PoFile File)> All()
    {
        string[] names = [.. FileNames()];
        Parallel.For(0, names.Length, Workers.Options(), i => Po(names[i]));
        var files = new List<(string Name, PoFile File)>(names.Length);
        foreach (string name in names)
            if (Po(name) is { } file) files.Add((name, file));
        return files;
    }

    public void Reread(string name) => _files.TryRemove(name, out _);

    public PoFile? ReadAgain(string name)
    {
        var file = Load(name);
        _files[name] = new(file);
        return file;
    }

    public List<(string Name, PoFile? File)> Loaded() =>
        [.. _files.Where(file => file.Value.IsValueCreated).Select(file => (file.Key, file.Value.Value)).OrderBy(file => file.Key, StringComparer.OrdinalIgnoreCase)];

    public Dictionary<string, FileStamp> Stamps()
    {
        var stamps = new Dictionary<string, FileStamp>(StringComparer.OrdinalIgnoreCase);
        foreach (string source in Present)
            foreach (var file in new DirectoryInfo(source).EnumerateFiles("*.po", OnDisk.AnyCase))
                stamps.TryAdd(file.Name, new FileStamp(file.Length, file.LastWriteTimeUtc));
        return stamps;
    }

    public string? Message(int mapId, string original) =>
        original.Length == 0 ? null : Po(mapId == 0 ? CommonFile : MapFile(mapId))?.Lookup(original);

    public string? BattleMessage(string original) => original.Length == 0 ? null : Po(BattleFile)?.Lookup(original);

    public string? MapName(string original) => original.Length == 0 ? null : Po(TreeFile)?.Lookup(original);

    public PoFile? Terms => Po(DatabaseFile);

    public string? Term(string original) => original.Length == 0 ? null : Terms?.Lookup(original);
}
