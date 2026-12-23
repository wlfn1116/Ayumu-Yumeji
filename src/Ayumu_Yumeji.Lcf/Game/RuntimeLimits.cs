using System.Globalization;

namespace Ayumu_Yumeji.Lcf;

public enum Measure { None, Variable, Money, Items, Level, Hp, Mp, Parameter, Picture }

[Flags]
public enum Players { None = 0, RpgRt = 1, EasyRpg = 2 }

public readonly record struct Feature(int Maniac = 0, bool EasyRpgSkips = false, bool EasyRpgOnly = false, bool Unreleased = false, bool Newer = false,
                                      bool NewerOrManiac = false, bool EasyRpgAnyway = false)
{
    public Feature With(Feature other) => new(Math.Max(Maniac, other.Maniac), EasyRpgSkips || other.EasyRpgSkips, EasyRpgOnly || other.EasyRpgOnly,
                                              Unreleased || other.Unreleased, Newer || other.Newer, NewerOrManiac || other.NewerOrManiac,
                                              EasyRpgAnyway && other.EasyRpgAnyway);
}

public sealed partial class RuntimeLimits
{
    private static readonly Dictionary<Measure, (int Rpg2000, int Rpg2003)> OfficialLimits = new()
    {
        [Measure.Variable] = (999_999, 9_999_999), [Measure.Money] = (999_999, 999_999), [Measure.Items] = (99, 99),
        [Measure.Level] = (50, 99), [Measure.Hp] = (999, 9_999), [Measure.Mp] = (999, 999), [Measure.Parameter] = (999, 999),
    };

    private static readonly (Measure Measure, string Field)[] EasyRpgFields =
    [
        (Measure.Hp, "easyrpg_max_actor_hp"), (Measure.Level, "easyrpg_max_level"), (Measure.Items, "easyrpg_max_item_count"),
        (Measure.Variable, "easyrpg_variable_max_value"), (Measure.Mp, "easyrpg_max_actor_sp"), (Measure.Parameter, "easyrpg_max_stat_base_value"),
    ];

    private static readonly Dictionary<(string Struct, string Field), Measure> Fields = new()
    {
        [("Actor", "initial_level")] = Measure.Level, [("Actor", "final_level")] = Measure.Level, [("Learning", "level")] = Measure.Level,
        [("Item", "price")] = Measure.Money, [("Item", "sp_cost")] = Measure.Mp, [("Skill", "sp_cost")] = Measure.Mp,
        [("TroopPageCondition", "variable_value")] = Measure.Variable,
    };

    public static readonly Measure[] Curves = [Measure.Hp, Measure.Mp, Measure.Parameter, Measure.Parameter, Measure.Parameter, Measure.Parameter];

    public static readonly (string Key, string Name)[] Engines =
    [
        ("rpg2k", "RPG Maker 2000"), ("rpg2kv150", "RPG Maker 2000 1.50"), ("rpg2ke", "RPG Maker 2000 English"),
        ("rpg2k3", "RPG Maker 2003"), ("rpg2k3v105", "RPG Maker 2003 1.05"), ("rpg2k3e", "RPG Maker 2003 English"),
    ];

    public const string PlayerFile = "EasyRPG.ini", PatchSection = "Patch";

    public static readonly string[] PatchKeys =
    [
        "EasyRPG", "DynRPG", "Maniac", "CommonThisEvent", "PicUnlock", "KeyPatch", "RPG2k3Commands", "AntiLagSwitch", "DirectMenu", "BetterAEP",
        "PowerMode2003", "EncounterAlert.Switch", "EncounterAlert.Var", "MonSca.MaxHP", "MonSca.MaxSP", "MonSca.Attack", "MonSca.Defense",
        "MonSca.Spirit", "MonSca.Agility", "MonSca.Experience", "MonSca.Money", "MonSca.ItemId", "MonSca.ItemDropRate", "MonSca.LevelScaling",
        "MonSca.Plus", "EXPlus.VarExpBoost", "EXPlus.VarActorInParty", "GuardRevamp.NormalDefense", "GuardRevamp.StrongDefense",
    ];
    private readonly Runtime _own = new(), _easy = new();
    private readonly Dictionary<(Measure, bool, bool, bool), (string Line, string Text)> _notes = [];
    private readonly Dictionary<(Feature, bool), string?> _says = [];

    public static Measure Of(string structName, string field) => Fields.GetValueOrDefault((structName, field));

    public static int Official(Measure measure, bool is2003) => is2003 ? OfficialLimits[measure].Rpg2003 : OfficialLimits[measure].Rpg2000;

    private sealed class Runtime
    {
        public int Maniac, Least;
        public bool Extensions, Commands2003E;
        public readonly Dictionary<Measure, int> Most = [];

        public void Raise((Measure Measure, int Most)[] patch)
        {
            foreach (var (measure, most) in patch)
            {
                Most[measure] = Math.Max(Most[measure], most);
                if (measure == Measure.Variable) Least = Math.Min(Least, -most);
            }
        }
    }

    public Players Targets { get; private init; }

    public bool HasRpgRt { get; private init; }

    public string RpgRtName { get; private init; } = "";

    public IReadOnlyDictionary<string, int> Detected { get; private init; } = new Dictionary<string, int>();

    public bool Maniac { get; private init; }

