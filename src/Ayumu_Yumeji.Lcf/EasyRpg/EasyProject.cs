using System.Globalization;
using System.Text;

namespace Ayumu_Yumeji.Lcf;

public static class ProjectFiles
{
    public static bool IsEasyRpg(string path) => Path.GetExtension(path).ToLowerInvariant() is ".edb" or ".emt" or ".emu";

    public static byte[] Read(string path, LcfPart part, Encoding encoding, bool is2003) => Read(path, part, encoding, is2003, out _);

    public static byte[] Read(string path, LcfPart part, Encoding encoding, bool is2003, out FileStamp stamp) => Lcf(path, FileStamp.Read(path, out stamp), part, encoding, is2003);

    internal static ReadOnlyMemory<byte> Read(string path, LcfPart part, Encoding encoding, bool is2003, ref byte[] buffer, out FileStamp stamp)
    {
        var bytes = FileStamp.Read(path, ref buffer, out stamp);
        return IsEasyRpg(path) ? Lcf(path, bytes.ToArray(), part, encoding, is2003) : bytes;
    }

    internal static byte[] Lcf(string path, byte[] bytes, LcfPart part, Encoding encoding, bool is2003)
    {
        if (!IsEasyRpg(path)) return bytes;
        using var reader = new StreamReader(new MemoryStream(bytes), Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return EasyXml.ToLcf(part, reader.ReadToEnd(), encoding, is2003);
    }

    public static byte[] ForFile(string path, byte[] lcf, LcfPart part, Encoding encoding, bool is2003) =>
        IsEasyRpg(path) ? new UTF8Encoding(false).GetBytes(EasyXml.ToXml(part, lcf, encoding, is2003)) : lcf;
}

public static class EasyProject
{
    public const string DatabaseFile = "EASY_RT.edb", TreeFile = "EASY_RT.emt";

    public sealed record Result(int Maps, int Files, int Pictures, IReadOnlyList<string> Failed);

    public static Result Import(string source, string target, bool convertXyz, int codePage = 0, Action<string>? status = null, CancellationToken cancel = default)
    {
        if (!Game.IsRpgMakerGame(source)) throw new InvalidDataException("This folder does not contain a valid RPG Maker project.");
        var game = Game.Open(source, codePage, readOnly: true);
        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(source)), own = Path.TrimEndingDirectorySeparator(Path.GetFullPath(target));
        string[] folders = Directory.GetDirectories(root, "*", SearchOption.AllDirectories), held = Directory.GetFiles(root, "*", SearchOption.AllDirectories);
        var maps = game.MapFiles.OrderBy(m => m.Key).ToArray();
        var failed = new List<string>();
        int files = 0, pictures = 0;
        OnDisk.FillFolder(target, () =>
        {
            bool k3 = game.Database.Is2003;
            var utf8 = new UTF8Encoding(false);

            status?.Invoke("Importing database and map tree...");
            game.Database.RequireWhole();
            File.WriteAllText(Path.Combine(target, DatabaseFile), EasyXml.ToXml(LcfPart.Database, File.ReadAllBytes(game.Database.File.Path), game.Encoding, k3), utf8);
            File.WriteAllText(Path.Combine(target, TreeFile), EasyXml.ToXml(LcfPart.Tree, File.ReadAllBytes(game.Tree.File.Path), game.Encoding, k3), utf8);

            int done = 0;
            Parallel.ForEach(maps, Workers.Options(cancel), m =>
            {
                string xml = EasyXml.ToXml(LcfPart.Map, Map.Load(m.Value, m.Key, game.Encoding, k3).ToBytes(), game.Encoding, k3);
                File.WriteAllText(Path.Combine(target, MapFile(m.Key)), xml, utf8);
                status?.Invoke($"Importing maps... {Interlocked.Increment(ref done)} of {maps.Length}");
            });

            status?.Invoke("Importing resources...");
            foreach (var folder in Resources.Folders2003) Directory.CreateDirectory(Path.Combine(target, folder.Name));
            var converted = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { game.Database.File.Name, game.Tree.File.Name, DatabaseFile, TreeFile };
            foreach (var (id, map) in maps) converted.UnionWith([Path.GetFileName(map), MapFile(id)]);
            var taken = new HashSet<string>(held, StringComparer.OrdinalIgnoreCase);
            foreach (string folder in folders)
                if (!folder.Equals(own, OnDisk.PathCase) && !HoldsOnlyBackups(folder)) Directory.CreateDirectory(OnDisk.Place(target, Path.GetRelativePath(root, folder)));
            foreach (string file in held)
            {
                cancel.ThrowIfCancellationRequested();
                string relative = Path.GetRelativePath(root, file);
                string? directory = Path.GetDirectoryName(relative);
                if ((string.IsNullOrEmpty(directory) && converted.Contains(relative)) || IsOwnBackup(relative)) continue;
                string to = OnDisk.Place(target, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                string top = relative.Split(Path.DirectorySeparatorChar)[0];
                if (convertXyz && !string.IsNullOrEmpty(directory) && !top.Equals("Music", StringComparison.OrdinalIgnoreCase) &&
                    !top.Equals("Sound", StringComparison.OrdinalIgnoreCase) && IsXyz(file))
                {
                    string named = Path.ChangeExtension(file, ".png");
                    if ((named.Equals(file, StringComparison.OrdinalIgnoreCase) || taken.Add(named)) && PictureFile.XyzToPng(File.ReadAllBytes(file)) is { } png)
                    {
                        File.WriteAllBytes(Path.ChangeExtension(to, ".png"), png);
                        pictures++;
                        continue;
                    }
                    failed.Add(relative);
                }
                OnDisk.CopyWritable(file, to);
                files++;
            }
            StateEncoding(OnDisk.Place(target, "RPG_RT.ini"), game.Encoding);
        });
        return new Result(maps.Length, files, pictures, failed);
    }

    private static void StateEncoding(string path, Encoding encoding)
    {
        byte[] bytes = File.Exists(path) ? File.ReadAllBytes(path) : [];
        string page = encoding.CodePage.ToString(CultureInfo.InvariantCulture);
        if (IniText.Of(bytes).Get("EasyRPG", "Encoding", Encoding.ASCII) == page) return;
        var ini = IniText.Of(IniText.FromUtf16(bytes, encoding));
        ini.Set("EasyRPG", "Encoding", Encoding.ASCII.GetBytes(page));
        File.WriteAllBytes(path, ini.ToBytes());
    }

    private static string MapFile(int id) => $"Map{id:0000}.emu";

    private static bool IsOwnBackup(string path) => path.EndsWith(".po.bak", StringComparison.OrdinalIgnoreCase) || SafeWrite.BackedUp(path) != null;

    private static bool HoldsOnlyBackups(string folder) =>
        Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories) is var files && files.Any() && files.All(IsOwnBackup);

    private static bool IsXyz(string path)
    {
        using var stream = File.OpenRead(path);
        Span<byte> head = stackalloc byte[4];
        return stream.Read(head) == 4 && PictureFile.IsXyz(head);
    }
}
