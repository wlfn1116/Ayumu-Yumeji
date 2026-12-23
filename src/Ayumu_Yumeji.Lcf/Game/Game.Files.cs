using System.Text.RegularExpressions;

namespace Ayumu_Yumeji.Lcf;

public sealed partial class Game
{
    private readonly Dictionary<string, FolderFiles> _folders = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _folderLock = new();
    private string? _rtpSeen;

    private sealed class FolderFiles
    {
        public Dictionary<string, string>? Pictures, Others, Rtp;
        public NameList? Names;
    }

    public string? Asset(string folder, string name) => FileNamed(folder, name, pictures: true);

    public string? FilePath(string folder, string name) => FileNamed(folder, name, pictures: false);

    public string? MediaPath(string folder, string name) => FileNamed(folder, name, !Resources.IsSound(folder));

    public string? RtpFolder => FullPackage ? null : Rtp.Folder(Database.Is2003);

    private string? RtpPrefix => RtpFolder is { } rtp ? Path.TrimEndingDirectorySeparator(rtp) + Path.DirectorySeparatorChar : null;

    public bool IsRtpFile(string path) => RtpPrefix is { } rtp && path.StartsWith(rtp, StringComparison.OrdinalIgnoreCase);

    public NameList FileNames(string folder, bool fresh = false)
    {
        lock (_folderLock)
        {
            if (fresh) _folders.Remove(folder);
            return Files(folder).Names ??= Listed(FilesIn(folder, !Resources.IsSound(folder)));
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
        FilesVersion = Versions.Next();
    }

    private string? FileNamed(string folder, string name, bool pictures)
    {
        if (name.Length == 0 || Resources.Place(folder, name) is not { } place) return null;
        lock (_folderLock)
            return FilesIn(place.Folder, pictures).GetValueOrDefault(place.Name) ??
                   (Rtp.Twin(place.Folder, place.Name, Database.Is2003) is { } twin ? RtpFiles(place.Folder).GetValueOrDefault(twin) : null);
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

    private Dictionary<string, string> FilesIn(string folder, bool pictures)
    {
        var files = Files(folder);
        return pictures ? files.Pictures ??= ReadAll(folder, pictures) : files.Others ??= ReadAll(folder, pictures);
    }

    private Dictionary<string, string> RtpFiles(string folder) =>
        Files(folder).Rtp ??= RtpFolder is { } rtp ? Read(OnDisk.Place(rtp, folder), file => !SafeWrite.IsKept(file)) : [];

    internal Dictionary<string, string> ReadAll(string folder, bool pictures)
    {
        var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string dir in Roots(folder))
            foreach (var (name, file) in Read(dir, file => Resources.Counts(pictures, file))) files.TryAdd(name, file);
        return files;
    }

    private static Dictionary<string, string> Read(string dir, Func<string, bool> counts)
    {
        var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!Directory.Exists(dir)) return files;
        foreach (string file in Directory.EnumerateFiles(dir))
        {
            if (!counts(file)) continue;
            string name = OnDisk.NameOf(file);
            if (!files.ContainsKey(name) || Path.GetExtension(file).Equals(".png", StringComparison.OrdinalIgnoreCase)) files[name] = file;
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

    [GeneratedRegex(@"^save(\d{2})\.lsd$", RegexOptions.IgnoreCase)]
    private static partial Regex SaveFileName();
}
