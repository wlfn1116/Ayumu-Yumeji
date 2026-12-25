using System.Collections.Concurrent;
using System.Text.RegularExpressions;

namespace Ayumu_Yumeji.Lcf;

public sealed partial class Game
{
    private readonly Dictionary<string, FolderFiles> _folders = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _folderLock = new();
    private readonly ConcurrentDictionary<string, string> _unread = new(StringComparer.OrdinalIgnoreCase);
    private string? _rtpSeen;

    private sealed class FolderFiles
    {
        public readonly Dictionary<ResourceKind, Dictionary<string, string>> All = [], Rtp = [];
        public NameList? Names;
    }

    public static Action<string, string> CouldNotRead = static (_, _) => { };

    public string? Asset(string folder, string name) => FileNamed(folder, name, ResourceKind.Picture);

    public string? FilePath(string folder, string name) => FileNamed(folder, name, Resources.KindOf(folder));

    public string? RtpFolder => FullPackage ? null : Rtp.Folder(Database.Is2003);

    private string? RtpPrefix => RtpFolder is { } rtp ? Path.TrimEndingDirectorySeparator(rtp) + Path.DirectorySeparatorChar : null;

    public bool IsRtpFile(string path) => RtpPrefix is { } rtp && path.StartsWith(rtp, StringComparison.OrdinalIgnoreCase);

    public NameList FileNames(string folder, bool fresh = false)
    {
        lock (_folderLock)
        {
            if (fresh) _folders.Remove(folder);
            return Files(folder).Names ??= Listed(FilesIn(folder, Resources.KindOf(folder)));
        }
    }

    private NameList Listed(Dictionary<string, string> files)
    {
        var names = new NameList();
        names.AddRange(files.Keys);
        names.Sort(StringComparer.OrdinalIgnoreCase);
        if (RtpPrefix is { } rtp) names.Rtp.UnionWith(files.Where(file => file.Value.StartsWith(rtp, StringComparison.OrdinalIgnoreCase)).Select(file => file.Key));
        return names;
    }

    public int FilesVersion
    {
        get
        {
            lock (_folderLock) FollowRtp();
            return field;
        }
        private set;
    } = Versions.Next();

    public void RefreshFiles()
    {
        Rtp.Forget();
        lock (_folderLock) _folders.Clear();
        _runtime = null;
        FilesVersion = Versions.Next();
    }

    private string? FileNamed(string folder, string name, ResourceKind kind)
    {
        if (name.Length == 0 || Resources.Place(folder, name) is not { } place) return null;
        lock (_folderLock)
            return FilesIn(place.Folder, kind).GetValueOrDefault(place.Name) ??
                   (Rtp.Twin(place.Folder, place.Name, Database.Is2003) is { } twin ? RtpFiles(place.Folder, kind).GetValueOrDefault(twin) : null);
    }

    private void FollowRtp()
    {
        string? rtp = RtpFolder;
        if (string.Equals(_rtpSeen, rtp, StringComparison.OrdinalIgnoreCase)) return;
        _rtpSeen = rtp;
        _folders.Clear();
        FilesVersion = Versions.Next();
    }

    private FolderFiles Files(string folder)
    {
        FollowRtp();
        if (!_folders.TryGetValue(folder, out var files)) _folders[folder] = files = new FolderFiles();
        return files;
    }

    private Dictionary<string, string> FilesIn(string folder, ResourceKind kind)
    {
        var all = Files(folder).All;
        return all.TryGetValue(kind, out var files) ? files : all[kind] = ReadAll(folder, kind);
    }

    private Dictionary<string, string> RtpFiles(string folder, ResourceKind kind)
    {
        var rtp = Files(folder).Rtp;
        return rtp.TryGetValue(kind, out var files) ? files : rtp[kind] = RtpFolder is { } root ? Read(OnDisk.Place(root, folder), TypesOf(kind)) : [];
    }

    private string[] TypesOf(ResourceKind kind) => Resources.InOrder(kind, kind is ResourceKind.Music or ResourceKind.Sound && Runtime.Targets == Lcf.Players.EasyRpg);

    internal Dictionary<string, string> ReadAll(string folder, ResourceKind kind)
    {
        var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string dir in Roots(folder))
            foreach (var (name, file) in Read(dir, TypesOf(kind))) files.TryAdd(name, file);
        return files;
    }

    private Dictionary<string, string> Read(string dir, string[] types)
    {
        var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!Directory.Exists(dir)) return files;
        try
        {
            foreach (string file in Directory.EnumerateFiles(dir))
            {
                int rank = Resources.Rank(types, file);
                if (rank < 0) continue;
                string name = OnDisk.NameOf(file);
                if (!files.TryGetValue(name, out string? other) || rank < Resources.Rank(types, other)) files[name] = file;
            }
            _unread.TryRemove(dir, out _);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (_unread.TryAdd(dir, ex.Message)) CouldNotRead($"the {Path.GetFileName(dir)} folder", ex.Message);
        }
        return files;
    }

    private IEnumerable<string> Roots(string folder)
    {
        foreach (string layer in Layers) yield return OnDisk.Place(layer, folder);
        if (RtpFolder is { } rtp) yield return OnDisk.Place(rtp, folder);
    }

    public static IEnumerable<(int Slot, string Path)> SaveFiles(string folder)
    {
        if (!Directory.Exists(folder)) yield break;
        foreach (string file in Directory.EnumerateFiles(folder, "Save*.lsd", OnDisk.AnyCase).Order())
            if (SaveFileName().Match(Path.GetFileName(file)) is { Success: true } m)
                yield return (int.Parse(m.Groups[1].Value), file);
    }

    public static bool IsSave(string relative) => SaveFileName().IsMatch(relative);

    [GeneratedRegex(@"^save([0-9]{2})\.lsd$", RegexOptions.IgnoreCase)]
    private static partial Regex SaveFileName();
}
