namespace Ayumu_Yumeji.Lcf;

public sealed partial class RuntimeLimits
{
    private static readonly (Measure Measure, int Most)[] StatDelimiter =
        [(Measure.Hp, 9_999_999), (Measure.Mp, 9_999_999), (Measure.Parameter, 999_999)];

    private static readonly (Measure Measure, int Most)[] ItalianPatch =
        [(Measure.Variable, 999_999_999), (Measure.Money, 9_999_999), (Measure.Hp, 99_999), (Measure.Mp, 9_999), (Measure.Parameter, 9_999)];

    private const string LeastVariable = "easyrpg_variable_min_value";
    private const int OldManiac = 200128, RewrittenManiac = 211010, ManiacWithUsualLimits = 2;

    private enum Build { Legacy, Updated, English }

    public static RuntimeLimits Detect(Game game)
    {
        var ini = LcfIO.Readable(() => game.Ini(PlayerFile)) ?? IniText.Of([]);
        string? Get(string section, string key) => ini.Get(section, key, game.IniEncoding);
        bool Tick(string key) => IsOn(Get(PatchSection, key));
        var exe = game.FileOf("RPG_RT.exe") is { } path ? Exe.Read(path) : null;
        var probe = Get("Game", "EnginePath") is not { Length: > 0 } named ? exe : game.FileOf(named) is { } other ? Exe.Read(other) : null;

        var easyEngine = Named(Get("Game", "Engine"));
        bool engineFromExe = easyEngine == null && probe is { IsEasyRpg: false, Engine: not null };
        if (engineFromExe) easyEngine = probe!.Engine;
        var detected = Patches(game, engineFromExe ? probe : null);
        bool overridden = Array.Exists(PatchKeys, key => Get(PatchSection, key) != null);
        int easyManiac = overridden ? Number(Get(PatchSection, "Maniac")) : detected.GetValueOrDefault("Maniac");

        bool hasOwn = exe is { IsEasyRpg: false };
        var (is2003, build) = exe?.Engine ?? (game.Database.Is2003, Build.English);
        int ownManiac = exe?.Maniac > 0 ? exe.Maniac : hasOwn && is2003 && Has(game, "accord.dll") ? int.MaxValue : 0;
        var targets = TargetsOf(game, hasOwn);
        var limits = new RuntimeLimits
        {
            Targets = targets, HasRpgRt = hasOwn, Detected = detected,
            RpgRtName = hasOwn ? NameOf(exe!.Engine, ownManiac) : "",
            Maniac = (targets & Players.RpgRt) != 0 && ownManiac > 0 || (targets & Players.EasyRpg) != 0 && easyManiac > 0,
            Commands2003 = game.Database.Is2003 || Tick("RPG2k3Commands"),
        };
        limits.SetOwn(exe, is2003, build, ownManiac, Has(game, "dynloader.dll"));
        bool legacy = game.Database.Is2003 && !Has(game, "ultimate_rt_eb.dll");
        limits.SetEasy(game.Database, probe, easyEngine ?? (game.Database.Is2003, legacy ? Build.Legacy : Build.English), easyManiac, Tick("EasyRPG"), Tick("RPG2k3Commands"));
        return limits;
    }

    private static bool Has(Game game, string file) => game.FileOf(file) != null;

    private static Dictionary<string, int> Patches(Game game, Exe? engine)
    {
        var detected = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        if (engine is { Maniac: > 0 }) detected["Maniac"] = engine.Stated > 0 ? engine.Stated : 1;
        else if (Has(game, "accord.dll")) detected["Maniac"] = 1;
        foreach (var (file, patch) in (ReadOnlySpan<(string, string)>)[("dynloader.dll", "DynRPG"), ("harmony.dll", "KeyPatch"), ("warp.dll", "PowerMode2003")])
            if (Has(game, file)) detected[patch] = 1;
        return detected;
    }

    private static Players TargetsOf(Game game, bool hasOwn)
    {
        var found = hasOwn ? Players.RpgRt : Players.None;
        if (!hasOwn || game.IsEasyRpg || Has(game, PlayerFile) || Has(game, "Player.exe") || Has(game, "EasyRPG Player.exe") || Has(game, "easyrpg-player.exe"))
            found |= Players.EasyRpg;
        var chosen = (game.Players ?? found) & (hasOwn ? Players.RpgRt | Players.EasyRpg : Players.EasyRpg);
        return chosen == Players.None ? Players.EasyRpg : chosen;
    }

