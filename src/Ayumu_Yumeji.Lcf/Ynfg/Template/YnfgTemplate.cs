namespace Ayumu_Yumeji.Lcf;

public enum NexusLayout { Circle, Grid, Row, Corridor }

public enum MenuSaving { Never, Awake, Always }

public enum TemplateEnding { None, Door, Stepladder }

public sealed class TemplatePart(string name)
{
    public bool On = true;
    public string Name = name;
}

public sealed class NightlyNumber
{
    public string Name = "";
    public int Highest = 100;
}

public sealed partial class YnfgTemplate(bool is2003)
{
    public const int LeastWidth = 20, LeastHeight = 15, SlowestSpeed = 2;
    private const string Dreaming = "Dreaming", WakingUp = "Waking up", Started = "Game started", NightsSlept = "Nights slept", TimeInBed = "Time in bed",
                         KeyEvent = "Wake up with a key";

    public readonly TemplatePart Bedroom = new("Bedroom"), Balcony = new("Balcony"), DreamRoom = new("Dream room"), DreamBalcony = new("Dream balcony"),
                                 Nexus = new("Nexus"), WakingSkill = new("Pinch cheek"), Instructions = new("Instructions");
    public NexusLayout Layout;
    public int Worlds = 8, WorldWidth = 110, WorldHeight = 110, Key = is2003 ? GameKeys.Nine : GameKeys.Shift;
    public bool WorldsLoop = true, KeyWakes = is2003, CountsNights, WithEffects = true, Diary = true, OneCharacter = true, ShortMenu = is2003;
    public readonly List<NightlyNumber> Nightly = [];
    public MenuSaving Saving;
    public TemplateEnding Ending = TemplateEnding.Stepladder;
    public List<CreditsPicture> Credits = [];
    public string SkillsCalled = "Wake up", EquipmentCalled = "Status", Introduction = "";

    private HashSet<string> _known = [];
    private string[] _toGrayOut = [], _toFind = [];
    private int _knownSpeed;

    public int Speed { get => _knownSpeed > 0 ? _knownSpeed : field; set; } = 3;

    public bool KnowsSpeed => _knownSpeed > 0;

    public bool Is2003 { get; } = is2003;

    public string ItemsCalled { get => field ?? (WithEffects ? "Effects" : "Items"); set; }

    public string InstructionsText { get => field ?? UsualInstructions; set; }

    public bool Sleeps => Bedroom.On && (DreamRoom.On || Nexus.On || Worlds > 0);

    public bool SkillWorks => Sleeps && WakingSkill.On;

    private bool KeyWorks => Sleeps && KeyWakes;

    private bool Beds => Bedroom.On && Sleeps || DreamRoom.On;

    private bool GraysOutEffects => Sleeps && WithEffects;

    private MenuSaving SavingWorks => ShortMenu || Saving == MenuSaving.Awake && !Sleeps ? MenuSaving.Always : Saving;

    private bool HasBalcony => Bedroom.On && Balcony.On;

    private bool HasDreamBalcony => DreamRoom.On && DreamBalcony.On;

    public TemplateEnding EndsWith =>
        !WithEffects || !Bedroom.On ? TemplateEnding.None : Ending == TemplateEnding.Stepladder && !Balcony.On ? TemplateEnding.Door : Ending;

    public bool HasEnding => EndsWith != TemplateEnding.None;

    private string WorldName(int number) => Worlds == 1 ? "First world" : $"World {number}";

    public string? Problem =>
        !Bedroom.On && !DreamRoom.On && !Nexus.On && Worlds == 0 ? "Tick at least one place."
        : SkillWorks && WakingSkill.Name.Length == 0 ? "The skill that wakes the player up needs a name."
        : Instructions.On && Instructions.Name.Length == 0 ? "The instructions need a name."
        : Sleeps && Nightly.Exists(number => number.Name.Length == 0) ? "Every random number needs a name." : null;

    private static string[] If(bool holds, params string[] names) => holds ? names : [];

    private static string GrayedOut(string name) => $"{name} (grayed out)";

    public void FitTo(Database db)
    {
        var system = new EffectSystem(db);
        var effects = system.Effects;
        _knownSpeed = system.KnownSpeed;
        _toGrayOut = [.. effects.Where(effect => Array.TrueForAll(effect.Items, id => Effects.Usable(db, id))).Select(effect => GrayedOut(db.Name(DbSections.Items, effect.Items[0])))];
        _toFind = [.. system.Single.Where(effect => !EffectCounter.Found.Counts(db, effect.Items)).Select(effect => EffectCounter.FoundName(db, effect.Items))];
        var (count, number, every) = EffectCounter.Found.Names;
        _known =
        [
            .. SharedEvent.All.Where(shared => shared.In(db) > 0).Select(shared => shared.Name), .. If(EffectCounter.Found.Counts(db), count, number, every, EffectCounter.Counted),
            .. _toFind.Append(every).Where(name => db.Find(DbSections.Switches, name) > 0),
            .. new[] { DreamEvents.KeyPressed, number, EffectCounter.Counted }.Where(name => db.Find(DbSections.Variables, name) > 0),
        ];
    }

    public IEnumerable<(string What, string[] Names)> Makes()
    {
        string[] Shared(bool holds, params string[] names) => [.. If(holds, names).Where(name => !_known.Contains(name))];
        var (count, number, every) = EffectCounter.Found.Names;
        yield return ("Maps",
        [
            .. If(Bedroom.On, Bedroom.Name), .. If(HasBalcony, Balcony.Name), .. If(DreamRoom.On, DreamRoom.Name), .. If(HasDreamBalcony, DreamBalcony.Name),
            .. If(Nexus.On, Nexus.Name), .. If(Worlds > 0, Worlds == 1 ? WorldName(1) : $"{WorldName(1)} to {WorldName(Worlds)}"),
        ]);
        yield return ("Common events",
        [
            .. Shared(true, SharedEvent.Walk.Name), .. If(Sleeps, DreamEvents.FallAsleep, DreamEvents.WakeUp), .. If(KeyWorks, KeyEvent),
            .. Shared(GraysOutEffects, SharedEvent.Unequip.Name, SharedEvent.GrayOut.Name, SharedEvent.MakeUsable.Name),
            .. If(Instructions.On, Instructions.Name), .. Shared(HasEnding, count),
        ]);
        yield return ("Items", [.. If(Instructions.On, Instructions.Name), .. If(GraysOutEffects, _toGrayOut)]);
        yield return ("Skills", If(SkillWorks, WakingSkill.Name, GrayedOut(WakingSkill.Name)));
        yield return ("Switches",
            [.. If(KeyWorks, Dreaming), .. If(KeyWorks || SkillWorks, WakingUp), .. If(Instructions.On, Instructions.Name), Started,
             .. Shared(HasEnding, [every, .. _toFind])]);
        yield return ("Variables",
        [
            .. Shared(Beds, DreamEvents.KeyPressed), .. If(Sleeps, TimeInBed), .. If(Sleeps && CountsNights, NightsSlept),
            .. If(Sleeps, [.. Nightly.Select(number => number.Name)]), .. Shared(HasEnding, number, EffectCounter.Counted),
        ]);
    }
}