    public bool ManiacLoops => (!Own || _own.Maniac > 0) && (!Easy || _easy.Maniac > 0);

    public bool Commands2003 { get; private init; }

    private bool Own => (Targets & Players.RpgRt) != 0;

    private bool Easy => (Targets & Players.EasyRpg) != 0;

    public int Most(Measure measure) => _easy.Most[measure];

    public string? Note(Measure measure, long value) => Find(measure, value)?.Text;

    public string? Line(Measure measure, long value) => Find(measure, value)?.Line;

    public string? Runs(Feature feature) => Says(feature, false);

    public string? Uses(Feature feature) => Says(feature, true);

    private enum Why { None, EasyRpgOnly, Maniac, LaterManiac, Newer, ManiacOff, ExtensionsOff, Commands2003Off, Unreleased, Unsupported }

    private Why OwnLacks(Feature feature) =>
        feature.EasyRpgOnly || feature.Unreleased ? Why.EasyRpgOnly
        : feature.Maniac > 0 && _own.Maniac == 0 ? Why.Maniac
        : feature.Maniac > _own.Maniac ? Why.LaterManiac
        : (feature.Newer || feature.NewerOrManiac) && !_own.Commands2003E ? Why.Newer
        : Why.None;

    private Why EasyLacks(Feature feature) =>
        feature.Unreleased ? Why.Unreleased
        : feature.EasyRpgSkips ? Why.Unsupported
        : feature.EasyRpgOnly && !_easy.Extensions ? Why.ExtensionsOff
        : feature.Maniac > 0 && _easy.Maniac == 0 && !feature.EasyRpgAnyway ? Why.ManiacOff
        : (feature.Newer || feature.NewerOrManiac && _easy.Maniac == 0) && !_easy.Commands2003E ? Why.Commands2003Off
        : Why.None;

    private string? Says(Feature feature, bool uses)
    {
        if (_says.TryGetValue((feature, uses), out string? said)) return said;
        var own = Own ? OwnLacks(feature) : Why.None;
        var easy = Easy ? EasyLacks(feature) : Why.None;
        if (own == Why.None && easy == Why.None) return _says[(feature, uses)] = null;
        string verb = uses ? "use" : "run";
        string text = (own != Why.None, easy != Why.None) switch
        {
            (true, true) => $"Neither this game's RPG_RT nor EasyRPG Player {verb}s this.",
            (true, false) => $"This game's RPG_RT doesn't {verb} this.",
            _ => $"EasyRPG Player doesn't {verb} this.",
        };
        string? ownHint = own switch
        {
            Why.EasyRpgOnly when !Easy => feature.Unreleased ? $"No released version of EasyRPG Player {verb}s it yet." : $"Only EasyRPG Player {verb}s it.",
            Why.Maniac or Why.LaterManiac when feature.Maniac > 1 => $"It needs the Maniac Patch from {Date(feature.Maniac)} or later.",
            Why.Maniac => "It needs the Maniac Patch.",
            Why.Newer => "It needs RPG_RT 1.10 or later.",
            _ => null,
        };
        string? easyHint = easy switch
        {
            Why.ManiacOff => $"EasyRPG Player {verb}s it with Maniac Patch ticked in Player settings on the Game tab.",
            Why.ExtensionsOff => $"EasyRPG Player {verb}s it with EasyRPG extensions ticked in Player settings on the Game tab.",
            Why.Commands2003Off => $"EasyRPG Player {verb}s it with RPG Maker 2003 commands ticked in Player settings on the Game tab.",
            Why.Unreleased => $"No released version of EasyRPG Player {verb}s it yet.",
            _ => null,
        };
        foreach (string? hint in (ReadOnlySpan<string?>)[ownHint, easyHint])
            if (hint != null) text += " " + hint;
        return _says[(feature, uses)] = text;
    }

    private (string Line, string Text)? Find(Measure measure, long value)
    {
        if (measure == Measure.None) return null;
        bool below = value < 0;
        long Bound(Runtime runtime) => below ? measure == Measure.Variable ? runtime.Least : -runtime.Most[measure] : runtime.Most[measure];
        bool Fails(Runtime runtime) => below ? value < Bound(runtime) : value > Bound(runtime);
        bool own = Own && Fails(_own), easy = Easy && Fails(_easy);
        if (!own && !easy) return null;
        if (_notes.TryGetValue((measure, below, own, easy), out var known)) return known;
        string Limit(Runtime runtime) => Bound(runtime).ToString("N0", CultureInfo.InvariantCulture);
        string way = below ? "lower" : "higher";
        string line = (own, easy) switch
        {
            (true, true) when Bound(_own) == Bound(_easy) => $"This game's RPG_RT and EasyRPG Player stop at {Limit(_own)}.",
            (true, true) => $"This game's RPG_RT stops at {Limit(_own)} and EasyRPG Player at {Limit(_easy)}.",
            (true, false) => $"This game's RPG_RT stops at {Limit(_own)}.",
            _ => $"EasyRPG Player stops at {Limit(_easy)}.",
        };
        string more = !easy && Easy ? $" EasyRPG Player goes {way}."
                    : easy && Array.Exists(EasyRpgFields, f => f.Measure == measure) ? $" EasyRPG Player goes {way} when the game raises its limit."
                    : "";
        return _notes[(measure, below, own, easy)] = (line, line + more);
    }
}
