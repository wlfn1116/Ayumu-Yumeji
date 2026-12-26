namespace Ayumu_Yumeji.Lcf;

public sealed partial class EffectSystem
{
    private const int UsualSpeed = 4, FewestToShare = 8;

    private readonly GameIndex? _index;
    private List<int>? _items, _withSwitch;
    private List<Effect>? _single, _combined;
    private EffectActions? _actions;
    private Abilities? _abilities;
    private ILookup<Ability, int>? _withAbility;
    private EffectWeather? _usualWeather;
    private readonly Lazy<GameWeather?> _weather;

    public EffectSystem(Database db, GameIndex? index = null)
    {
        db.Refresh();
        (Database, _index, _weather) = (db, index, new(() => GameWeather.In(db)));
        Effects = Lcf.Effects.Find(db);
        var known = Known;
        Shared = [.. known.SelectMany(effect => Calls([.. effect.On, .. effect.Off])).CountBy(id => id)
                          .Where(called => called.Value == known.Count && known.Count >= FewestToShare || called.Value * 2 > known.Count && !IsEffect(called.Key) && EndsMost(known, db.Commands(called.Key))).Select(called => called.Key)];
        Walking = SharedEvent.Walk.In(db);
        KnownSpeed = WalkingSpeed.After(Runs(db.Commands(Walking))) is > 0 and var set ? set : known.Select(SpeedAfter).Where(speed => speed > 0)
                           .CountBy(speed => speed).OrderByDescending(speed => speed.Value).ThenBy(speed => Math.Abs(speed.Key - UsualSpeed)).Select(speed => speed.Key).FirstOrDefault();
    }

    public Database Database { get; }
    public List<Effect> Effects { get; }
    internal HashSet<int> Shared { get; }
    internal int Walking { get; }
    internal int KnownSpeed { get; }
    internal int NormalSpeed => KnownSpeed > 0 ? KnownSpeed : UsualSpeed;

    internal List<KnownEffect> Known => [.. Effects.Select(effect => KnownEffect.Of(Database, effect)).OfType<KnownEffect>()];

    internal void WalkNormally(CommandWriter to)
    {
        if (Walking > 0) to.Call(Walking);
        else to.Walk(NormalSpeed);
    }

    private int SpeedAfter(KnownEffect known)
    {
        if (known.Parts.Unequipping is not { } off) return 0;
        var run = CommandRun.Equipping(Database, known.Effect);
        int before = run.Played.Count;
        run.Play(known.Effect.CommonEvent, known.List, off);
        return WalkingSpeed.After(run.Played.Skip(before).Select(played => played.Command));
    }

    internal Effect? Of(int item) => Effects.Find(effect => effect.Items.Contains(item));

    public int SwitchOf(int item) => Of(item) is { } effect && KnownEffect.Of(Database, effect) is { } known ? known.Parts.Equipped.OnSwitch : 0;

    public List<int> Items => _items ??= Effects.ConvertAll(effect => effect.Items[0]);

    public List<int> WithSwitch => _withSwitch ??= Items.FindAll(item => SwitchOf(item) > 0);

    public List<Effect> Single => _single ??= [.. Effects.ExceptBy(Combined.Select(effect => effect.Key), effect => effect.Key)];

    public List<Effect> Combined => _combined ??= Lcf.Effects.Combined(Database, Known);

    private HashSet<int> Equipped => [.. Known.Select(effect => effect.Parts.Equipped.OnSwitch).Where(id => id > 0)];

    internal EffectActions Actions => _actions ??= new(this, Equipped);

    public Abilities Abilities => _abilities ??= new(Database, _index, Equipped, Actions.Switches);

    internal GameWeather? Weather => _weather.Value;

    internal KnownWeather KnownWeather => field ??= new(_index?.Weathers ?? []);

    internal WeatherEnd AfterSwitching(List<KnownEffect> others)
    {
        HashSet<int> without = [];
        int clearing = 0;
        foreach (var other in others)
        {
            HashSet<int> called = [.. without];
            if (Runs(other.On, called).Any(Lcf.Weather.Clears)) clearing++;
            else without = called;
        }
        return clearing * 2 > others.Count ? WeatherEnd.ClearsUp : WeatherEnd.GoesOn;
    }

