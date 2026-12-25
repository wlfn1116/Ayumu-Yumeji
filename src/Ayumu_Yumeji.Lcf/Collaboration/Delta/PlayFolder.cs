using System.Runtime.InteropServices;

namespace Ayumu_Yumeji.Lcf;

public static class PlayFolder
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateHardLink(string link, string existing, nint security);

    [DllImport("libc", EntryPoint = "link")]
    private static extern int UnixLink([MarshalAs(UnmanagedType.LPUTF8Str)] string existing, [MarshalAs(UnmanagedType.LPUTF8Str)] string link);

    private static bool HardLink(string link, string existing) =>
        OperatingSystem.IsWindows() ? CreateHardLink(link, existing, 0) : UnixLink(existing, link) == 0;

    private static readonly HashSet<string> Media = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".bmp", ".xyz", ".wav", ".mp3", ".ogg", ".oga", ".opus", ".flac", ".mid", ".midi", ".wma", ".avi", ".mpg", ".mpeg", ".mp4", ".webm",
        ".lmu", ".emu", ".ttf", ".otf", ".fon",
    };

    public static bool SameDrive(string folder, string other) =>
        string.Equals(Path.GetPathRoot(Path.GetFullPath(folder)), Path.GetPathRoot(Path.GetFullPath(other)), StringComparison.OrdinalIgnoreCase);

    public static void Seed(Game game, string folder)
    {
        Directory.CreateDirectory(folder);
        foreach (var (_, path) in Game.SaveFiles(game.Folder))
            if (Path.Combine(folder, Path.GetFileName(path)) is var copy && !File.Exists(copy)) SafeWrite.Copy(path, copy);
    }

    public static void Sync(Game game, string folder)
    {
        var wanted = new Dictionary<string, (string Path, bool Own)>(StringComparer.OrdinalIgnoreCase);
        foreach (string layer in game.Layers.Reverse())
        {
            bool own = layer == game.Folder;
            string played = Path.GetRelativePath(layer, folder) + Path.DirectorySeparatorChar;
            foreach (string file in Directory.EnumerateFiles(layer, "*", SearchOption.AllDirectories))
            {
                string relative = Path.GetRelativePath(layer, file);
                if (relative.StartsWith(played, StringComparison.OrdinalIgnoreCase) || SafeWrite.IsKept(file) || Game.IsSave(relative) || DeltaFolder.IsForeign(OnDisk.Shared(relative)) ||
                    (!own && string.Equals(relative, DeltaFolder.MetadataFile, StringComparison.OrdinalIgnoreCase))) continue;
                wanted[relative] = (file, own);
            }
        }
        Seed(game, folder);
        foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
            if (Path.GetRelativePath(folder, file) is var relative && !Game.IsSave(relative) && !wanted.ContainsKey(relative) && SafeWrite.BackedUp(file) == null) Delete(new FileInfo(file));
        bool linking = SameDrive(game.Folder, folder);
        foreach (var (relative, (source, own)) in wanted) Bring(source, Path.Combine(folder, relative), own && linking);
    }

    public static void Bring(string source, string path, bool link)
    {
        var (have, from) = (new FileInfo(path), new FileInfo(source));
        if (have.Exists && have.Length == from.Length && have.LastWriteTimeUtc == from.LastWriteTimeUtc) return;
        Directory.CreateDirectory(have.DirectoryName!);
        if (have.Exists) Delete(have);
        if (!link || !Media.Contains(from.Extension) || from.IsReadOnly || !HardLink(path, source)) OnDisk.CopyWritable(source, path);
    }

    private static void Delete(FileInfo file)
    {
        file.IsReadOnly = false;
        file.Delete();
    }
}
