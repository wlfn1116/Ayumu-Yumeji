using System.Text;

namespace Ayumu_Yumeji.Lcf;

public sealed partial class Game
{
    public const int BattlerPoses = 32, BattlerWeapons = 32;

    public const int BattleCommandSlots = 6;

    public static int[] BattleCommandList(FieldDef field, IEnumerable<int> commands)
    {
        var list = new List<int>();
        foreach (int command in commands)
            if (command > 0 && list.Count < BattleCommandSlots) list.Add(command);
        if (list.Count < BattleCommandSlots) list.Add(0);
        while (list.Count < BattleCommandSlots) list.Add(-1);
        list.Add(field == LcfSchema.Struct("Class").Field(field.Key) ? 0 : -1);
        return [.. list];
    }

    public static void Create(string folder, string title, int codePage, bool is2003 = false)
    {
        var encoding = Encoding.GetEncoding(codePage);
        if (!Transcode.Fits(title, encoding)) throw new IOException("The title cannot be written in this text encoding.");
        string? install = RpgMakerInstall.Folder(is2003);
        byte[] database = install == null ? NewDatabase(encoding, is2003) : TemplateDatabase(install, encoding);
        OnDisk.FillFolder(folder, () => Fill(folder, title, encoding, is2003, install, database));
    }

    private static void Fill(string folder, string title, Encoding encoding, bool is2003, string? install, byte[] database)
    {
        foreach (var assets in Resources.FoldersOf(is2003)) Directory.CreateDirectory(Path.Combine(folder, assets.Name));

        File.WriteAllBytes(Path.Combine(folder, "RPG_RT.ldb"), database);
        if (install != null) CopyRuntime(install, folder, is2003);
        File.WriteAllBytes(Path.Combine(folder, "Map0001.lmu"), Map.NewFile(1, 20, 15));
        var tree = MapTree.Empty(Path.Combine(folder, "RPG_RT.lmt"), encoding, title);
        var first = tree.Add(0, "MAP0001");
        tree.SetStartOf(0, first.Id, 10, 7);
        tree.Save(0);

        using var ini = new MemoryStream();
        ini.Write(Encoding.ASCII.GetBytes("[RPG_RT]\r\nGameTitle="));
        ini.Write(encoding.GetBytes(title));
        ini.Write(Encoding.ASCII.GetBytes("\r\nMapEditMode=2\r\nMapEditZoom=0\r\n"));
        if (install != null && RpgMakerInstall.KnownVersion(is2003) is { } version) ini.Write(Encoding.ASCII.GetBytes($"KnownVersion={version}\r\n"));
        ini.Write(Encoding.ASCII.GetBytes($"[EasyRPG]\r\nEncoding={encoding.CodePage}\r\n"));
        File.WriteAllBytes(Path.Combine(folder, "RPG_RT.ini"), ini.ToArray());
        if (is2003 && install != null && RpgMakerInstall.ProjectHeader() is { } header)
            File.WriteAllText(Path.Combine(folder, Path.GetFileName(Path.TrimEndingDirectorySeparator(folder)) + RpgMakerInstall.ProjectExtension), header, Encoding.ASCII);
    }

    private static void CopyRuntime(string install, string folder, bool is2003)
    {
        OnDisk.CopyWritable(OnDisk.Place(install, RpgMakerInstall.Runtime), Path.Combine(folder, "RPG_RT.exe"));
        if (is2003) OnDisk.CopyWritable(OnDisk.Place(install, RpgMakerInstall.RuntimeLibrary), Path.Combine(folder, "ultimate_rt_eb.dll"));
    }

    private static byte[] TemplateDatabase(string install, Encoding encoding)
    {
        var file = LcfFile.Read(File.ReadAllBytes(OnDisk.Place(install, RpgMakerInstall.Database)), "LcfDataBase", RpgMakerInstall.Database);
        Transcode.Database(file.Top, Encoding.GetEncoding(RpgMakerInstall.TextCodePage), encoding, null, dropUnfit: true);
        return file.ToBytes();
    }
}
