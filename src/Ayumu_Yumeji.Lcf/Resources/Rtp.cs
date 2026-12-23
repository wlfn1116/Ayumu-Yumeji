namespace Ayumu_Yumeji.Lcf;

public static partial class Rtp
{
    public static string Override2000 { get; set; } = "";
    public static string Override2003 { get; set; } = "";

    private static readonly Dictionary<string, Dictionary<string, string>> Twins2000 = Twins(Names2000), Twins2003 = Twins(Names2003);
    private static (string? Chosen, string? Found) _kept2000, _kept2003;

    public static string? Twin(string folder, string name, bool is2003) => (is2003 ? Twins2003 : Twins2000).GetValueOrDefault(folder)?.GetValueOrDefault(name);

    private static Dictionary<string, Dictionary<string, string>> Twins(string table)
    {
        var twins = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        foreach (string line in table.Split('\n'))
            if (line.TrimEnd('\r').Split('\t') is [var folder, var japanese, var english])
            {
                if (!twins.TryGetValue(folder, out var names)) twins[folder] = names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                names[japanese] = english;
                names[english] = japanese;
            }
        return twins;
    }

    private const string Value = "RuntimePackagePath";

    private static readonly string[] Variables2000 = ["RPG2K_RTP_PATH", "RPG_RTP_PATH"], Variables2003 = ["RPG2K3_RTP_PATH", "RPG_RTP_PATH"];

    private static readonly Lock Gate = new();

    public static string? Folder(bool is2003)
    {
        string chosen = is2003 ? Override2003 : Override2000;
        lock (Gate)
        {
            ref var kept = ref is2003 ? ref _kept2003 : ref _kept2000;
            if (kept.Chosen != chosen) kept = (chosen, chosen.Length == 0 ? Find(is2003) : Directory.Exists(chosen) ? chosen : null);
            return kept.Found;
        }
    }

    public static void Forget()
    {
        lock (Gate) (_kept2000, _kept2003) = (default, default);
    }

    public static IEnumerable<string> Registered(bool is2003) => RpgMakerInstall.Settings(is2003, Value).OfType<string>();

    private static IEnumerable<string> DataFolders()
    {
        if (OperatingSystem.IsWindows()) return [];
        string own = Environment.GetEnvironmentVariable("XDG_DATA_HOME") is { Length: > 0 } set ? set
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
        string system = Environment.GetEnvironmentVariable("XDG_DATA_DIRS") is { Length: > 0 } listed ? listed : "/usr/local/share:/usr/share";
        return system.Split(':', StringSplitOptions.RemoveEmptyEntries).Prepend(own);
    }

    private static string? Find(bool is2003)
    {
        foreach (string setting in Registered(is2003))
            if (OnDisk.Typed(setting) is { Length: > 0 } folder && Directory.Exists(folder)) return folder;
        foreach (string name in is2003 ? Variables2003 : Variables2000)
            if (Environment.GetEnvironmentVariable(name) is { Length: > 0 } paths && paths.Split(Path.PathSeparator).FirstOrDefault(Directory.Exists) is { } path) return path;
        if (DataFolders().Select(folder => Path.Combine(folder, "rtp", is2003 ? "2003" : "2000")).FirstOrDefault(Directory.Exists) is { } shared) return shared;
        return RpgMakerInstall.Folder(is2003) is { } install && OnDisk.Place(install, "RTP") is var bundled && Directory.Exists(bundled) ? bundled : null;
    }
}