    public EffectWeather UsualWeather => _usualWeather ??= new(Lcf.Weather.StrongRain, WeatherEnd.ClearsUp, AfterSwitching(Known));

    public ILookup<Ability, int> WithAbility => _withAbility ??=
        Effects.SelectMany(effect => new EffectDetails(this, effect).Abilities.Select(ability => (Ability: ability, Item: effect.Items[0]))).ToLookup(does => does.Ability, does => does.Item);

    private bool EndsMost(List<KnownEffect> known, EventCommand[] commands) =>
        !TakesAway(commands) && known.Count(effect => Does(commands, c => Ends(c, effect))) * 2 >= known.Count;

    private static bool TakesAway(EventCommand[] commands) => Array.Exists(commands, c => c.PartyTarget != null || c.PartyMapVariable > 0);

    private bool IsEffect(int commonEvent) => Effects.Exists(effect => effect.CommonEvent == commonEvent);

    internal int[] Enders
    {
        get
        {
            var known = Known;
            int Ended(EventCommand[] sets) => known.Count(effect => Array.Exists(sets, c => Ends(c, effect)));
            return [.. Database.CommonEvents.Values.Where(common => !IsEffect(common.Id) && Ended(Array.FindAll(common.Commands, SetsSomething)) * 2 > known.Count).Select(common => common.Id)];
        }
    }

    private static bool SetsSomething(EventCommand c) => c.Code is Cmd.Switch or Cmd.Variable;

    private static bool Ends(EventCommand c, KnownEffect effect) => EffectParts.Sets(c, effect.Parts.Equipped, on: false);

    private static int LastEnding(EventCommand[] list, List<KnownEffect> known) => Array.FindLastIndex(list, c => SetsSomething(c) && known.Exists(effect => Ends(c, effect)));

    internal int[] Waking(Test equipped) =>
        [.. Database.CommonEvents.Values.Where(common => !IsEffect(common.Id) && !Shared.Contains(common.Id) && TakesAway(common.Commands) &&
                                                         Does(common.Commands, c => EffectParts.Sets(c, equipped, on: false))).Select(common => common.Id)];

    internal static int[] Calls(ReadOnlySpan<EventCommand> lines)
    {
        var called = new List<int>();
        foreach (var c in lines)
            if (c.Code == Cmd.CallEvent && c.Arg(0) == 0 && !called.Contains(c.Arg(1))) called.Add(c.Arg(1));
        return [.. called];
    }

    internal IEnumerable<EventCommand> Runs(EventCommand[] lines, HashSet<int>? seen = null, bool always = false)
    {
        seen ??= [];
        foreach (var c in lines)
        {
            if (always && c.Indent > 0) continue;
            yield return c;
            if (c.Code == Cmd.CallEvent && c.Arg(0) == 0 && seen.Add(c.Arg(1)))
                foreach (var called in Runs(Database.Commands(c.Arg(1)), seen, always)) yield return called;
        }
    }

    internal bool Does(EventCommand[] lines, Func<EventCommand, bool> what) => Runs(lines).Any(what);

    internal bool TakesBack(int commonEvent, EventCommand[] lines)
    {
        EventCommand[] Turning(EventCommand[] by) => [.. by.SelectMany(line => Runs([line], always: true)).Where(c => c.Code == Cmd.Switch)];
        static bool? Left(EventCommand[] turning, int id) => Array.FindLast(turning, c => EffectParts.Switches(c, id, on: true) || EffectParts.Switches(c, id, on: false)) is { } last ? !last.TurnsOff : null;
        var (before, after) = (Turning(lines), Turning(Database.Commands(commonEvent)));
        return before.Where(c => c.Arg(0) == 0).Select(c => c.Arg(1)).Distinct().Any(id => Left(before, id) is { } was && Left(after, id) == !was);
    }

    internal IEnumerable<int> Unequipping(EventCommand[] on, Test equipped) => Calls(on).Where(id => Does(Database.Commands(id), c => EffectParts.Sets(c, equipped, on: false)));
}