    private void SetOwn(Exe? exe, bool is2003, Build build, int maniac, bool dynRpg)
    {
        bool unknown = exe?.Engine == null;
        (_own.Maniac, _own.Commands2003E) = (maniac, is2003 && build == Build.English || maniac > 0);
        foreach (var measure in OfficialLimits.Keys) _own.Most[measure] = Official(measure, is2003);
        _own.Most[Measure.Picture] = unknown ? 1000 : build switch
        {
            Build.Legacy => is2003 ? 40 : 20,
            Build.Updated => is2003 && dynRpg ? 2000 : 50,
            _ => 1000,
        };
        _own.Least = -_own.Most[Measure.Variable];
        if (exe?.StatDelimiter == true || unknown) _own.Raise(StatDelimiter);
        if (exe?.Italian == true || unknown && is2003) _own.Raise(ItalianPatch);
        if (maniac > 0 || unknown && is2003)
            (_own.Most[Measure.Variable], _own.Most[Measure.Picture], _own.Least) = (PlayerLimits.MostInt, PlayerLimits.MostInt, -PlayerLimits.MostInt);
    }

    private void SetEasy(Database database, Exe? probe, (bool Is2003, Build Build) engine, int maniac, bool extensions, bool commands2003)
    {
        (_easy.Maniac, _easy.Extensions, _easy.Commands2003E) = (maniac, extensions, engine == (true, Build.English) || commands2003);
        foreach (var measure in OfficialLimits.Keys) _easy.Most[measure] = Official(measure, engine.Is2003);
        _easy.Most[Measure.Picture] = PlayerLimits.MostInt;
        _easy.Least = Setting(database, LeastVariable) is var least && least != 0 ? least : -_easy.Most[Measure.Variable];
        foreach (var (measure, field) in EasyRpgFields)
            if (Setting(database, field) is var raised && raised != -1 && (measure != Measure.Variable || raised != 0)) _easy.Most[measure] = raised;
        if (probe?.StatDelimiter == true) _easy.Raise(StatDelimiter);
        if (probe?.Italian == true) _easy.Raise(ItalianPatch);
        if (maniac is > 0 and not ManiacWithUsualLimits) (_easy.Most[Measure.Variable], _easy.Least) = (PlayerLimits.MostInt, -PlayerLimits.MostInt);
    }

    internal static int[] Settings(Database database) =>
        [database.Is2003 ? 1 : 0, Setting(database, LeastVariable), .. EasyRpgFields.Select(known => Setting(database, known.Field))];

    private static int Setting(Database database, string field) =>
        LcfValue.Int(database.Single(DbSections.System), LcfSchema.Struct("System").Field(field)!, database.Is2003);

    public static bool IsOn(string? text) => text?.ToLowerInvariant() is "1" or "true" or "yes" or "on";

    public static int Number(string? text)
    {
        var digits = (text ?? "").Trim().TakeWhile(char.IsAsciiDigit).ToArray();
        return digits.Length > 0 && int.TryParse(digits, out int value) ? value : 0;
    }

    private static string NameOf((bool Is2003, Build Build)? engine, int maniac)
    {
        string name = engine is var (is2003, build) ? Array.Find(Engines, e => Named(e.Key) == (is2003, build)).Name : "RPG Maker";
        if (maniac == 0) return name;
        string era = maniac switch
        {
            int.MaxValue => "",
            OldManiac => " from 2020/01/28 or earlier",
            RewrittenManiac => " from 2021",
            _ => " from " + Date(maniac),
        };
        return $"RPG Maker 2003 with the Maniac Patch{era}";
    }

    private static string Date(int version) => $"20{version / 10000:00}/{version / 100 % 100:00}/{version % 100:00}";

    private static (bool, Build)? Named(string? engine) => engine switch
    {
        "rpg2k" or "2000" => (false, Build.Legacy),
        "rpg2kv150" or "2000v150" => (false, Build.Updated),
        "rpg2ke" or "2000e" => (false, Build.English),
        "rpg2k3" or "2003" => (true, Build.Legacy),
        "rpg2k3v105" or "2003v105" => (true, Build.Updated),
        "rpg2k3e" or "2003e" => (true, Build.English),
        _ => null,
    };
}
